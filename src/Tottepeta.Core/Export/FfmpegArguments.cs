using System.Globalization;

namespace Tottepeta.Core.Export;

/// <summary>
/// Stage2 書き出しの ffmpeg 引数を組み立てる（純粋関数）。
/// 出力は H.264 (yuv420p) + AAC / MP4 固定。<c>-pix_fmt yuv420p</c> と <c>-movflags +faststart</c> は外さないこと（仕様§4）。
/// </summary>
public static class FfmpegArguments
{
    public const string VideoCodec = "libx264";

    /// <summary>書き出し速度と文字の可読性の釣り合い。</summary>
    public const string X264Preset = "medium";

    /// <summary>キーフレーム間隔（秒）。静止の多い資料画面では長めにして容量を本文へ回す。</summary>
    private const int KeyframeIntervalSeconds = 10;

    /// <summary>モノラル（FC）でもステレオでも、減衰させずにステレオにする。</summary>
    private const string StereoPan = "pan=stereo|FL=FL+FC|FR=FR+FC";

    /// <param name="audioInputs">書き出しに含める音声ファイル（入力ごとの WAV）。2つ以上なら混ぜて1トラックにする。</param>
    /// <param name="passLogPrefix">2パス時の統計ファイルの接頭辞（一時ディレクトリ内）。</param>
    /// <param name="nullDevice">1パス目の出力先（Windows では "NUL"）。</param>
    /// <param name="cursorCommandFile">
    /// カーソルを合成する場合の sendcmd ファイル名（作業ディレクトリからの相対）。指定時はカーソルのスプライトを
    /// 標準入力から <see cref="CursorLayer.SpriteSize"/> 四方の BGRA rawvideo で受け取る。
    /// </param>
    /// <returns>実行順の各パスの引数列。</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Build(
        string inputPath, IReadOnlyList<string> audioInputs, string outputPath, TrimRange trim, ExportPlan plan,
        string passLogPrefix, string nullDevice, string? cursorCommandFile = null)
    {
        if (plan.HasAudio != audioInputs.Count > 0)
            throw new ArgumentException("The plan's audio setting must match the audio inputs.", nameof(audioInputs));

        return plan.Mode switch
        {
            ExportEncodeMode.Crf => [Pass(inputPath, audioInputs, outputPath, trim, plan, pass: null, passLogPrefix, cursorCommandFile)],
            ExportEncodeMode.TwoPassVbr =>
            [
                Pass(inputPath, audioInputs, nullDevice, trim, plan, pass: 1, passLogPrefix, cursorCommandFile),
                Pass(inputPath, audioInputs, outputPath, trim, plan, pass: 2, passLogPrefix, cursorCommandFile),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(plan)),
        };
    }

    private static List<string> Pass(
        string input, IReadOnlyList<string> audioInputs, string output, TrimRange trim, ExportPlan plan, int? pass,
        string passLogPrefix, string? cursorCommandFile)
    {
        bool isAnalysisPass = pass == 1;
        bool withCursor = cursorCommandFile is not null;
        // 1パス目は映像の解析だけなので音声は読まない。
        if (isAnalysisPass) audioInputs = [];
        // 標準入力をスプライトの入力に使うときは -nostdin を付けない。
        var a = new List<string> { "-hide_banner" };
        if (!withCursor) a.Add("-nostdin");
        a.AddRange(
        [
            "-y",
            "-progress", "pipe:1", "-nostats",
            // -ss を入力前に置く入力シーク。再エンコード時はフレーム精度で切れる。
            "-ss", Seconds(trim.Start),
            "-i", input,
        ]);

        if (withCursor)
        {
            string size = $"{CursorLayer.SpriteSize}x{CursorLayer.SpriteSize}";
            a.AddRange(
            [
                "-f", "rawvideo", "-pix_fmt", "bgra", "-video_size", size,
                "-framerate", CursorLayer.Fps.ToString(CultureInfo.InvariantCulture),
                "-thread_queue_size", "512",
                "-i", "pipe:0",
            ]);
        }

        // 音声は映像と同じ位置から読む（WAV の入力シークはサンプル単位で正確）。
        int firstAudio = withCursor ? 2 : 1;
        foreach (var audio in audioInputs) a.AddRange(["-ss", Seconds(trim.Start), "-i", audio]);

        a.AddRange(["-t", Seconds(trim.Duration)]);

        var graph = new List<string>();
        if (withCursor)
            graph.Add($"[1:v]sendcmd=f={cursorCommandFile}[cur];[0:v][cur]{CursorLayer.OverlayName}=x=0:y=0:eval=frame,fps={plan.Fps}[v]");
        if (audioInputs.Count > 1)
        {
            // amix は最初の入力のチャンネル構成に合わせるため、モノラルのマイクが先だと PC の音までモノラルになる。
            // 先にすべてステレオに揃える（モノラルは左右に同じ音量で複製し、ステレオはそのまま通す）。
            var labels = new List<string>();
            for (int k = 0; k < audioInputs.Count; k++)
            {
                graph.Add($"[{firstAudio + k}:a]{StereoPan}[a{k}]");
                labels.Add($"[a{k}]");
            }
            // 入力の和をそのまま使う（normalize=0）。既定の平均化だと、片方が無音の区間で音量が半分になる。
            graph.Add($"{string.Concat(labels)}amix=inputs={audioInputs.Count}:duration=longest:normalize=0[a]");
        }
        if (graph.Count > 0) a.AddRange(["-filter_complex", string.Join(';', graph)]);

        if (withCursor) a.AddRange(["-map", "[v]"]);
        else a.AddRange(["-map", "0:v:0", "-vf", $"fps={plan.Fps}"]);

        if (audioInputs.Count == 1) a.AddRange(["-map", $"{firstAudio}:a:0"]);
        else if (audioInputs.Count > 1) a.AddRange(["-map", "[a]"]);

        a.AddRange(
        [
            "-c:v", VideoCodec,
            "-preset", X264Preset,
            "-profile:v", "high",
            "-pix_fmt", "yuv420p",
            "-g", (plan.Fps * KeyframeIntervalSeconds).ToString(CultureInfo.InvariantCulture),
        ]);

        if (plan.Mode == ExportEncodeMode.Crf)
        {
            a.AddRange(["-crf", plan.Crf!.Value.ToString(CultureInfo.InvariantCulture)]);
        }
        else
        {
            a.AddRange(
            [
                "-b:v", plan.VideoBitrateBps.ToString(CultureInfo.InvariantCulture),
                "-pass", pass!.Value.ToString(CultureInfo.InvariantCulture),
                "-passlogfile", passLogPrefix,
            ]);
        }

        if (isAnalysisPass)
        {
            a.AddRange(["-an", "-f", "null", output]);
            return a;
        }

        if (plan.HasAudio)
            a.AddRange(["-c:a", "aac", "-b:a", plan.AudioBitrateBps.ToString(CultureInfo.InvariantCulture)]);
        else
            a.Add("-an");

        a.AddRange(["-movflags", "+faststart", "-f", "mp4", output]);
        return a;
    }

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture);
}
