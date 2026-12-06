using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class FfmpegArgumentsTests
{
    private static readonly TrimRange Trim = new(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(61.5));
    private static readonly PixelSize FullHd = new(1920, 1080);
    private const string VideoPipe = @"\\.\pipe\tottepeta-test";

    /// <summary>画質基準（見積もりが小さい）か、上限から逆算した2パス（見積もりが大きい）の計画。</summary>
    private static ExportPlan Plan(ExportPreset preset, bool audio, bool twoPass = false, PixelSize? output = null) =>
        new ExportPlanner().Plan(preset, Trim.Duration, audio ? 2 : 0, output ?? FullHd, twoPass ? 100_000_000 : 1_000_000).Plan!;

    private static IReadOnlyList<IReadOnlyList<string>> Build(ExportPlan plan, string? cursor = null, PixelRect? crop = null) =>
        FfmpegArguments.Build(VideoPipe, FullHd, plan.HasAudio ? ["mic.wav"] : [], "out.mp4", Trim, plan, "log", "NUL", cursor, crop);

    [Fact]
    public void AacEncoder_IsTheOneTheProbeChose()
    {
        var plan = Plan(ExportPreset.Mail, true);
        var output = FfmpegArguments.Build(VideoPipe, FullHd, ["mic.wav"], "out.mp4", Trim, plan, "log", "NUL", aacEncoder: "aac")[^1];
        Assert.Equal("aac", ValueAfter(output, "-c:a"));
    }

    private static string ValueAfter(IReadOnlyList<string> args, string flag) => args[args.ToList().IndexOf(flag) + 1];

    /// <summary>入力（映像のパイプ）と出力の両方に付くオプションの、後ろ側（出力・カーソルの入力）の値。</summary>
    private static string LastValueAfter(IReadOnlyList<string> args, string flag) => args[args.ToList().LastIndexOf(flag) + 1];

    private const string Scale1080 = "scale=1920:1080:flags=lanczos:in_color_matrix=bt709:out_color_matrix=bt709:in_range=tv:out_range=tv";

    [Fact]
    public void QualityMode_IsSinglePassCrf()
    {
        var passes = Build(Plan(ExportPreset.Mail, true));

        var output = Assert.Single(passes);
        Assert.Equal("26", ValueAfter(output, "-crf"));
        Assert.DoesNotContain("-pass", output);
        Assert.DoesNotContain("-b:v", output);
    }

    [Fact]
    public void TwoPass_ProducesAnalysisPassThenOutputPass()
    {
        var passes = Build(Plan(ExportPreset.Mail, true, twoPass: true));

        Assert.Equal(2, passes.Count);
        Assert.Equal("1", ValueAfter(passes[0], "-pass"));
        Assert.Equal("2", ValueAfter(passes[1], "-pass"));
        Assert.Contains("-an", passes[0]);
        Assert.Equal("NUL", passes[0][^1]);
        Assert.Equal("out.mp4", passes[1][^1]);
        Assert.Equal(ValueAfter(passes[0], "-b:v"), ValueAfter(passes[1], "-b:v"));
        Assert.DoesNotContain("-crf", passes[1]);
    }

    [Theory]
    [InlineData(ExportPresetKind.Mail, "96000")]
    [InlineData(ExportPresetKind.Standard, "128000")]
    [InlineData(ExportPresetKind.HighQuality, "160000")]
    public void OutputPass_AlwaysH264Yuv420pBt709FaststartMp4(ExportPresetKind kind, string audioBps)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);
        var output = Build(Plan(preset, true))[^1];

        Assert.Equal("libx264", ValueAfter(output, "-c:v"));
        Assert.Equal("slower", ValueAfter(output, "-preset"));
        Assert.Equal("yuv420p", LastValueAfter(output, "-pix_fmt"));
        Assert.Equal("bt709", ValueAfter(output, "-colorspace"));
        Assert.Equal("bt709", ValueAfter(output, "-color_primaries"));
        Assert.Equal("bt709", ValueAfter(output, "-color_trc"));
        Assert.Equal("tv", ValueAfter(output, "-color_range"));
        Assert.Equal("+faststart", ValueAfter(output, "-movflags"));
        Assert.Equal("mp4", LastValueAfter(output, "-f"));
        Assert.Equal("aac_mf", ValueAfter(output, "-c:a"));
        Assert.Equal(audioBps, ValueAfter(output, "-b:a"));
    }

    [Fact]
    public void LargeOutput_UsesFasterPreset()
    {
        var output = Build(Plan(ExportPreset.HighQuality, false, output: new PixelSize(3840, 2160)))[^1];
        Assert.Equal("slow", ValueAfter(output, "-preset"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Video_IsRawNv12FromThePipe_AtTheRecordingRate(bool twoPass)
    {
        foreach (var args in Build(Plan(ExportPreset.Mail, true, twoPass), "cur.txt"))
        {
            var list = args.ToList();
            int i = list.IndexOf(VideoPipe);
            Assert.Equal("-i", list[i - 1]);
            Assert.Equal(list.IndexOf("-i"), i - 1);   // 映像が入力 0
            Assert.Equal(
                ["-f", "rawvideo", "-pix_fmt", "nv12", "-video_size", "1920x1080", "-framerate", "24",
                 "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv"],
                list[(i - 17)..(i - 1)]);
        }
    }

    [Fact]
    public void Trim_SeeksOnlyTheAudio_AndLimitsTheDuration()
    {
        // 映像はトリムの開始位置から流れてくる（シークは読み込み側）。音声の WAV だけ入力シークする。
        var args = Build(Plan(ExportPreset.HighQuality, true))[0].ToList();

        int ss = args.IndexOf("-ss");
        Assert.Equal("1.500", args[ss + 1]);
        Assert.Equal("mic.wav", args[ss + 3]);
        Assert.Equal(1, args.Count(a => a == "-ss"));
        Assert.Equal("60.000", ValueAfter(args, "-t"));
    }

    [Fact]
    public void AudioOff_AddsAnAndNoAacOrAudioMap()
    {
        var output = Build(Plan(ExportPreset.Standard, false))[^1];

        Assert.Contains("-an", output);
        Assert.DoesNotContain("aac", output);
        Assert.DoesNotContain("mic.wav", output);
    }

    [Fact]
    public void SingleAudioInput_IsSeekedLikeVideo_AndMappedDirectly()
    {
        var passes = Build(Plan(ExportPreset.Mail, true, twoPass: true));

        Assert.DoesNotContain("mic.wav", passes[0]);   // 解析パスは音声を読まない
        var output = passes[^1].ToList();
        int i = output.IndexOf("mic.wav");
        Assert.Equal("-i", output[i - 1]);
        Assert.Equal("1.500", output[i - 2]);
        Assert.Equal("-ss", output[i - 3]);
        Assert.Contains("1:a:0", output);
        Assert.DoesNotContain("-filter_complex", output);
    }

    [Fact]
    public void TwoAudioInputs_AreMixedWithoutNormalizing_AfterCursorInput()
    {
        var plan = Plan(ExportPreset.HighQuality, true);
        var output = FfmpegArguments.Build(VideoPipe, FullHd, ["mic.wav", "system.wav"], "out.mp4", Trim, plan, "log", "NUL", "cur.txt")[^1];

        var graph = ValueAfter(output, "-filter_complex");
        Assert.Contains("[v]", graph);
        // 0: 録画, 1: カーソル（標準入力）, 2・3: 音声
        Assert.Contains(";[2:a]pan=stereo|FL=FL+FC|FR=FR+FC[a0];[3:a]pan=stereo|FL=FL+FC|FR=FR+FC[a1];", graph);
        Assert.EndsWith(";[a0][a1]amix=inputs=2:duration=longest:normalize=0[a]", graph);
        var maps = output.Select((a, k) => (a, k)).Where(x => x.a == "-map").Select(x => output[x.k + 1]).ToList();
        Assert.Equal(["[v]", "[a]"], maps);
    }

    [Fact]
    public void AudioInputs_MustMatchPlan()
    {
        Assert.Throws<ArgumentException>(() =>
            FfmpegArguments.Build(VideoPipe, FullHd, [], "out.mp4", Trim, Plan(ExportPreset.Mail, true), "log", "NUL"));
    }

    [Theory]
    [InlineData(ExportPresetKind.Mail, true)]
    [InlineData(ExportPresetKind.HighQuality, false)]
    public void WithCursor_OverlaysSpriteFromStdin_InEveryPass(ExportPresetKind kind, bool twoPass)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);
        var plan = Plan(preset, true, twoPass);
        var passes = Build(plan, "cur.txt");

        foreach (var args in passes)
        {
            Assert.DoesNotContain("-nostdin", args);
            Assert.DoesNotContain("-vf", args);
            Assert.Equal("-i", args[args.ToList().IndexOf("pipe:0") - 1]);
            Assert.Equal("256x256", LastValueAfter(args, "-video_size"));
            Assert.Equal("[v]", ValueAfter(args, "-map"));
            var graph = ValueAfter(args, "-filter_complex");
            // 録画の NV12 は重ねる前に yuv420p に並べ替え、スプライトは BT.709 で YUV にしてから重ねる。
            Assert.StartsWith("[0:v]format=yuv420p[src];[1:v]scale=out_color_matrix=bt709:out_range=tv,format=yuva420p,sendcmd=f=cur.txt[cur];[src][cur]", graph);
            Assert.Contains("overlay@cursor=x=0:y=0:eval=frame", graph);
            Assert.EndsWith($"fps={plan.Fps},{Scale1080}[v]", graph);
            // 0: 録画の映像（パイプ）、1: カーソル（標準入力）。
            Assert.True(args.ToList().IndexOf(VideoPipe) < args.ToList().IndexOf("pipe:0"));
        }
        Assert.Equal("aac_mf", ValueAfter(passes[^1], "-c:a"));
    }

    [Fact]
    public void WithoutCursor_KeepsStdinDisabled()
    {
        var args = Build(Plan(ExportPreset.HighQuality, false))[0];
        Assert.Contains("-nostdin", args);
        Assert.DoesNotContain("pipe:0", args);
    }

    [Fact]
    public void Crop_ThenShrink_InBothPasses()
    {
        var crop = new PixelRect(100, 50, 640, 360);
        var plan = Plan(ExportPreset.Mail, true, twoPass: true, output: new PixelSize(426, 240));
        var passes = Build(plan, crop: crop);

        Assert.All(passes, p => Assert.Equal(
            "format=yuv420p,fps=24,crop=640:360:100:50,scale=426:240:flags=lanczos:in_color_matrix=bt709:out_color_matrix=bt709:in_range=tv:out_range=tv",
            ValueAfter(p, "-vf")));
    }

    [Fact]
    public void Crop_WithCursor_CutsAfterOverlay()
    {
        var crop = new PixelRect(100, 50, 640, 360);
        var plan = Plan(ExportPreset.HighQuality, false, output: new PixelSize(640, 360));
        var output = Build(plan, "cur.txt", crop)[^1];

        // カーソルは元の映像座標で重ねてから切り抜く。
        Assert.Contains("eval=frame,fps=24,crop=640:360:100:50,scale=640:360:", ValueAfter(output, "-filter_complex"));
    }

    [Fact]
    public void SmallRecording_IsConvertedFromBt601()
    {
        // 高さ 576 以下の録画は Windows の変換で BT.601 になっている。
        var plan = Plan(ExportPreset.HighQuality, false, output: new PixelSize(800, 500));
        var output = FfmpegArguments.Build(VideoPipe, new PixelSize(800, 500), [], "out.mp4", Trim, plan, "log", "NUL")[^1];

        Assert.Contains("in_color_matrix=bt601:out_color_matrix=bt709", ValueAfter(output, "-vf"));
    }

    [Fact]
    public void SmallRecording_CursorSpriteUsesTheRecordingMatrix_AndInputIsTaggedBt601()
    {
        // 後段の scale が BT.601 → BT.709 に揃えるので、スプライトも BT.601 で YUV にしてから重ねる。
        var small = new PixelSize(800, 500);
        var plan = Plan(ExportPreset.HighQuality, false, output: small);
        var output = FfmpegArguments.Build(VideoPipe, small, [], "out.mp4", Trim, plan, "log", "NUL", "cur.txt")[^1];

        Assert.Contains("[1:v]scale=out_color_matrix=bt601:out_range=tv,format=yuva420p,", ValueAfter(output, "-filter_complex"));
        Assert.Equal("bt470bg", ValueAfter(output, "-colorspace"));   // 入力（パイプ）の記録
        Assert.Equal("bt709", LastValueAfter(output, "-colorspace"));  // 出力の記録
    }

    [Fact]
    public void FpsFallback_IsAppliedAsFilter_WithoutChangingResolution()
    {
        var plan = new ExportPlanner().Plan(ExportPreset.Mail, TimeSpan.FromSeconds(300), 2, FullHd, 50_000_000).Plan!;
        var output = Build(plan)[^1];

        Assert.Equal(15, plan.Fps);
        Assert.Equal($"format=yuv420p,fps=15,{Scale1080}", ValueAfter(output, "-vf"));
        Assert.Equal("150", ValueAfter(output, "-g"));
    }

    [Fact]
    public void Analysis_IsFastCrfEncodeWithPerFrameStats()
    {
        var crop = new PixelRect(0, 0, 1280, 720);
        var args = FfmpegArguments.BuildAnalysis(VideoPipe, FullHd, crop, new PixelSize(1280, 720), "stats.txt", "NUL").ToList();

        Assert.Equal("veryfast", ValueAfter(args, "-preset"));
        Assert.Equal("23", ValueAfter(args, "-crf"));
        Assert.Equal("stats.txt", ValueAfter(args, "-stats_enc_post"));
        Assert.Equal("{t} {size}", ValueAfter(args, "-stats_enc_post_fmt"));
        Assert.StartsWith("format=yuv420p,fps=24,crop=1280:720:0:0,scale=1280:720:", ValueAfter(args, "-vf"));
        Assert.Contains("-an", args);
        Assert.DoesNotContain("-ss", args);   // トリムを変えても解析し直さなくて済むよう、録画全体を解析する
        Assert.Equal("rawvideo", ValueAfter(args, "-f"));
        Assert.Equal(VideoPipe, ValueAfter(args, "-i"));
        Assert.Equal("NUL", args[^1]);
    }
}
