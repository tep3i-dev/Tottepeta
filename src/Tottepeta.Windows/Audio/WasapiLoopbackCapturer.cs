using System.Diagnostics;
using Tottepeta.Core.Diagnostics;
using System.Runtime.InteropServices;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Interop;
using static Tottepeta.Windows.Audio.WasapiInterop;

namespace Tottepeta.Windows.Audio;

/// <summary>
/// PC の音（スピーカーに出ている音）の収録。WASAPI ループバックで PCM 16bit / 48kHz / ステレオに変換させる。
/// どちらもプロセス単位のループバック（Windows 10 20348 以降）で、プロセスを指定するとそのアプリ（子プロセスを含む）の音だけ、
/// 指定しなければ Tottepeta 以外のすべての音を録る。既定の出力デバイスのループバックは音量・ミュートの後の音を返し、
/// スピーカーをミュートした PC では無音になるため、プロセス単位が使えない環境でだけ使う。
/// 何も鳴っていない間はデータが来ないことがある（<see cref="RecordingPipeline"/> が無音で埋める）。
/// </summary>
public sealed class WasapiLoopbackCapturer : IAudioCapturer
{
    /// <summary>エンジン側のバッファ長（100ns 単位）。100ms。</summary>
    private const long BufferDuration = 1_000_000;

    private readonly uint? _processId;
    private Thread? _thread;
    private volatile bool _running;

    /// <param name="processId">このプロセスの音だけを録る。null なら PC 全体。</param>
    public WasapiLoopbackCapturer(uint? processId = null) => _processId = processId;

    /// <summary>ウィンドウを持つアプリの音だけを録る。</summary>
    public static WasapiLoopbackCapturer ForWindow(nint hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        return new WasapiLoopbackCapturer(pid == 0 ? null : pid);
    }

    public AudioFormat Format { get; } = new(SampleRate: 48_000, Channels: 2);

    public void Start(AudioDataHandler onData)
    {
        _running = true;
        // WASAPI のオブジェクトはこのスレッド（MTA）で作って使い切る。
        _thread = new Thread(() => Run(onData)) { IsBackground = true, Name = "Tottepeta.Loopback", Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    private void Run(AudioDataHandler onData)
    {
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        try
        {
            using var ready = new AutoResetEvent(false);
            client = OpenClient(out bool processLoopback);

            var format = new WAVEFORMATEX
            {
                wFormatTag = 1, // WAVE_FORMAT_PCM
                nChannels = (ushort)Format.Channels,
                nSamplesPerSec = (uint)Format.SampleRate,
                nAvgBytesPerSec = (uint)Format.BytesPerSecond,
                nBlockAlign = (ushort)Format.BlockAlign,
                wBitsPerSample = (ushort)Format.BitsPerSample,
            };
            uint flags = AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM;
            // プロセス単位のループバックは要求した形式をそのまま受け付ける（SRC フラグは不要）。
            if (!processLoopback) flags |= AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            client.Initialize(AUDCLNT_SHAREMODE_SHARED, flags, BufferDuration, 0, in format, 0);
            client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
            client.GetService(in IID_IAudioCaptureClient, out object service);
            capture = (IAudioCaptureClient)service;
            client.Start();

            byte[] silence = [];
            while (_running)
            {
                // ループバックではイベントが来ない環境もあるため、待ちは短く区切って毎回取りに行く。
                ready.WaitOne(20);
                while (_running)
                {
                    capture.GetNextPacketSize(out uint packet);
                    if (packet == 0) break;

                    capture.GetBuffer(out nint data, out uint frames, out uint bufferFlags, out _, out _);
                    try
                    {
                        int length = (int)frames * Format.BlockAlign;
                        if ((bufferFlags & AUDCLNT_BUFFERFLAGS_SILENT) != 0)
                        {
                            if (silence.Length < length) silence = new byte[length];
                            onData(silence.AsSpan(0, length));
                        }
                        else if (length > 0)
                        {
                            unsafe { onData(new ReadOnlySpan<byte>((void*)data, length)); }
                        }
                    }
                    finally
                    {
                        capture.ReleaseBuffer(frames);
                    }
                }
            }
            client.Stop();
        }
        catch (Exception ex)
        {
            // 出力デバイスが無い・抜かれた等。PC の音なしで録画は続ける。
            Log.Error("PC の音の取り込みが止まりました（PC の音なしで録画を続けます）", ex);
        }
        finally
        {
            if (capture is not null) Marshal.ReleaseComObject(capture);
            if (client is not null) Marshal.ReleaseComObject(client);
        }
    }

    private IAudioClient OpenClient(out bool processLoopback)
    {
        try
        {
            processLoopback = true;
            return _processId is { } pid
                ? ActivateProcessLoopback(pid, PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE)
                : ActivateProcessLoopback((uint)Environment.ProcessId, PROCESS_LOOPBACK_MODE_EXCLUDE_TARGET_PROCESS_TREE);
        }
        catch (Exception ex)
        {
            // 古い Windows ではプロセス単位のループバックが無い。
            Log.Info($"プロセス単位のループバックが使えないため、既定の出力デバイスから取り込みます：{ex.Message}");
        }
        processLoopback = false;
        return ActivateDefaultRenderDevice();
    }

    private static IAudioClient ActivateDefaultRenderDevice()
    {
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator, throwOnError: true)!)!;
        try
        {
            enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out var device);
            try
            {
                device.Activate(in IID_IAudioClient, CLSCTX_ALL, 0, out object client);
                return (IAudioClient)client;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static IAudioClient ActivateProcessLoopback(uint processId, int mode)
    {
        var parameters = new AUDIOCLIENT_ACTIVATION_PARAMS
        {
            ActivationType = AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK,
            TargetProcessId = processId,
            ProcessLoopbackMode = mode,
        };
        nint paramsPtr = Marshal.AllocHGlobal(Marshal.SizeOf<AUDIOCLIENT_ACTIVATION_PARAMS>());
        nint variantPtr = Marshal.AllocHGlobal(Marshal.SizeOf<PROPVARIANT_BLOB>());
        try
        {
            Marshal.StructureToPtr(parameters, paramsPtr, false);
            Marshal.StructureToPtr(new PROPVARIANT_BLOB
            {
                vt = VT_BLOB,
                cbSize = (uint)Marshal.SizeOf<AUDIOCLIENT_ACTIVATION_PARAMS>(),
                pBlobData = paramsPtr,
            }, variantPtr, false);

            var handler = new ActivationHandler();
            ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK, in IID_IAudioClient, variantPtr, handler, out var operation);
            try
            {
                if (!handler.Completed.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Process loopback activation timed out.");
                operation.GetActivateResult(out int hr, out object client);
                Marshal.ThrowExceptionForHR(hr);
                return (IAudioClient)client;
            }
            finally
            {
                Marshal.ReleaseComObject(operation);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(variantPtr);
            Marshal.FreeHGlobal(paramsPtr);
        }
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
    }

    public void Dispose() => Stop();

    private sealed class ActivationHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Completed = new();

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation) => Completed.Set();
    }
}
