namespace Tottepeta.Core.Export;

public enum ExportPresetKind { Mail, Standard, HighQuality }

/// <summary>
/// 書き出しプリセット。ユーザーに見せるのは宛先名と予想サイズだけで、圧縮率は見せない（原則3）。
/// </summary>
public sealed record ExportPreset(ExportPresetKind Kind, string DisplayName, long? MaxBytes)
{
    // 「10MB」は 10,000,000 バイトと解釈する。10MiB より厳しい側に倒し、どちらの解釈でも上限に収まるようにする。
    public static readonly ExportPreset Mail = new(ExportPresetKind.Mail, "メール用", 10_000_000);
    public static readonly ExportPreset Standard = new(ExportPresetKind.Standard, "標準", 25_000_000);
    public static readonly ExportPreset HighQuality = new(ExportPresetKind.HighQuality, "高画質", null);

    public static IReadOnlyList<ExportPreset> All { get; } = [Mail, Standard, HighQuality];
}
