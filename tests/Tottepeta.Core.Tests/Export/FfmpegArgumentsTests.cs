using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class FfmpegArgumentsTests
{
    private static readonly TrimRange Trim = new(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(61.5));

    private static ExportPlan Plan(ExportPreset preset, bool audio) =>
        new BitrateCalculator().Calculate(preset, Trim.Duration, audio, new PixelSize(1920, 1080)).Plan!;

    private static IReadOnlyList<IReadOnlyList<string>> Build(ExportPlan plan, string? cursor = null) =>
        FfmpegArguments.Build("in.mp4", plan.HasAudio ? ["mic.wav"] : [], "out.mp4", Trim, plan, "log", "NUL", cursor);

    private static string ValueAfter(IReadOnlyList<string> args, string flag) => args[args.ToList().IndexOf(flag) + 1];

    [Fact]
    public void Vbr_ProducesAnalysisPassThenOutputPass()
    {
        var passes = Build(Plan(ExportPreset.Mail, true));

        Assert.Equal(2, passes.Count);
        Assert.Equal("1", ValueAfter(passes[0], "-pass"));
        Assert.Equal("2", ValueAfter(passes[1], "-pass"));
        Assert.Contains("-an", passes[0]);
        Assert.Equal("NUL", passes[0][^1]);
        Assert.Equal("out.mp4", passes[1][^1]);
        Assert.Equal(ValueAfter(passes[0], "-b:v"), ValueAfter(passes[1], "-b:v"));
    }

    [Theory]
    [InlineData(ExportPresetKind.Mail)]
    [InlineData(ExportPresetKind.Standard)]
    [InlineData(ExportPresetKind.HighQuality)]
    public void OutputPass_AlwaysH264Yuv420pFaststartMp4(ExportPresetKind kind)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);
        var output = Build(Plan(preset, true))[^1];

        Assert.Equal("libx264", ValueAfter(output, "-c:v"));
        Assert.Equal("yuv420p", ValueAfter(output, "-pix_fmt"));
        Assert.Equal("+faststart", ValueAfter(output, "-movflags"));
        Assert.Equal("mp4", ValueAfter(output, "-f"));
        Assert.Equal("aac", ValueAfter(output, "-c:a"));
        Assert.Equal("96000", ValueAfter(output, "-b:a"));
    }

    [Fact]
    public void Trim_UsesInputSeekAndDuration()
    {
        var args = Build(Plan(ExportPreset.HighQuality, false))[0].ToList();

        Assert.True(args.IndexOf("-ss") < args.IndexOf("-i"));
        Assert.Equal("1.500", ValueAfter(args, "-ss"));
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
        var passes = Build(Plan(ExportPreset.Mail, true));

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
        var output = FfmpegArguments.Build("in.mp4", ["mic.wav", "system.wav"], "out.mp4", Trim, plan, "log", "NUL", "cur.txt")[^1];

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
            FfmpegArguments.Build("in.mp4", [], "out.mp4", Trim, Plan(ExportPreset.Mail, true), "log", "NUL"));
    }

    [Fact]
    public void HighQuality_IsSinglePassCrf20()
    {
        var passes = Build(Plan(ExportPreset.HighQuality, true));

        Assert.Single(passes);
        Assert.Equal("20", ValueAfter(passes[0], "-crf"));
        Assert.DoesNotContain("-pass", passes[0]);
    }

    [Theory]
    [InlineData(ExportPresetKind.Mail)]
    [InlineData(ExportPresetKind.HighQuality)]
    public void WithCursor_OverlaysSpriteFromStdin_InEveryPass(ExportPresetKind kind)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);
        var passes = Build(Plan(preset, true), "cur.txt");

        foreach (var args in passes)
        {
            Assert.DoesNotContain("-nostdin", args);
            Assert.DoesNotContain("-vf", args);
            Assert.Equal("-i", args[args.ToList().IndexOf("pipe:0") - 1]);
            Assert.Equal("256x256", ValueAfter(args, "-video_size"));
            Assert.Equal("[v]", ValueAfter(args, "-map"));
            var graph = ValueAfter(args, "-filter_complex");
            Assert.Contains("sendcmd=f=cur.txt", graph);
            Assert.Contains("overlay@cursor=x=0:y=0:eval=frame", graph);
            Assert.EndsWith($"fps={Plan(preset, true).Fps}[v]", graph);
            // トリムの入力シークは録画ファイル側だけに掛かる。
            Assert.True(args.ToList().IndexOf("-ss") < args.ToList().IndexOf("-i"));
        }
        Assert.Equal("aac", ValueAfter(passes[^1], "-c:a"));
    }

    [Fact]
    public void WithoutCursor_KeepsStdinDisabled()
    {
        var args = Build(Plan(ExportPreset.HighQuality, false))[0];
        Assert.Contains("-nostdin", args);
        Assert.DoesNotContain("pipe:0", args);
    }

    [Fact]
    public void FpsFallback_IsAppliedAsFilter()
    {
        var plan = new BitrateCalculator().Calculate(ExportPreset.Mail, TimeSpan.FromSeconds(200), true, new PixelSize(1920, 1080)).Plan!;
        var output = Build(plan)[^1];

        Assert.Equal("fps=15", ValueAfter(output, "-vf"));
        Assert.DoesNotContain(output, a => a.Contains("scale"));
    }
}
