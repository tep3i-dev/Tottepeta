using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Export;

public interface IBitrateCalculator
{
    ExportPlanResult Calculate(ExportPreset preset, TimeSpan duration, bool hasAudio, PixelSize videoSize);
}

/// <summary>
/// プリセットと動画長から書き出しパラメータを逆算する純粋関数（仕様§4）。
/// <code>video_bitrate_bps = ((target_bytes * 8) * 0.95 - audio_bitrate_bps * duration_sec) / duration_sec</code>
/// 下限を割ったら解像度ではなく fps を 24→15 に落とす（原則4：解像度は最後まで下げない）。
/// </summary>
public sealed class BitrateCalculator : IBitrateCalculator
{
    public const int DefaultFps = 24;
    public const int FallbackFps = 15;
    public const long AudioBitrateBps = 96_000;
    public const double ContainerMargin = 0.95;
    public const int HighQualityCrf = 20;

    /// <summary>24fps 時の映像ビットレート下限。</summary>
    public const long MinVideoBitrateBpsAt24 = 300_000;

    /// <summary>
    /// 逆算式は fps に依存しないため、下限は「1フレームあたりのビット数」として扱う（300kbps / 24fps = 12.5kbit/frame）。
    /// 15fps 時の下限は 187.5kbps になる。
    /// </summary>
    public const double MinBitsPerFrame = MinVideoBitrateBpsAt24 / (double)DefaultFps;

    /// <summary>MP4 の多重化オーバーヘッド（予想サイズ表示用の概算）。</summary>
    private const double MuxOverhead = 1.01;

    /// <summary>
    /// 高画質（CRF 20）の予想サイズ用の概算値（bits per pixel per frame）。
    /// スライド・資料画面は静止部分が多く圧縮が効くため、一般映像よりかなり小さい値になる。
    /// </summary>
    private const double HighQualityBitsPerPixel = 0.04;

    public const string TooLongMessage = "録画が長すぎます。トリムするか高画質で保存してください";

    public ExportPlanResult Calculate(ExportPreset preset, TimeSpan duration, bool hasAudio, PixelSize videoSize)
    {
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));

        long audioBps = hasAudio ? AudioBitrateBps : 0;
        double seconds = duration.TotalSeconds;

        if (preset.MaxBytes is not { } targetBytes)
        {
            double videoBps = videoSize.Width * (double)videoSize.Height * DefaultFps * HighQualityBitsPerPixel;
            long estimated = (long)((videoBps + audioBps) * seconds / 8 * MuxOverhead);
            return ExportPlanResult.Ok(new ExportPlan(preset, ExportEncodeMode.Crf, DefaultFps, 0, HighQualityCrf, audioBps, duration, estimated));
        }

        long videoBitrate = (long)Math.Floor((targetBytes * 8 * ContainerMargin - audioBps * seconds) / seconds);

        foreach (int fps in (ReadOnlySpan<int>)[DefaultFps, FallbackFps])
        {
            if (videoBitrate >= MinBitsPerFrame * fps)
            {
                long estimated = Math.Min(targetBytes, (long)((videoBitrate + audioBps) * seconds / 8 * MuxOverhead));
                return ExportPlanResult.Ok(new ExportPlan(preset, ExportEncodeMode.TwoPassVbr, fps, videoBitrate, null, audioBps, duration, estimated));
            }
        }

        return ExportPlanResult.Fail(TooLongMessage);
    }
}
