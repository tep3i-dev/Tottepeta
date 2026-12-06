using System.Runtime.InteropServices;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Recording;
using Vortice.MediaFoundation;

namespace Tottepeta.Windows.Encoding;

/// <summary>
/// Stage1：Media Foundation SinkWriter による H.264 / MP4 収録。
/// ハードウェアエンコーダ（NVENC / QSV / AMF）があれば SinkWriter が自動で使い、無ければ Windows 標準のソフトウェアエンコーダになる。
/// 入力は BGRA（RGB32）で渡し、NV12 への色変換は SinkWriter に任せる。音声は入れない（入力ごとの WAV に別途録る）。
/// </summary>
public sealed class MfRecordingEncoder : IRecordingEncoder
{
    /// <summary>
    /// 収録は容量を気にしない（Stage2 で作り直す）。書き出し時に文字が滲まないよう、十分に高いビットレートにする。
    /// 1080p24 でおよそ 15Mbps。
    /// </summary>
    private const double BitsPerPixel = 0.3;

    private readonly object _gate = new();
    private readonly bool _allowHardware;
    private IMFSinkWriter? _writer;
    private int _videoStream = -1;
    private RecordingFormat? _format;

    public MfRecordingEncoder() : this(allowHardware: true)
    {
    }

    /// <param name="allowHardware">false で Windows 標準のソフトウェアエンコーダに限る（検証用。アプリは常に true）。</param>
    internal MfRecordingEncoder(bool allowHardware)
    {
        _allowHardware = allowHardware;
    }

    public void Open(string outputPath, RecordingFormat format)
    {
        MediaFoundationRuntime.EnsureStarted();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        using var attrs = MediaFactory.MFCreateAttributes(2);
        attrs.Set(MfGuids.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, _allowHardware ? 1u : 0u);
        attrs.Set(MfGuids.MF_TRANSCODE_CONTAINERTYPE, MfGuids.MFTranscodeContainerType_FMPEG4);

        var writer = MediaFactory.MFCreateSinkWriterFromURL(outputPath, null, attrs);
        try
        {
            _videoStream = AddVideoStream(writer, format);
            writer.BeginWriting();
        }
        catch
        {
            writer.Dispose();
            throw;
        }

        lock (_gate)
        {
            _writer = writer;
            _format = format;
        }
    }

    private static int AddVideoStream(IMFSinkWriter writer, RecordingFormat f)
    {
        uint w = (uint)f.Width, h = (uint)f.Height;
        uint bitrate = (uint)Math.Min(uint.MaxValue, f.Width * (double)f.Height * f.Fps * BitsPerPixel);

        using var output = MediaFactory.MFCreateMediaType();
        output.Set(MfGuids.MF_MT_MAJOR_TYPE, MfGuids.MFMediaType_Video);
        output.Set(MfGuids.MF_MT_SUBTYPE, MfGuids.MFVideoFormat_H264);
        output.Set(MfGuids.MF_MT_AVG_BITRATE, bitrate);
        output.Set(MfGuids.MF_MT_INTERLACE_MODE, MfGuids.MFVideoInterlace_Progressive);
        output.Set(MfGuids.MF_MT_FRAME_SIZE, MfGuids.Pack(w, h));
        output.Set(MfGuids.MF_MT_FRAME_RATE, MfGuids.Pack((uint)f.Fps, 1));
        output.Set(MfGuids.MF_MT_PIXEL_ASPECT_RATIO, MfGuids.Pack(1, 1));
        output.Set(MfGuids.MF_MT_MPEG2_PROFILE, MfGuids.eAVEncH264VProfile_High);
        SetColorTags(output, h);
        int stream = writer.AddStream(output);

        using var input = MediaFactory.MFCreateMediaType();
        input.Set(MfGuids.MF_MT_MAJOR_TYPE, MfGuids.MFMediaType_Video);
        input.Set(MfGuids.MF_MT_SUBTYPE, MfGuids.MFVideoFormat_RGB32);
        input.Set(MfGuids.MF_MT_INTERLACE_MODE, MfGuids.MFVideoInterlace_Progressive);
        input.Set(MfGuids.MF_MT_FRAME_SIZE, MfGuids.Pack(w, h));
        input.Set(MfGuids.MF_MT_FRAME_RATE, MfGuids.Pack((uint)f.Fps, 1));
        input.Set(MfGuids.MF_MT_PIXEL_ASPECT_RATIO, MfGuids.Pack(1, 1));
        // RGB32 の既定はボトムアップ。正のストライドでトップダウンであることを明示する。
        input.Set(MfGuids.MF_MT_DEFAULT_STRIDE, w * 4);
        input.Set(MfGuids.MF_MT_VIDEO_NOMINAL_RANGE, MfGuids.MFNominalRange_0_255);

        SetInputMediaType(writer, stream, input, RecordingKeyframes.GopSize(f.Fps));
        return stream;
    }

    /// <summary>
    /// エンコーダの設定（レート制御・キーフレーム間隔）を付けて入力の形式を決める。
    /// 受け付けない設定があるエンコーダでも収録は止めず、外せる設定を外して試し直す（最後は設定なし＝エンコーダ任せ）。
    /// </summary>
    private static void SetInputMediaType(IMFSinkWriter writer, int stream, IMFMediaType input, uint gopSize)
    {
        var rateControl = (Key: MfGuids.CODECAPI_AVEncCommonRateControlMode, Value: MfGuids.eAVEncCommonRateControlMode_UnconstrainedVBR, Name: "レート制御");
        var gop = (Key: MfGuids.CODECAPI_AVEncMPVGOPSize, Value: gopSize, Name: $"キーフレーム間隔 {gopSize}");
        (Guid Key, uint Value, string Name)[][] attempts = [[rateControl, gop], [rateControl], [gop], []];

        for (int i = 0; ; i++)
        {
            var settings = attempts[i];
            string names = settings.Length == 0 ? "なし" : string.Join("・", settings.Select(s => s.Name));
            try
            {
                if (settings.Length == 0)
                {
                    writer.SetInputMediaType(stream, input, null);
                }
                else
                {
                    using var encoderParams = MediaFactory.MFCreateAttributes((uint)settings.Length);
                    foreach (var s in settings) encoderParams.Set(s.Key, s.Value);
                    writer.SetInputMediaType(stream, input, encoderParams);
                }
                if (i > 0) Log.Info($"録画のエンコーダ設定：{names} で続けます。");
                if (settings.Contains(gop)) LogIfGopIgnored(writer, stream, gopSize);
                return;
            }
            catch (SharpGen.Runtime.SharpGenException ex) when (i < attempts.Length - 1)
            {
                Log.Info($"録画のエンコーダが設定（{names}）を受け付けませんでした（0x{ex.HResult:X8}）。");
            }
        }
    }

    /// <summary>
    /// 知らない設定を例外にせず黙って無視するエンコーダがある（存在しない設定のキーを渡しても SetInputMediaType は成功した。実測）。
    /// そのため、エンコーダから GOP の長さを読み戻し、指定どおりでなければログに残す。読み戻せないだけでは収録に影響しないので、失敗も記録だけにする。
    /// </summary>
    private static unsafe void LogIfGopIgnored(IMFSinkWriter writer, int stream, uint expected)
    {
        nint codecApi = 0;
        try
        {
            codecApi = writer.GetServiceForStream(stream, Guid.Empty, IID_ICodecAPI);
            Guid key = MfGuids.CODECAPI_AVEncMPVGOPSize;
            Variant value = default;
            // ICodecAPI::GetValue は IUnknown の 3 つの後の IsSupported・IsModifiable・GetParameterRange・GetParameterValues・GetDefaultValue に続く 9 番目。
            var getValue = (delegate* unmanaged[Stdcall]<nint, Guid*, Variant*, int>)(*(nint**)codecApi)[8];
            int hr = getValue(codecApi, &key, &value);
            ulong? actual = value.Type switch
            {
                VtUI4 or VtI4 => value.Low32,
                VtUI8 or VtI8 => value.Value,
                _ => null,
            };
            VariantClear(&value);
            if (hr < 0 || actual != expected)
                Log.Info($"録画のエンコーダのキーフレーム間隔が指定（{expected}）と違います（読み戻し：hr=0x{hr:X8}, 値={actual?.ToString() ?? "なし"}）。エンコーダ任せで続けます。");
        }
        catch (SharpGen.Runtime.SharpGenException ex)
        {
            Log.Info($"録画のエンコーダのキーフレーム間隔を読み戻せませんでした（0x{ex.HResult:X8}）。");
        }
        finally
        {
            if (codecApi != 0) Marshal.Release(codecApi);
        }
    }

    private static readonly Guid IID_ICodecAPI = new("901db4c7-31ce-41a2-85dc-8fa0bf41b8da");
    private const ushort VtI4 = 3, VtUI4 = 19, VtI8 = 20, VtUI8 = 21;

    /// <summary>VARIANT（数値の型だけ読む）。</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public ulong Value;
        [FieldOffset(8)] public uint Low32;
    }

    [DllImport("oleaut32.dll")]
    private static extern unsafe int VariantClear(Variant* value);

    /// <summary>
    /// RGB → YUV の変換式をファイルに記録させる（記録しないと再生側の推測に任され、色がずれることがある）。
    /// SinkWriter の色変換は指定に関わらず高さで変換式を選ぶため（<see cref="RecordingColor"/>）、それに合わせて書く。
    /// 書き出し（ffmpeg）はこの記録を読んで BT.709 に揃える。
    /// </summary>
    private static void SetColorTags(IMFMediaType type, uint height)
    {
        type.Set(MfGuids.MF_MT_YUV_MATRIX, RecordingColor.UsesBt601((int)height) ? MfGuids.MFVideoTransferMatrix_BT601 : MfGuids.MFVideoTransferMatrix_BT709);
        type.Set(MfGuids.MF_MT_VIDEO_PRIMARIES, MfGuids.MFVideoPrimaries_BT709);
        type.Set(MfGuids.MF_MT_TRANSFER_FUNCTION, MfGuids.MFVideoTransFunc_709);
        type.Set(MfGuids.MF_MT_VIDEO_NOMINAL_RANGE, MfGuids.MFNominalRange_16_235);
    }

    public unsafe void WriteVideoFrame(ReadOnlySpan<byte> bgra, int stride, TimeSpan timestamp, TimeSpan duration)
    {
        lock (_gate)
        {
            if (_writer is null || _format is null) return;
            int rowBytes = _format.Width * 4;
            int length = rowBytes * _format.Height;

            using var buffer = MediaFactory.MFCreateMemoryBuffer(length);
            buffer.Lock(out nint ptr, out _, out _);
            try
            {
                var dst = new Span<byte>((void*)ptr, length);
                for (int y = 0; y < _format.Height; y++)
                    bgra.Slice(y * stride, rowBytes).CopyTo(dst.Slice(y * rowBytes, rowBytes));
            }
            finally
            {
                buffer.Unlock();
            }
            Submit(_videoStream, buffer, length, timestamp, duration);
        }
    }

    private void Submit(int stream, IMFMediaBuffer buffer, int length, TimeSpan timestamp, TimeSpan duration)
    {
        buffer.CurrentLength = length;
        using var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        // MF の時間単位は 100ns で TimeSpan.Ticks と同じ。
        sample.SampleTime = timestamp.Ticks;
        sample.SampleDuration = duration.Ticks;
        _writer!.WriteSample(stream, sample);
    }

    public void Close()
    {
        lock (_gate)
        {
            if (_writer is null) return;
            try
            {
                _writer.Finalize();
            }
            finally
            {
                _writer.Dispose();
                _writer = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}
