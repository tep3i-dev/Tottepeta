namespace Tottepeta.Core.Recording;

/// <summary>Stage1 の中間ファイル置き場（%LOCALAPPDATA%\Temp\Tottepeta\）。</summary>
public sealed class TempRecordingStore
{
    public static readonly TimeSpan RetentionPeriod = TimeSpan.FromHours(24);

    public TempRecordingStore(string rootDirectory)
    {
        RootDirectory = rootDirectory;
    }

    public string RootDirectory { get; }

    public string CreateSessionPath()
    {
        Directory.CreateDirectory(RootDirectory);
        return Path.Combine(RootDirectory, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}.mp4");
    }

    /// <summary>保持期間を過ぎた中間ファイルを削除する。使用中などで消せないものは無視する。</summary>
    public int CleanupExpired(DateTime utcNow)
    {
        if (!Directory.Exists(RootDirectory)) return 0;

        int deleted = 0;
        foreach (var file in Directory.EnumerateFiles(RootDirectory))
        {
            try
            {
                if (utcNow - File.GetLastWriteTimeUtc(file) < RetentionPeriod) continue;
                File.Delete(file);
                deleted++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return deleted;
    }
}
