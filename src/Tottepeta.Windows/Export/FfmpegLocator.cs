namespace Tottepeta.Windows.Export;

/// <summary>
/// ffmpeg の候補を探す。配布物は「exe の隣に ffmpeg\ffmpeg.exe」（LGPL 版）を同梱する。
/// 環境変数 TOTTEPETA_FFMPEG で指定されていればそれを最優先し、同梱が無いとき（開発中など）だけ PATH も使う。
/// 前から順に、書き出せるものを使う（<see cref="FfmpegProbe"/>）。
/// </summary>
public static class FfmpegLocator
{
    public const string EnvironmentVariable = "TOTTEPETA_FFMPEG";

    /// <summary>優先する順（環境変数 → 同梱 → PATH）。同じファイルは1度だけ。</summary>
    public static IReadOnlyList<(string Path, bool IsBundled)> Candidates()
    {
        var list = new List<(string, bool)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? path, bool bundled)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                path = System.IO.Path.GetFullPath(path);
                if (File.Exists(path) && seen.Add(path)) list.Add((path, bundled));
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { }
        }

        string baseDir = AppContext.BaseDirectory;
        Add(Environment.GetEnvironmentVariable(EnvironmentVariable), false);
        Add(System.IO.Path.Combine(baseDir, "ffmpeg", "ffmpeg.exe"), true);
        Add(System.IO.Path.Combine(baseDir, "ffmpeg.exe"), true);
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            Add(System.IO.Path.Combine(dir.Trim('"'), "ffmpeg.exe"), false);
        return list;
    }

    /// <summary>最初に見つかった候補（機能は確かめない。検証用スパイク向け）。</summary>
    public static string? Find() => Candidates() is [var first, ..] ? first.Path : null;
}
