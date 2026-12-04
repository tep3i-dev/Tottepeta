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
    private IMFSinkWriter? _writer;
    private int _videoStream = -1;
    private RecordingFormat? _format;

    public void Open(string outputPath, RecordingFormat format)
    {
        MediaFoundationRuntime.EnsureStarted();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        using var attrs = MediaFactory.MFCreateAttributes(2);
        attrs.Set(MfGuids.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, 1u);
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

        using var encoderParams = MediaFactory.MFCreateAttributes(1);
        encoderParams.Set(MfGuids.CODECAPI_AVEncCommonRateControlMode, MfGuids.eAVEncCommonRateControlMode_UnconstrainedVBR);
        try
        {
            writer.SetInputMediaType(stream, input, encoderParams);
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            // レート制御モードを受け付けないエンコーダでは既定のまま使う。
            writer.SetInputMediaType(stream, input, null);
        }
        return stream;
    }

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
