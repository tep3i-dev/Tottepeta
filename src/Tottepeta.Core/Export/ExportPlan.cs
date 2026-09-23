using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Export;

public enum ExportEncodeMode
{
    /// <summary>画質（CRF 相当）を指定した1パス。静止の多い画面では、上限よりずっと小さく収まる。</summary>
    Crf,

    /// <summary>上限から逆算した平均ビットレートの2パス（libx264 のみ）。画質基準では上限を超える場合だけ使う。</summary>
    TwoPassVbr,
}

/// <summary>書き出しの計画。ffmpeg に渡すパラメータと予想サイズ。</summary>
/// <param name="Encoder">使うエンコーダ。libx264 以外は2パスが無く、上限に収めるには画質の段階を下げる。</param>
/// <param name="Crf">画質の段階（libx264 の CRF 相当。他のエンコーダは <see cref="EncoderSettings"/> で読み替える）。</param>
/// <param name="VideoBitrateBps">2パスの映像ビットレート（上限から逆算）。<see cref="ExportEncodeMode.Crf"/> では 0。</param>
/// <param name="EstimatedBytes">予想サイズ。まだ見積もれていない（解析中）なら null。</param>
/// <param name="Fallback">画質基準で書き出して上限を超えたときに作り直す2パスの計画。上限が無い、または逆算できない場合は null。</param>
public sealed record ExportPlan(
    ExportPreset Preset,
    VideoEncoder Encoder,
    ExportEncodeMode Mode,
    int Fps,
    int Crf,
    long VideoBitrateBps,
    long AudioBitrateBps,
    PixelSize OutputSize,
    TimeSpan Duration,
    long? EstimatedBytes,
    ExportPlan? Fallback = null)
{
    public bool HasAudio => AudioBitrateBps > 0;

    public long? MaxBytes => Preset.MaxBytes;
}

/// <summary>計画の結果。収まらない場合は <see cref="Plan"/> が null で、<see cref="ErrorMessage"/> を UI に表示する。</summary>
public sealed record ExportPlanResult(ExportPlan? Plan, string? ErrorMessage)
{
    public bool Fits => Plan is not null;

    public static ExportPlanResult Ok(ExportPlan plan) => new(plan, null);

    public static ExportPlanResult Fail(string message) => new(null, message);
}
