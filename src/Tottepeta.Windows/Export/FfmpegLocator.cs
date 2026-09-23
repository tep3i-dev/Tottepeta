namespace Tottepeta.Windows.Export;

/// <summary>
/// ffmpeg の候補を探す。配布物は「exe の隣に ffmpeg\ffmpeg.exe」を同梱する版と同梱しない版があり、
/// 同梱が無ければ環境変数 TOTTEPETA_FFMPEG と PATH（ユーザーが入れた ffmpeg）も使う。
/// どれを使うかは機能を確かめてから決める（<see cref="FfmpegProbe"/>）。
/// </summary>
public static class FfmpegLocator
{
    public const string EnvironmentVariable = "TOTTEPETA_FFMPEG";

    /// <summary>見つかった順（同梱 → 環境変数 → PATH）。同じファイルは1度だけ。</summary>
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
        Add(System.IO.Path.Combine(baseDir, "ffmpeg", "ffmpeg.exe"), true);
        Add(System.IO.Path.Combine(baseDir, "ffmpeg.exe"), true);
        Add(Environment.GetEnvironmentVariable(EnvironmentVariable), false);
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            Add(System.IO.Path.Combine(dir.Trim('"'), "ffmpeg.exe"), false);
        return list;
    }

    /// <summary>最初に見つかった候補（機能は確かめない。検証用スパイク向け）。</summary>
    public static string? Find() => Candidates() is [var first, ..] ? first.Path : null;
}
