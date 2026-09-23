namespace Tottepeta.Core.Export;

public enum ExportEncodeMode
{
    /// <summary>目標サイズから逆算した2パスVBR。</summary>
    TwoPassVbr,

    /// <summary>CRF 指定の1パス（サイズ上限なし）。</summary>
    Crf,
}

/// <summary>ビットレート逆算の結果。ffmpeg に渡すパラメータと予想サイズ。</summary>
public sealed record ExportPlan(
    ExportPreset Preset,
    ExportEncodeMode Mode,
    int Fps,
    long VideoBitrateBps,
    int? Crf,
    long AudioBitrateBps,
    TimeSpan Duration,
    long EstimatedBytes)
{
    public bool HasAudio => AudioBitrateBps > 0;
}

/// <summary>逆算結果。収まらない場合は <see cref="Plan"/> が null で、<see cref="ErrorMessage"/> を UI に表示する。</summary>
public sealed record ExportPlanResult(ExportPlan? Plan, string? ErrorMessage)
{
    public bool Fits => Plan is not null;

    public static ExportPlanResult Ok(ExportPlan plan) => new(plan, null);

    public static ExportPlanResult Fail(string message) => new(null, message);
}
