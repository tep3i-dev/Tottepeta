using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class FfmpegArgumentsTests
{
    private static readonly TrimRange Trim = new(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(61.5));

    private static ExportPlan Plan(ExportPreset preset, bool audio) =>
        new BitrateCalculator().Calculate(preset, Trim.Duration, audio, new PixelSize(1920, 1080)).Plan!;

    private static string ValueAfter(IReadOnlyList<string> args, string flag) => args[args.ToList().IndexOf(flag) + 1];

    [Fact]
    public void Vbr_ProducesAnalysisPassThenOutputPass()
    {
        var passes = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(ExportPreset.Mail, true), "log", "NUL");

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
        var output = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(preset, true), "log", "NUL")[^1];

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
        var args = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(ExportPreset.HighQuality, false), "log", "NUL")[0].ToList();

        Assert.True(args.IndexOf("-ss") < args.IndexOf("-i"));
        Assert.Equal("1.500", ValueAfter(args, "-ss"));
        Assert.Equal("60.000", ValueAfter(args, "-t"));
    }

    [Fact]
    public void AudioOff_AddsAnAndNoAacOrAudioMap()
    {
        var output = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(ExportPreset.Standard, false), "log", "NUL")[^1];

        Assert.Contains("-an", output);
        Assert.DoesNotContain("aac", output);
        Assert.DoesNotContain("0:a:0?", output);
    }

    [Fact]
    public void HighQuality_IsSinglePassCrf20()
    {
        var passes = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(ExportPreset.HighQuality, true), "log", "NUL");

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
        var passes = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(preset, true), "log", "NUL", "cur.txt");

        foreach (var args in passes)
        {
            Assert.DoesNotContain("-nostdin", args);
            Assert.DoesNotContain("-vf", args);
            Assert.Equal("pipe:0", args[args.ToList().LastIndexOf("-i") + 1]);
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
        var args = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, Plan(ExportPreset.HighQuality, false), "log", "NUL")[0];
        Assert.Contains("-nostdin", args);
        Assert.DoesNotContain("pipe:0", args);
    }

    [Fact]
    public void FpsFallback_IsAppliedAsFilter()
    {
        var plan = new BitrateCalculator().Calculate(ExportPreset.Mail, TimeSpan.FromSeconds(200), true, new PixelSize(1920, 1080)).Plan!;
        var output = FfmpegArguments.Build("in.mp4", "out.mp4", Trim, plan, "log", "NUL")[^1];

        Assert.Equal("fps=15", ValueAfter(output, "-vf"));
        Assert.DoesNotContain(output, a => a.Contains("scale"));
    }
}
