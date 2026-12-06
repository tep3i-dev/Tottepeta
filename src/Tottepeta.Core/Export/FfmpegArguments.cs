using System.Globalization;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Recording;

namespace Tottepeta.Core.Export;

/// <summary>
/// Stage2 書き出しの ffmpeg 引数を組み立てる（純粋関数）。
/// 出力は H.264 (yuv420p) + AAC / MP4 固定。<c>-pix_fmt yuv420p</c> と <c>-movflags +faststart</c> は外さないこと（仕様§4）。
/// 色は BT.709（リミテッドレンジ）に統一し、ファイルにも明記する（書かないと再生側の推測で色がずれることがある）。
/// 録画の映像は ffmpeg に読ませず、Media Foundation でデコードした NV12 を名前付きパイプから rawvideo で受け取る
/// （ffmpeg 自身の H.264 デコーダを配布物に含めないため。docs/implementation-plan.md §5.2-14）。
/// パイプには書き出す範囲の先頭から <see cref="SourceFps"/> の一定間隔で並べたフレームを流す（<see cref="ConstantFrameRateSchedule"/>）。
/// </summary>
public static class FfmpegArguments
{
    private const string ColorTags = "bt709";

    /// <summary>キーフレーム間隔（秒）。静止の多い資料画面では長めにして容量を本文へ回す。</summary>
    private const int KeyframeIntervalSeconds = 10;

    /// <summary>同梱版の AAC エンコーダ（Windows の AAC エンコーダ）。</summary>
    public const string DefaultAacEncoder = "aac_mf";

    /// <summary>パイプで受け取る録画の映像のフレームレート（収録と同じ）。</summary>
    public const int SourceFps = RecordingPipeline.Fps;

    /// <summary>
    /// パイプの NV12 を、最初に yuv420p へ並べ替える（大きさを変えないので画素は変わらない）。
    /// NV12 のまま変換式の変わる scale（BT.601 → BT.709）や overlay に入れると、ffmpeg が MP4 を直接読んでいたとき
    /// （デコーダの出力は yuv420p）と丸めが変わり、書き出しの結果がわずかに違ってしまう（実測）。
    /// </summary>
    private const string SourceFormat = "format=yuv420p";

    /// <summary>モノラル（FC）でもステレオでも、減衰させずにステレオにする。</summary>
    private const string StereoPan = "pan=stereo|FL=FL+FC|FR=FR+FC";

    /// <param name="videoInput">録画の映像を流す名前付きパイプ（トリムの開始位置からの NV12。<see cref="SourceFps"/> の一定間隔）。</param>
    /// <param name="sourceSize">録画の映像の大きさ（パイプのフレームの大きさ）。</param>
    /// <param name="audioInputs">書き出しに含める音声ファイル（入力ごとの WAV）。2つ以上なら混ぜて1トラックにする。</param>
    /// <param name="passLogPrefix">2パス時の統計ファイルの接頭辞（一時ディレクトリ内）。</param>
    /// <param name="nullDevice">1パス目の出力先（Windows では "NUL"）。</param>
    /// <param name="cursorCommandFile">
    /// カーソルを合成する場合の sendcmd ファイル名（作業ディレクトリからの相対）。指定時はカーソルのスプライトを
    /// 標準入力から <see cref="CursorLayer.SpriteSize"/> 四方の BGRA rawvideo で受け取る。
    /// </param>
    /// <param name="crop">映像の切り抜き範囲（<see cref="VideoCrop.Normalize"/> 済み）。カーソルを合成した後に切り抜く。</param>
    /// <param name="aacEncoder">音声の AAC エンコーダ（<see cref="FfmpegCapabilities.AacEncoder"/>）。</param>
    /// <returns>実行順の各パスの引数列。</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Build(
        string videoInput, PixelSize sourceSize, IReadOnlyList<string> audioInputs, string outputPath, TrimRange trim, ExportPlan plan,
        string passLogPrefix, string nullDevice, string? cursorCommandFile = null, PixelRect? crop = null, string aacEncoder = DefaultAacEncoder)
    {
        if (plan.HasAudio != audioInputs.Count > 0)
            throw new ArgumentException("The plan's audio setting must match the audio inputs.", nameof(audioInputs));

        return plan.Mode switch
        {
            ExportEncodeMode.Crf => [Pass(videoInput, sourceSize, audioInputs, outputPath, trim, plan, pass: null, passLogPrefix, cursorCommandFile, crop, aacEncoder)],
            ExportEncodeMode.TwoPassVbr =>
            [
                Pass(videoInput, sourceSize, audioInputs, nullDevice, trim, plan, pass: 1, passLogPrefix, cursorCommandFile, crop, aacEncoder),
                Pass(videoInput, sourceSize, audioInputs, outputPath, trim, plan, pass: 2, passLogPrefix, cursorCommandFile, crop, aacEncoder),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(plan)),
        };
    }

    private static List<string> Pass(
        string input, PixelSize sourceSize, IReadOnlyList<string> audioInputs, string output, TrimRange trim, ExportPlan plan, int? pass,
        string passLogPrefix, string? cursorCommandFile, PixelRect? crop, string aacEncoder)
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
        ]);
        // 映像はトリムの開始位置から流れてくるので、シークしない。
        a.AddRange(RawVideoInput(input, sourceSize));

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
            // スプライトは BGRA のため、重ねる前に録画と同じ変換式で YUV にしておく。後段の scale が録画の変換式から BT.709 に
            // 揃えるので、スプライトもそれに合わせる（常に BT.709 にすると、BT.601 の小さい録画で色が二重に変換されてずれる）。
            graph.Add($"[0:v]{SourceFormat}[src];"
                + $"[1:v]scale=out_color_matrix={RecordingColor.FfmpegMatrix(sourceSize.Height)}:out_range=tv,format=yuva420p,sendcmd=f={cursorCommandFile}[cur];"
                + $"[src][cur]{CursorLayer.OverlayName}=x=0:y=0:eval=frame,{videoTail}[v]");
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
        else a.AddRange(["-map", "0:v:0", "-vf", $"{SourceFormat},{videoTail}"]);

        if (audioInputs.Count == 1) a.AddRange(["-map", $"{firstAudio}:a:0"]);
        else if (audioInputs.Count > 1) a.AddRange(["-map", "[a]"]);

        a.AddRange(EncoderSettings.CodecArgs(plan.Encoder, plan.OutputSize));
        a.AddRange(
        [
            "-g", (plan.Fps * KeyframeIntervalSeconds).ToString(CultureInfo.InvariantCulture),
            "-colorspace", ColorTags, "-color_primaries", ColorTags, "-color_trc", ColorTags, "-color_range", "tv",
        ]);

        a.AddRange(EncoderSettings.ColorTagFilterArgs(plan.Encoder));
        if (plan.Mode == ExportEncodeMode.Crf)
        {
            a.AddRange(EncoderSettings.QualityArgs(plan.Encoder, plan.Crf));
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
            a.AddRange(["-c:a", aacEncoder, "-b:a", plan.AudioBitrateBps.ToString(CultureInfo.InvariantCulture)]);
        else
            a.Add("-an");

        a.AddRange(["-movflags", "+faststart", "-f", "mp4", output]);
        return a;
    }

    /// <summary>
    /// 録画の映像の入力（Media Foundation でデコードした NV12 を、時刻のない一定間隔のフレームとして受け取る）。
    /// 色の記録は録画ファイルと同じものを付ける（<see cref="RecordingColor"/>）。rawvideo には記録が無い。
    /// 記録が分からない（unknown）映像にカーソルを重ねると、ffmpeg がスプライトを BT.601 とみなして変換し直すことがある
    /// （MP4 を直接読んでいたときは、1080p などでカーソルの色がこれでずれていた。実測）。
    /// </summary>
    private static string[] RawVideoInput(string videoInput, PixelSize sourceSize) =>
    [
        "-f", "rawvideo", "-pix_fmt", "nv12", "-video_size", $"{sourceSize.Width}x{sourceSize.Height}",
        "-framerate", SourceFps.ToString(CultureInfo.InvariantCulture),
        "-colorspace", RecordingColor.UsesBt601(sourceSize.Height) ? "bt470bg" : "bt709",
        "-color_primaries", ColorTags, "-color_trc", ColorTags, "-color_range", "tv",
        "-i", videoInput,
    ];

    /// <summary>
    /// 予想サイズ用の解析エンコード（録画全体、音声なし、出力は捨てる）。フレームごとの符号量を
    /// <paramref name="statsFile"/> に <c>{t} {size}</c> の形で書く（<see cref="ComplexityProfile.Parse"/> で読む）。
    /// </summary>
    /// <param name="videoInput">録画全体の映像を流す名前付きパイプ（<see cref="Build"/> と同じ形式）。</param>
    /// <param name="encoder">書き出しと同じエンコーダ（libx264 は高速な設定で代用する）。</param>
    public static IReadOnlyList<string> BuildAnalysis(
        string videoInput, PixelSize sourceSize, PixelRect? crop, PixelSize outputSize, string statsFile, string nullDevice,
        VideoEncoder encoder = VideoEncoder.X264)
    {
        var a = new List<string>
        {
            "-hide_banner", "-nostdin", "-y",
            "-progress", "pipe:1", "-nostats",
        };
        a.AddRange(RawVideoInput(videoInput, sourceSize));
        a.AddRange(["-map", "0:v:0", "-vf", $"{SourceFormat},{VideoChain(ExportPlanner.DefaultFps, sourceSize, crop, outputSize)}"]);
        a.AddRange(EncoderSettings.CodecArgs(encoder, outputSize, analysis: true));
        a.AddRange(EncoderSettings.QualityArgs(encoder, ComplexityProfile.ReferenceCrf));
        a.AddRange(
        [
            "-g", (ExportPlanner.DefaultFps * KeyframeIntervalSeconds).ToString(CultureInfo.InvariantCulture),
            "-stats_enc_post", statsFile, "-stats_enc_post_fmt", "{t} {size}",
            "-an", "-f", "null", nullDevice,
        ]);
        return a;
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

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture);
}
