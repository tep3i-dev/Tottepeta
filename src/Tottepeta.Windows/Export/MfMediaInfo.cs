using Tottepeta.Windows.Encoding;
using Vortice.MediaFoundation;

namespace Tottepeta.Windows.Export;

/// <summary>Media Foundation で録画の長さを読む（落ちた録画の復元で、書けた分の長さを知るのに使う）。ffmpeg は要らない。</summary>
public static class MfMediaInfo
{
    /// <summary>
    /// 録画の映像の長さ。終了処理された録画はファイルに書かれた長さ、落ちて終了処理されなかった録画（断片化 MP4 で長さが書かれていない）は
    /// 読めるフレームを最後までたどって（デコードはしない）、最後のフレームの終わりの時刻を返す。読めなければ null。
    /// </summary>
    public static TimeSpan? Duration(string path)
    {
        MediaFoundationRuntime.EnsureStarted();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        try
        {
            var duration = reader.GetPresentationAttribute(SourceReaderIndex.MediaSource, MfGuids.MF_PD_DURATION);
            if (duration.Value is ulong ticks and > 0) return TimeSpan.FromTicks((long)ticks);
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            // 長さが書かれていない（MF_E_ATTRIBUTENOTFOUND）。下でたどる。
        }

        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        long end = 0;
        while (true)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out long time);
            if ((flags & SourceReaderFlag.Error) != 0) break;
            if (sample is not null) end = Math.Max(end, time + sample.SampleDuration);
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        return end > 0 ? TimeSpan.FromTicks(end) : null;
    }
}
