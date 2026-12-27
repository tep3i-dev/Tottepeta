using Tottepeta.Core.Localization;

namespace Tottepeta.Core.Export;

public enum ExportPresetKind { Mail, Standard, HighQuality }

/// <summary>
/// 書き出しプリセット。ユーザーに見せるのは宛先名と予想サイズだけで、圧縮率は見せない（原則3）。
/// </summary>
/// <param name="MaxBytes">容量の上限。null なら上限なし。</param>
/// <param name="Crf">
/// 目標とする画質（libx264 の CRF）。まずこの画質で書き出し、上限に収まらない場合だけ上限から逆算した2パスにする。
/// 画面素材での実測では、12pt 本文の見た目は CRF 26 まで原寸と区別できない（docs/implementation-plan.md §5.2-11）。
/// </param>
/// <param name="KeepNativeResolution">
/// false なら、高 DPI の画面（拡大率 125% 以上）を 100% 相当の大きさまで縮める。文字は画面で見えていた大きさより小さくならない。
/// </param>
public sealed record ExportPreset(
    ExportPresetKind Kind,
    long? MaxBytes,
    int Crf,
    bool KeepNativeResolution,
    long MonoAudioBps,
    long StereoAudioBps)
{
    // 「10MB」は 10,000,000 バイトと解釈する。10MiB より厳しい側に倒し、どちらの解釈でも上限に収まるようにする。
    public static readonly ExportPreset Mail = new(ExportPresetKind.Mail, 10_000_000, Crf: 26, KeepNativeResolution: false, 64_000, 96_000);
    public static readonly ExportPreset Standard = new(ExportPresetKind.Standard, 25_000_000, Crf: 23, KeepNativeResolution: false, 96_000, 128_000);
    public static readonly ExportPreset HighQuality = new(ExportPresetKind.HighQuality, null, Crf: 20, KeepNativeResolution: true, 96_000, 160_000);

    /// <summary>宛先名。今の表示言語で返す。</summary>
    public string DisplayName => Kind switch
    {
        ExportPresetKind.Mail => Strings.Preset_Mail,
        ExportPresetKind.Standard => Strings.Preset_Standard,
        _ => Strings.Preset_HighQuality,
    };

    public static IReadOnlyList<ExportPreset> All { get; } = [Mail, Standard, HighQuality];

    /// <summary>音声のビットレート。<paramref name="channels"/> が 0 なら音声なし。</summary>
    public long AudioBps(int channels) => channels switch { <= 0 => 0, 1 => MonoAudioBps, _ => StereoAudioBps };
}
