using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Text;
using System.Text.Json;
using Tottepeta.Core.Diagnostics;

namespace Tottepeta.App.Services;

/// <summary>
/// 異常終了の検出。起動中は印（<c>running-&lt;PID&gt;.json</c>）を置き、正常に終わったら消す。
/// 次の起動で、動いていないプロセスの印が残っていれば異常終了とみなし、その時間帯の Windows のイベントログをログへ写す
/// （ネイティブ側で落ちた場合、.NET の例外ハンドラは呼ばれず、アプリのログには何も残らないため）。
/// </summary>
public sealed class CrashGuard
{
    private sealed record Marker(int ProcessId, DateTime ProcessStartedUtc, string Version);

    private readonly string _directory;
    private readonly string _ownPath;

    public CrashGuard(string directory)
    {
        _directory = directory;
        _ownPath = Path.Combine(directory, $"running-{Environment.ProcessId}.json");
    }

    /// <summary>今のプロセスの起動時刻（UTC）。</summary>
    public static DateTime CurrentProcessStartedUtc { get; } = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>
    /// 前回までに異常終了したプロセスを調べてログに残し、今回の印を置く。異常終了が見つかれば、その起動時刻（新しいもの）を返す。
    /// </summary>
    public DateTime? Begin()
    {
        DateTime? crashed = null;
        try
        {
            Directory.CreateDirectory(_directory);
            foreach (var path in Directory.EnumerateFiles(_directory, "running-*.json"))
            {
                Marker? marker = null;
                try { marker = JsonSerializer.Deserialize<Marker>(File.ReadAllText(path)); }
                catch (Exception ex) when (ex is IOException or JsonException) { }
                if (marker is not null && IsRunning(marker.ProcessId, marker.ProcessStartedUtc)) continue;

                if (marker is not null)
                {
                    Log.Error($"前回の Tottepeta（{marker.Version}、{marker.ProcessStartedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} 起動、PID {marker.ProcessId}）は正常に終了しませんでした"
                        + Environment.NewLine + WindowsEventsSince(marker.ProcessStartedUtc));
                    if (crashed is null || marker.ProcessStartedUtc > crashed) crashed = marker.ProcessStartedUtc;
                }
                try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            File.WriteAllText(_ownPath, JsonSerializer.Serialize(new Marker(Environment.ProcessId, CurrentProcessStartedUtc, AppVersion.Display)));
        }
        catch (Exception ex)
        {
            Log.Error("起動中の印を置けませんでした", ex);
        }
        return crashed;
    }

    /// <summary>正常に終わる。</summary>
    public void End()
    {
        try { File.Delete(_ownPath); } catch (Exception) { }
    }

    /// <summary>そのプロセス（番号と起動時刻）がまだ動いているか。番号は使い回されるので起動時刻でも確かめる。</summary>
    public static bool IsRunning(int processId, DateTime processStartedUtc)
    {
        try
        {
            using var p = Process.GetProcessById(processId);
            return Math.Abs((p.StartTime.ToUniversalTime() - processStartedUtc).TotalSeconds) < 2;
        }
        catch (Exception)
        {
            // 終了している・権限が無い（別ユーザーのプロセス＝この Tottepeta ではない）。
            return false;
        }
    }

    /// <summary>その時刻以降の、Tottepeta についてのアプリケーションエラーの記録（Windows のイベントログ）。</summary>
    private static string WindowsEventsSince(DateTime sinceUtc)
    {
        try
        {
            string since = sinceUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            string query = "*[System[(Provider[@Name='Application Error'] or Provider[@Name='.NET Runtime'] or Provider[@Name='Windows Error Reporting'] or Provider[@Name='Application Hang'])"
                + $" and TimeCreated[@SystemTime>='{since}']]]";
            using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, query));
            var text = new StringBuilder();
            int count = 0;
            for (var record = reader.ReadEvent(); record is not null && count < 5; record = reader.ReadEvent())
            {
                using (record)
                {
                    string message;
                    try { message = record.FormatDescription() ?? ""; }
                    catch (EventLogException) { message = ""; }
                    if (!message.Contains("Tottepeta", StringComparison.OrdinalIgnoreCase)) continue;
                    text.AppendLine($"--- Windows のイベントログ：{record.ProviderName}（{record.TimeCreated:yyyy-MM-dd HH:mm:ss}）");
                    text.AppendLine(message.Length > 4000 ? message[..4000] : message);
                    count++;
                }
            }
            return count > 0 ? text.ToString() : "（Windows のイベントログに Tottepeta の記録はありませんでした。PC の電源が落ちた・強制終了された可能性があります）";
        }
        catch (Exception ex)
        {
            return $"（Windows のイベントログを読めませんでした：{ex.Message}）";
        }
    }
}
