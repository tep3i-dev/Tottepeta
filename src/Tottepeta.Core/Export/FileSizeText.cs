using System.Globalization;

namespace Tottepeta.Core.Export;

/// <summary>ファイルサイズの表示文字列（プリセットの上限と同じ10進単位で表す）。</summary>
public static class FileSizeText
{
    public static string Format(long bytes)
    {
        var ci = CultureInfo.InvariantCulture;
        return bytes switch
        {
            < 1_000 => $"{bytes} B",
            < 1_000_000 => (bytes / 1_000.0).ToString("0", ci) + " KB",
            < 100_000_000 => (bytes / 1_000_000.0).ToString("0.0", ci) + " MB",
            < 1_000_000_000 => (bytes / 1_000_000.0).ToString("0", ci) + " MB",
            _ => (bytes / 1_000_000_000.0).ToString("0.0", ci) + " GB",
        };
    }
}
