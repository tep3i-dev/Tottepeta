using System.Text.Json;

namespace Tottepeta.Core.Recording;

/// <summary>
/// 中間ファイルの隣に置く、録画 1 回分の記録（<c>&lt;録画名&gt;.json</c>）。アプリが落ちても次の起動で録画を復元できるよう、
/// 録画の開始時に書き、録画中は経過時間を、停止時に確定した長さを書き足す。書き出した・破棄した録画は中間ファイルと一緒に消える。
/// </summary>
/// <param name="ProcessId">録画したアプリのプロセス。動いている間は復元の対象にしない。</param>
/// <param name="ProcessStartedUtc">同じ番号の別のプロセスと見分けるための、そのプロセスの起動時刻。</param>
/// <param name="Elapsed">記録した時点までの長さ。<paramref name="Completed"/> なら確定した長さ。</param>
/// <param name="Completed">録画を正しく止めて、映像と音声のファイルが確定している。</param>
public sealed record RecordingManifest(
    int Width,
    int Height,
    double DisplayScale,
    IReadOnlyList<RecordedAudioTrack> AudioTracks,
    DateTime StartedUtc,
    int ProcessId,
    DateTime ProcessStartedUtc,
    TimeSpan Elapsed = default,
    bool Completed = false)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string PathFor(string videoPath) => Path.ChangeExtension(videoPath, ".json");

    /// <summary>書きかけで落ちても前の内容が残るよう、別名に書いてから置き換える。</summary>
    public void Save(string videoPath)
    {
        string path = PathFor(videoPath);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>読めなければ null（壊れている・無い）。</summary>
    public static RecordingManifest? TryLoad(string videoPath)
    {
        try
        {
            string path = PathFor(videoPath);
            return File.Exists(path) ? JsonSerializer.Deserialize<RecordingManifest>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>復元した録画。カーソルの軌跡は残していないので含めない。</summary>
    public RecordingResult ToResult(string videoPath, TimeSpan duration) =>
        new(videoPath, duration, new Capture.PixelSize(Width, Height),
            [.. AudioTracks.Where(t => File.Exists(t.Path))], Cursor: null, DisplayScale);
}
