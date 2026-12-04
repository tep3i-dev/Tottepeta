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

    /// <summary>
    /// 録画 1 回分の中間ファイル（映像と、同じ名前で始まる入力ごとの WAV）を削除する。保存せずに閉じた・書き出しが済んだ録画に使う。
    /// この置き場の外のファイルは消さない。使用中などで消せないものは <see cref="CleanupExpired"/> に任せる。
    /// </summary>
    /// <returns>削除できたファイルの数。</returns>
    public int Delete(RecordingResult recording)
    {
        string video = Path.GetFullPath(recording.TempFilePath);
        if (!string.Equals(Path.GetDirectoryName(video), Path.GetFullPath(RootDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(RootDirectory))
            return 0;

        int deleted = 0;
        // 書けずに録画結果から外した音声の WAV も残さないよう、録画の名前（拡張子の前）で探す。
        foreach (var file in Directory.EnumerateFiles(RootDirectory, Path.GetFileNameWithoutExtension(video) + ".*"))
        {
            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return deleted;
    }

    /// <summary>
    /// 書き出しも破棄もされずに残っている録画（アプリが途中で落ちた）。新しい順。
    /// 録画したプロセスがまだ動いているもの（別に起動している Tottepeta が使用中）は含めない。
    /// </summary>
    /// <param name="isRunning">記録したプロセス（番号と起動時刻）がまだ動いているか。</param>
    public IReadOnlyList<(string VideoPath, RecordingManifest Manifest)> FindRecoverable(Func<int, DateTime, bool> isRunning)
    {
        if (!Directory.Exists(RootDirectory)) return [];

        var found = new List<(string, RecordingManifest)>();
        foreach (var json in Directory.EnumerateFiles(RootDirectory, "*.json"))
        {
            string video = Path.ChangeExtension(json, ".mp4");
            if (RecordingManifest.TryLoad(video) is not { } manifest) continue;
            try
            {
                if (!File.Exists(video) || new FileInfo(video).Length == 0) continue;
            }
            catch (IOException) { continue; }
            if (isRunning(manifest.ProcessId, manifest.ProcessStartedUtc)) continue;
            found.Add((video, manifest));
        }
        return [.. found.OrderByDescending(f => f.Item2.StartedUtc)];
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
