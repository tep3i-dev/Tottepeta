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

    /// <param name="passLogPrefix">2パス時の統計ファイルの接頭辞（一時ディレクトリ内）。</param>
    /// <param name="nullDevice">1パス目の出力先（Windows では "NUL"）。</param>
    /// <returns>実行順の各パスの引数列。</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Build(
        string inputPath, string outputPath, TrimRange trim, ExportPlan plan, string passLogPrefix, string nullDevice)
    {
        return plan.Mode switch
        {
            ExportEncodeMode.Crf => [Pass(inputPath, outputPath, trim, plan, pass: null, passLogPrefix)],
            ExportEncodeMode.TwoPassVbr =>
            [
                Pass(inputPath, nullDevice, trim, plan, pass: 1, passLogPrefix),
                Pass(inputPath, outputPath, trim, plan, pass: 2, passLogPrefix),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(plan)),
        };
    }

    private static List<string> Pass(string input, string output, TrimRange trim, ExportPlan plan, int? pass, string passLogPrefix)
    {
        bool isAnalysisPass = pass == 1;
        var a = new List<string>
        {
            "-hide_banner", "-nostdin", "-y",
            "-progress", "pipe:1", "-nostats",
            // -ss を入力前に置く入力シーク。再エンコード時はフレーム精度で切れる。
            "-ss", Seconds(trim.Start),
            "-i", input,
            "-t", Seconds(trim.Duration),
            "-map", "0:v:0",
        };

        if (plan.HasAudio && !isAnalysisPass) a.AddRange(["-map", "0:a:0?"]);

        a.AddRange(
        [
            "-vf", $"fps={plan.Fps}",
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
