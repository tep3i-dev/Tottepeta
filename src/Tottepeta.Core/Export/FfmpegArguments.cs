using System.Globalization;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Recording;

namespace Tottepeta.Core.Export;

/// <summary>
/// Stage2 書き出しの ffmpeg 引数を組み立てる（純粋関数）。
/// 出力は H.264 (yuv420p) + AAC / MP4 固定。<c>-pix_fmt yuv420p</c> と <c>-movflags +faststart</c> は外さないこと（仕様§4）。
/// 色は BT.709（リミテッドレンジ）に統一し、ファイルにも明記する（書かないと再生側の推測で色がずれることがある）。
/// </summary>
public static class FfmpegArguments
{
    public const string VideoCodec = "libx264";

    /// <summary>
    /// 本番の書き出し。画面素材の実測で medium より約 12% 小さく、画質も上がる（参照フレーム数と動き探索の差）。
    /// 速度は 8 スレッドで 1080p の実時間の約 2 倍。
    /// </summary>
    public const string X264Preset = "slower";

    /// <summary>大きな映像（4K 等）で <see cref="X264Preset"/> が遅すぎる場合の代わり。</summary>
    public const string X264PresetLarge = "slow";

    /// <summary>これより画素数が多い映像では <see cref="X264PresetLarge"/> を使う。</summary>
    private const long LargePixels = 2560L * 1600;

    /// <summary>予想サイズ用の解析エンコード。本番（slower）との符号量の比が約 1.0 で、実時間の約 20 倍で終わる。</summary>
    public const string AnalysisPreset = "veryfast";

    private const string ColorTags = "bt709";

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
    /// <param name="crop">映像の切り抜き範囲（<see cref="VideoCrop.Normalize"/> 済み）。カーソルを合成した後に切り抜く。</param>
    /// <returns>実行順の各パスの引数列。</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Build(
        string inputPath, PixelSize sourceSize, IReadOnlyList<string> audioInputs, string outputPath, TrimRange trim, ExportPlan plan,
        string passLogPrefix, string nullDevice, string? cursorCommandFile = null, PixelRect? crop = null)
    {
        if (plan.HasAudio != audioInputs.Count > 0)
            throw new ArgumentException("The plan's audio setting must match the audio inputs.", nameof(audioInputs));

        return plan.Mode switch
        {
            ExportEncodeMode.Crf => [Pass(inputPath, sourceSize, audioInputs, outputPath, trim, plan, pass: null, passLogPrefix, cursorCommandFile, crop)],
            ExportEncodeMode.TwoPassVbr =>
            [
                Pass(inputPath, sourceSize, audioInputs, nullDevice, trim, plan, pass: 1, passLogPrefix, cursorCommandFile, crop),
                Pass(inputPath, sourceSize, audioInputs, outputPath, trim, plan, pass: 2, passLogPrefix, cursorCommandFile, crop),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(plan)),
        };
    }

    private static List<string> Pass(
        string input, PixelSize sourceSize, IReadOnlyList<string> audioInputs, string output, TrimRange trim, ExportPlan plan, int? pass,
        string passLogPrefix, string? cursorCommandFile, PixelRect? crop)
    {
        bool isAnalysisPass = pass == 1;
        // 2パスとも同じ映像フィルタにする（解析と本番で映像が違うと統計が合わない）。
        string videoTail = VideoChain(plan.Fps, sourceSize, crop, plan.OutputSize);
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
            // スプライトは BGRA のため、重ねる前に BT.709 で YUV にしておく（自動変換は BT.601 で、色がずれる）。
            graph.Add($"[1:v]scale=out_color_matrix=bt709:out_range=tv,format=yuva420p,sendcmd=f={cursorCommandFile}[cur];"
                + $"[0:v][cur]{CursorLayer.OverlayName}=x=0:y=0:eval=frame,{videoTail}[v]");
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
        else a.AddRange(["-map", "0:v:0", "-vf", videoTail]);

        if (audioInputs.Count == 1) a.AddRange(["-map", $"{firstAudio}:a:0"]);
        else if (audioInputs.Count > 1) a.AddRange(["-map", "[a]"]);

        a.AddRange(
        [
            "-c:v", VideoCodec,
            "-preset", PresetFor(plan.OutputSize),
            "-profile:v", "high",
            "-pix_fmt", "yuv420p",
            "-g", (plan.Fps * KeyframeIntervalSeconds).ToString(CultureInfo.InvariantCulture),
            "-colorspace", ColorTags, "-color_primaries", ColorTags, "-color_trc", ColorTags, "-color_range", "tv",
        ]);

        if (plan.Mode == ExportEncodeMode.Crf)
        {
            a.AddRange(["-crf", plan.Crf.ToString(CultureInfo.InvariantCulture)]);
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

    /// <summary>
    /// 予想サイズ用の解析エンコード（録画全体、音声なし、出力は捨てる）。フレームごとの符号量を
    /// <paramref name="statsFile"/> に <c>{t} {size}</c> の形で書く（<see cref="ComplexityProfile.Parse"/> で読む）。
    /// </summary>
    public static IReadOnlyList<string> BuildAnalysis(
        string inputPath, PixelSize sourceSize, PixelRect? crop, PixelSize outputSize, string statsFile, string nullDevice)
    {
        return
        [
            "-hide_banner", "-nostdin", "-y",
            "-progress", "pipe:1", "-nostats",
            "-i", inputPath,
            "-map", "0:v:0", "-vf", VideoChain(ExportPlanner.DefaultFps, sourceSize, crop, outputSize),
            "-c:v", VideoCodec, "-preset", AnalysisPreset, "-profile:v", "high", "-pix_fmt", "yuv420p",
            "-crf", ComplexityProfile.ReferenceCrf.ToString(CultureInfo.InvariantCulture),
            "-g", (ExportPlanner.DefaultFps * KeyframeIntervalSeconds).ToString(CultureInfo.InvariantCulture),
            "-stats_enc_post", statsFile, "-stats_enc_post_fmt", "{t} {size}",
            "-an", "-f", "null", nullDevice,
        ];
    }

    /// <summary>
    /// 映像のフィルタ：fps を揃え、切り抜き、出力の大きさへ縮める（lanczos。実測で文字が最も鮮明）。
    /// 縮めない場合も scale を通し、録画ファイルの変換式（<see cref="RecordingColor"/>）から BT.709 に揃える。
    /// 入力の変換式は明示する（ffmpeg の scale はファイルの記録を読まず、既定で BT.601 とみなすため）。
    /// </summary>
    private static string VideoChain(int fps, PixelSize source, PixelRect? crop, PixelSize output) =>
        $"fps={fps}"
        + (crop is { } c ? $",crop={c.Width}:{c.Height}:{c.X}:{c.Y}" : "")
        + $",scale={output.Width}:{output.Height}:flags=lanczos"
        + $":in_color_matrix={RecordingColor.FfmpegMatrix(source.Height)}:out_color_matrix=bt709:in_range=tv:out_range=tv";

    private static string PresetFor(PixelSize output) =>
        output.Width * (long)output.Height > LargePixels ? X264PresetLarge : X264Preset;

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture);
}
