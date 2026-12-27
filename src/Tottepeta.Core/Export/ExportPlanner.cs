using Tottepeta.Core.Capture;
using Tottepeta.Core.Localization;

namespace Tottepeta.Core.Export;

public interface IExportPlanner
{
    /// <param name="audioChannels">書き出す音声のチャンネル数（0 = 音声なし）。</param>
    /// <param name="estimatedVideoBytes">画質基準（プリセットの CRF）で書き出したときの映像の見積もり。解析中・解析できないなら null。</param>
    /// <param name="encoder">使うエンコーダ。</param>
    ExportPlanResult Plan(ExportPreset preset, TimeSpan duration, int audioChannels, PixelSize outputSize, long? estimatedVideoBytes,
        VideoEncoder encoder = VideoEncoder.X264);
}

/// <summary>
/// 書き出しの計画を立てる純粋関数（仕様§4 を実測に基づき見直したもの。docs/implementation-plan.md §5.2-11）。
/// <list type="number">
/// <item>まずプリセットの画質（CRF）で書き出す。画面録画は静止部分が多く、上限よりずっと小さく収まることが多い。
///   上限いっぱいまでビットレートを使うと、同じ見た目のまま容量だけが増える。</item>
/// <item>画質基準では上限に収まらない見込みなら、上限から逆算した2パスにする。上限が効く場面では、
///   CRF にビットレート上限を掛ける方式（VBV）より2パスの方が明確にきれい（実測で PSNR 38.5dB 対 31dB）。</item>
/// <item>2パスでも 1 フレームあたりの符号量が足りなければ fps を 24→15 に落とす。解像度は下げない（原則4）。</item>
/// <item>libx264 が無い ffmpeg（GPU / Windows 標準のエンコーダ）は2パスが無いため、見積もりから画質の段階を下げて収める。
///   1パスのビットレート指定は内容次第で大きく外れる（HW で約 2 倍、MF で 6〜9 倍）ため使わない。</item>
/// </list>
/// <code>video_bitrate_bps = ((target_bytes * 8) * 0.95 - audio_bitrate_bps * duration_sec) / duration_sec</code>
/// </summary>
public sealed class ExportPlanner : IExportPlanner
{
    public const int DefaultFps = 24;
    public const int FallbackFps = 15;
    public const double ContainerMargin = 0.95;

    /// <summary>2パスで 24fps を保つ下限（1画素・1フレームあたりのビット数）。1080p24 で約 250kbps。</summary>
    public const double MinBitsPerPixelAt24 = 0.005;

    /// <summary>これを下回ると 15fps でも文字が崩れる。1080p15 で約 47kbps。</summary>
    public const double MinBitsPerPixelAt15 = 0.0015;

    /// <summary>
    /// 見積もりのぶれに対する余裕。解析と本番の符号量の比は実測で 0.91〜1.19。
    /// 見積もりが上限のこれ分の1を超えたら、最初から2パスにする（外れても書き出し後の確認で作り直すので、ここは効率の問題）。
    /// </summary>
    public const double EstimateSafety = 1.2;

    /// <summary>MP4 の多重化オーバーヘッド（予想サイズ表示用の概算）。</summary>
    private const double MuxOverhead = 1.01;

    public static string TooLongMessage => Strings.Export_TooLong;

    public ExportPlanResult Plan(ExportPreset preset, TimeSpan duration, int audioChannels, PixelSize outputSize, long? estimatedVideoBytes,
        VideoEncoder encoder = VideoEncoder.X264)
    {
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));

        long audioBps = preset.AudioBps(audioChannels);
        double seconds = duration.TotalSeconds;
        long? crfEstimate = estimatedVideoBytes is { } v ? (long)((v + audioBps * seconds / 8) * MuxOverhead) : null;

        ExportPlan Crf(long? estimate, ExportPlan? fallback, int? level = null) =>
            new(preset, encoder, ExportEncodeMode.Crf, DefaultFps, level ?? preset.Crf, 0, audioBps, outputSize, duration, estimate, fallback);

        if (preset.MaxBytes is not { } maxBytes)
            return ExportPlanResult.Ok(Crf(crfEstimate, null));

        long budgetBps = (long)Math.Floor((maxBytes * 8 * ContainerMargin - audioBps * seconds) / seconds);

        if (!EncoderSettings.SupportsTwoPass(encoder))
        {
            // 見積もれていなければプリセットの画質で書き、上限を超えたら書き出し後に段階を下げて作り直す。
            if (estimatedVideoBytes is not { } bytes) return ExportPlanResult.Ok(Crf(null, null));
            double budgetBytes = Math.Max(1, budgetBps * seconds / 8);
            double step = EncoderSettings.LevelStepFactor(encoder);
            int steps = Math.Max(0, (int)Math.Ceiling(Math.Log(bytes * EstimateSafety / budgetBytes) / Math.Log(step)));
            int level = preset.Crf + steps;
            if (level > EncoderSettings.MaxLevel) return ExportPlanResult.Fail(TooLongMessage);
            long shrunk = (long)(bytes / Math.Pow(step, steps));
            return ExportPlanResult.Ok(Crf((long)((shrunk + audioBps * seconds / 8) * MuxOverhead), null, level));
        }
        double pixels = outputSize.Width * (double)outputSize.Height;
        int? twoPassFps = budgetBps >= MinBitsPerPixelAt24 * pixels * DefaultFps ? DefaultFps
            : budgetBps >= MinBitsPerPixelAt15 * pixels * FallbackFps ? FallbackFps
            : null;
        ExportPlan? twoPass = twoPassFps is { } fps
            ? new(preset, encoder, ExportEncodeMode.TwoPassVbr, fps, preset.Crf, budgetBps, audioBps, outputSize, duration,
                Math.Min(maxBytes, (long)((budgetBps + audioBps) * seconds / 8 * MuxOverhead)))
            : null;

        // まだ見積もれていない：画質基準で書き出し、上限を超えたら2パスで作り直す。
        if (estimatedVideoBytes is not { } videoBytes)
            return ExportPlanResult.Ok(Crf(null, twoPass));

        if (videoBytes * EstimateSafety <= budgetBps * seconds / 8)
            return ExportPlanResult.Ok(Crf(crfEstimate, twoPass));

        return twoPass is not null ? ExportPlanResult.Ok(twoPass) : ExportPlanResult.Fail(TooLongMessage);
    }
}
