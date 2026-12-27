using Tottepeta.Core.Capture;
using Tottepeta.Core.Localization;
using Tottepeta.Windows.Encoding;
using Vortice.MediaFoundation;

namespace Tottepeta.Windows.Export;

/// <summary>
/// 録画ファイル（H.264 / MP4）を Media Foundation の SourceReader でデコードし、NV12 のフレームを順に取り出す。
/// ffmpeg 自身の H.264 デコーダを配布物に含めないため、書き出しの映像はこれで読む（docs/implementation-plan.md §5.2-14）。
/// 画素は ffmpeg のデコードと一致する（検証済み）。収録が終了処理されずに落ちた録画（断片化 MP4）も、書けた断片まで読める。
/// </summary>
/// <remarks>
/// デコーダの出力は高さが 16 の倍数に揃えられ、下に余白の行が付く（1080 → 1088）。行の幅もピッチとして広がることがある（3440 → 3456）。
/// 余白は <see cref="MfVideoFrame.WriteTo"/> で取り除き、録画の大きさちょうどの NV12 にする。
/// </remarks>
public sealed class MfVideoReader : IDisposable
{
    private const int VideoStream = unchecked((int)SourceReaderIndex.FirstVideoStream);

    private readonly IMFSourceReader _reader;
    private int _planeHeight;

    private MfVideoReader(IMFSourceReader reader, PixelSize size)
    {
        _reader = reader;
        Size = size;
        _planeHeight = size.Height;
    }

    /// <summary>録画の映像の大きさ（余白を除く）。</summary>
    public PixelSize Size { get; }

    /// <summary>余白を除いた NV12 の 1 フレームのバイト数。</summary>
    public int FrameBytes => Size.Width * Size.Height * 3 / 2;

    public static MfVideoReader Open(string path)
    {
        MediaFoundationRuntime.EnsureStarted();
        var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        try
        {
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);

            using var type = MediaFactory.MFCreateMediaType();
            type.Set(MfGuids.MF_MT_MAJOR_TYPE, MfGuids.MFMediaType_Video);
            type.Set(MfGuids.MF_MT_SUBTYPE, MfGuids.MFVideoFormat_NV12);
            reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, type);

            using var current = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
            var size = UnpackSize(current.GetUInt64(MfGuids.MF_MT_FRAME_SIZE));
            if (size.IsEmpty || size.Width % 2 != 0 || size.Height % 2 != 0)
                throw new InvalidDataException(Strings.Format(Strings.Export_UnsupportedSize, size));
            return new MfVideoReader(reader, size);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 読む位置を移す。SourceReader はその前のキーフレームから読み直すので、続く <see cref="Read"/> は
    /// <paramref name="position"/> より前のフレームも返す（捨てるのは呼び出し側）。
    /// </summary>
    public void Seek(TimeSpan position) => _reader.SetCurrentPosition(position.Ticks);

    /// <summary>次のフレーム。録画の終わりなら null。返したフレームは呼び出し側で Dispose する。</summary>
    public MfVideoFrame? Read()
    {
        while (true)
        {
            var sample = _reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out long time);
            if ((flags & SourceReaderFlag.Error) != 0)
            {
                sample?.Dispose();
                throw new InvalidDataException(Strings.Export_CannotRead);
            }
            // 最初のフレームで、余白を含む大きさの出力に切り替わる。
            if ((flags & SourceReaderFlag.CurrentMediaTypeChanged) != 0) UpdateLayout();
            if (sample is not null) return new MfVideoFrame(this, sample, TimeSpan.FromTicks(time));
            if ((flags & SourceReaderFlag.EndOfStream) != 0) return null;
        }
    }

    private void UpdateLayout()
    {
        using var current = _reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
        var coded = UnpackSize(current.GetUInt64(MfGuids.MF_MT_FRAME_SIZE));
        if (coded.Width < Size.Width || coded.Height < Size.Height)
            throw new InvalidDataException(Strings.Format(Strings.Export_SizeChanged, Size, coded));
        _planeHeight = coded.Height;
    }

    /// <summary>余白を除いて、NV12（Y の面、続いて UV の面）を書く。</summary>
    internal unsafe void CopyPlanes(IMFSample sample, Stream output, int count, byte[] scratch)
    {
        using var buffer = sample.ConvertToContiguousBuffer();
        using var buffer2D = buffer.QueryInterfaceOrNull<IMF2DBuffer2>();
        nint scan0;
        int pitch, length;
        if (buffer2D is not null) buffer2D.Lock2DSize(Buffer2DLockFlags.Read, out scan0, out pitch, out _, out length);
        else
        {
            buffer.Lock(out scan0, out _, out length);
            pitch = Size.Width;
        }

        try
        {
            int w = Size.Width, h = Size.Height;
            if (pitch < w || (long)pitch * _planeHeight * 3 / 2 > length)
                throw new InvalidDataException(Strings.Format(Strings.Export_UnknownLayout, pitch, length));

            var y = new ReadOnlySpan<byte>((void*)scan0, pitch * h);
            var uv = new ReadOnlySpan<byte>((void*)(scan0 + pitch * _planeHeight), pitch * h / 2);
            if (pitch == w)
            {
                // 余白が下の行だけなら、面ごとにそのまま書ける（コピーしない）。
                for (int i = 0; i < count; i++)
                {
                    output.Write(y);
                    output.Write(uv);
                }
                return;
            }

            var frame = scratch.AsSpan(0, FrameBytes);
            for (int row = 0; row < h; row++) y.Slice(row * pitch, w).CopyTo(frame.Slice(row * w, w));
            var dstUv = frame[(w * h)..];
            for (int row = 0; row < h / 2; row++) uv.Slice(row * pitch, w).CopyTo(dstUv.Slice(row * w, w));
            for (int i = 0; i < count; i++) output.Write(frame);
        }
        finally
        {
            if (buffer2D is not null) buffer2D.Unlock2D();
            else buffer.Unlock();
        }
    }

    private static PixelSize UnpackSize(ulong packed) => new((int)(packed >> 32), (int)(packed & 0xFFFF_FFFF));

    public void Dispose() => _reader.Dispose();
}

/// <summary><see cref="MfVideoReader"/> が返す 1 フレーム（デコーダのバッファを持つ）。</summary>
public sealed class MfVideoFrame : IDisposable
{
    private readonly MfVideoReader _reader;
    private readonly IMFSample _sample;

    internal MfVideoFrame(MfVideoReader reader, IMFSample sample, TimeSpan time)
    {
        _reader = reader;
        _sample = sample;
        Time = time;
    }

    /// <summary>録画上の時刻。</summary>
    public TimeSpan Time { get; }

    /// <summary>余白を除いた NV12 を <paramref name="count"/> 回続けて書く。</summary>
    /// <param name="scratch">行を詰め直すときに使う、<see cref="MfVideoReader.FrameBytes"/> 以上の作業用の配列。</param>
    public void WriteTo(Stream output, int count, byte[] scratch)
    {
        if (count > 0) _reader.CopyPlanes(_sample, output, count, scratch);
    }

    public void Dispose() => _sample.Dispose();
}
