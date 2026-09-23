namespace Tottepeta.Windows.Export;

/// <summary>
/// 同梱 ffmpeg の場所を探す。配布形態は「exe の隣に ffmpeg\ffmpeg.exe」。
/// 開発時のみ、環境変数 TOTTEPETA_FFMPEG と PATH も見る。
/// </summary>
public static class FfmpegLocator
{
    public const string EnvironmentVariable = "TOTTEPETA_FFMPEG";

    public static string? Find()
    {
        string baseDir = AppContext.BaseDirectory;
        foreach (var candidate in new[]
        {
            Path.Combine(baseDir, "ffmpeg", "ffmpeg.exe"),
            Path.Combine(baseDir, "ffmpeg.exe"),
            Environment.GetEnvironmentVariable(EnvironmentVariable),
        })
        {
            if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate)) return candidate;
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim('"'), "ffmpeg.exe");
                if (File.Exists(p)) return p;
            }
            catch (ArgumentException) { }
        }
        return null;
    }
}
