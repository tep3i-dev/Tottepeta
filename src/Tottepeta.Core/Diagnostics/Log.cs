using System.Diagnostics;
using System.Text;

namespace Tottepeta.Core.Diagnostics;

/// <summary>
/// エラーの記録。リリース版でも原因を追えるよう、ファイルに追記する（<see cref="Initialize"/> 前は Debug 出力だけ）。
/// 通信はしない。大きくなったら 1 世代だけ残して作り直す。
/// </summary>
public static class Log
{
    /// <summary>これを超えたら .old に退避して作り直す。</summary>
    public const long MaxBytes = 1L << 20;

    private static readonly object Gate = new();
    private static string? _path;

    /// <summary>ログファイルの場所。未設定なら null。</summary>
    public static string? FilePath => _path;

    /// <summary>記録先を決める。null で記録をやめる（テスト用）。</summary>
    public static void Initialize(string? path)
    {
        lock (Gate) _path = path;
    }

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        var text = new StringBuilder()
            .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(' ')
            .Append(level).Append(" [").Append(Environment.CurrentManagedThreadId).Append("] ")
            .Append(message);
        if (ex is not null) text.AppendLine().Append(ex);
        var line = text.AppendLine().ToString();

        Debug.Write(line);
        lock (Gate)
        {
            if (_path is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                var info = new FileInfo(_path);
                if (info.Exists && info.Length > MaxBytes) File.Move(_path, _path + ".old", overwrite: true);
                File.AppendAllText(_path, line, Encoding.UTF8);
            }
            catch (Exception)
            {
                // 記録に失敗しても本来の処理は止めない（ディスク満杯など）。
            }
        }
    }
}
