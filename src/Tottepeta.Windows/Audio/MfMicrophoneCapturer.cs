using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Encoding;
using Vortice.MediaFoundation;
using Vortice.Multimedia;

namespace Tottepeta.Windows.Audio;

/// <summary>
/// 既定の録音デバイスからの収録（デバイス選択 UI は持たない）。
/// Media Foundation の Source Reader に PCM 16bit / 48kHz / モノラルへの変換を任せる。
/// </summary>
public sealed class MfMicrophoneCapturer : IAudioCapturer
{
    private IMFMediaSource? _source;
    private IMFSourceReader? _reader;
    private Thread? _thread;
    private volatile bool _running;

    public AudioFormat Format { get; } = new(SampleRate: 48_000, Channels: 1);

    /// <summary>既定の録音デバイスがあるか。無ければマイク ON でも音声なしで録画する。</summary>
    public static bool IsDeviceAvailable()
    {
        try
        {
            MediaFoundationRuntime.EnsureStarted();
            using var devices = MediaFactory.MFEnumAudioDeviceSources();
            foreach (var d in devices)
            {
                d.Dispose();
                return true;
            }
        }
        catch { }
        return false;
    }

    public void Start(AudioDataHandler onData)
    {
        MediaFoundationRuntime.EnsureStarted();

        using var attrs = MediaFactory.MFCreateAttributes(2);
        attrs.Set(CaptureDeviceAttributeKeys.SourceType, CaptureDeviceAttributeKeys.SourceTypeAudcap);
        attrs.Set(CaptureDeviceAttributeKeys.SourceTypeAudcapRole, (uint)AudioEndpointRole.Console);
        _source = MediaFactory.MFCreateDeviceSource(attrs);
        _reader = MediaFactory.MFCreateSourceReaderFromMediaSource(_source, null);

        using var type = MediaFactory.MFCreateMediaType();
        type.Set(MfGuids.MF_MT_MAJOR_TYPE, MfGuids.MFMediaType_Audio);
        type.Set(MfGuids.MF_MT_SUBTYPE, MfGuids.MFAudioFormat_PCM);
        type.Set(MfGuids.MF_MT_AUDIO_BITS_PER_SAMPLE, (uint)Format.BitsPerSample);
        type.Set(MfGuids.MF_MT_AUDIO_SAMPLES_PER_SECOND, (uint)Format.SampleRate);
        type.Set(MfGuids.MF_MT_AUDIO_NUM_CHANNELS, (uint)Format.Channels);
        type.Set(MfGuids.MF_MT_AUDIO_BLOCK_ALIGNMENT, (uint)Format.BlockAlign);
        type.Set(MfGuids.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, (uint)Format.BytesPerSecond);
        _reader.SetCurrentMediaType(SourceReaderIndex.FirstAudioStream, type);
        _reader.SetStreamSelection(SourceReaderIndex.FirstAudioStream, true);

        _running = true;
        _thread = new Thread(() => ReadLoop(onData)) { IsBackground = true, Name = "Tottepeta.Mic" };
        _thread.Start();
    }

    private void ReadLoop(AudioDataHandler onData)
    {
        try
        {
            ReadSamples(onData);
        }
        catch (Exception ex)
        {
            // デバイスが抜かれた等。別スレッドの例外はプロセスごと落とすため、ここで止めて音声なしで録画は続ける。
            Log.Error("マイクの読み取りが止まりました（音声なしで録画を続けます）", ex);
        }
    }

    private unsafe void ReadSamples(AudioDataHandler onData)
    {
        var reader = _reader!;
        while (_running)
        {
            var sample = reader.ReadSample(SourceReaderIndex.FirstAudioStream, SourceReaderControlFlag.None, out _, out var flags, out _);

            if ((flags & (SourceReaderFlag.EndOfStream | SourceReaderFlag.Error)) != 0)
            {
                sample?.Dispose();
                return;
            }
            if (sample is null) continue;

            using (sample)
            using (var buffer = sample.ConvertToContiguousBuffer())
            {
                buffer.Lock(out nint ptr, out _, out int length);
                try
                {
                    if (_running && length > 0) onData(new ReadOnlySpan<byte>((void*)ptr, length));
                }
                finally
                {
                    buffer.Unlock();
                }
            }
        }
    }

    public void Stop()
    {
        _running = false;
        // ReadSample は同期呼び出しで最大でもバッファ1つ分（数十ms）で戻る。
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        _reader?.Dispose();
        _reader = null;
        try { _source?.Shutdown(); } catch { }
        _source?.Dispose();
        _source = null;
    }

    public void Dispose() => Stop();
}
