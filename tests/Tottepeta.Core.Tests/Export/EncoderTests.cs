using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class FfmpegCapabilitiesTests
{
    private static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Export", "Samples", name));

    [Fact]
    public void ParseEncoders_FindsH264EncodersAndAac_ButNotLegendLines()
    {
        var encoders = FfmpegCapabilities.ParseEncoders(Sample("encoders.txt"));

        Assert.Contains("libx264", encoders);
        Assert.Contains("h264_amf", encoders);
        Assert.Contains("h264_mf", encoders);
        Assert.Contains("aac", encoders);
        Assert.DoesNotContain("=", encoders);
    }

    [Fact]
    public void ParseFilters_FindsEveryRequiredFilter()
    {
        var filters = FfmpegCapabilities.ParseFilters(Sample("filters.txt"));
        Assert.All(FfmpegCapabilities.RequiredFilters, f => Assert.Contains(f, filters));
    }

    [Theory]
    [InlineData("ffmpeg version 7.1-full_build-www.gyan.dev Copyright (c) 2000-2024", "7.1-full_build-www.gyan.dev")]
    [InlineData("ffmpeg version n7.1.1 Copyright", "n7.1.1")]
    [InlineData("garbage", "")]
    public void ParseVersion_TakesTheVersionToken(string line, string expected)
    {
        Assert.Equal(expected, FfmpegCapabilities.ParseVersion(line));
    }

    [Fact]
    public void ParseVersion_ReadsRealOutput()
    {
        Assert.NotEqual("", FfmpegCapabilities.ParseVersion(Sample("version.txt")));
    }

    private static FfmpegCapabilities Caps(IReadOnlyList<VideoEncoder> encoders, bool aac = true, bool stats = true, params string[] missing) =>
        new("ffmpeg.exe", false, "7.1", encoders, aac ? "aac_mf" : null, stats, missing);

    [Fact]
    public void CanExport_NeedsEncoderAacAndFilters()
    {
        Assert.True(Caps([VideoEncoder.X264]).CanExport);
        Assert.False(Caps([]).CanExport);
        Assert.False(Caps([VideoEncoder.X264], aac: false).CanExport);
        Assert.False(Caps([VideoEncoder.X264], missing: "sendcmd").CanExport);
    }

    [Fact]
    public void CanEstimate_NeedsEncodeStats_ButExportDoesNot()
    {
        var old = Caps([VideoEncoder.X264], stats: false);
        Assert.True(old.CanExport);
        Assert.False(old.CanEstimate);
    }

    [Fact]
    public void Encoder_IsTheBestUsableOne()
    {
        Assert.Equal(VideoEncoder.Amf, Caps([VideoEncoder.Amf, VideoEncoder.MediaFoundation]).Encoder);
        Assert.Null(Caps([]).Encoder);
    }
}

public class EncoderSettingsTests
{
    private static readonly PixelSize FullHd = new(1920, 1080);

    [Theory]
    [InlineData(VideoEncoder.X264, "libx264")]
    [InlineData(VideoEncoder.Nvenc, "h264_nvenc")]
    [InlineData(VideoEncoder.Qsv, "h264_qsv")]
    [InlineData(VideoEncoder.Amf, "h264_amf")]
    [InlineData(VideoEncoder.MediaFoundation, "h264_mf")]
    public void CodecArgs_SelectTheEncoder(VideoEncoder encoder, string name)
    {
        var args = EncoderSettings.CodecArgs(encoder, FullHd);
        Assert.Equal(name, args[args.ToList().IndexOf("-c:v") + 1]);
    }

    [Fact]
    public void QualityArgs_MapCrfLevelToEachEncodersScale()
    {
        Assert.Equal(["-crf", "23"], EncoderSettings.QualityArgs(VideoEncoder.X264, 23));
        Assert.Equal(["-rc", "cqp", "-qp_i", "19", "-qp_p", "21", "-qp_b", "23"], EncoderSettings.QualityArgs(VideoEncoder.Amf, 23));
        Assert.Equal(["-rc", "vbr", "-cq", "19", "-b:v", "0"], EncoderSettings.QualityArgs(VideoEncoder.Nvenc, 23));
        Assert.Equal(["-global_quality", "19"], EncoderSettings.QualityArgs(VideoEncoder.Qsv, 23));
        Assert.Equal(["-rate_control", "quality", "-quality", "92"], EncoderSettings.QualityArgs(VideoEncoder.MediaFoundation, 23));
    }

    [Theory]
    [InlineData(20, 100)]  // CRF 20 相当は MF の上限でも届かないので 100
    [InlineData(26, 76)]
    [InlineData(38, 12)]
    public void MediaFoundationQuality_FollowsCalibration(int level, int quality)
    {
        Assert.Equal(quality, EncoderSettings.MediaFoundationQuality(level));
    }

    [Fact]
    public void ColorTags_AreRewrittenForEncodersThatDoNotWriteThem()
    {
        Assert.Empty(EncoderSettings.ColorTagFilterArgs(VideoEncoder.X264));
        Assert.Contains("h264_metadata=matrix_coefficients=1:colour_primaries=1:transfer_characteristics=1:video_full_range_flag=0",
            EncoderSettings.ColorTagFilterArgs(VideoEncoder.MediaFoundation));
    }

    [Fact]
    public void OnlyX264_SupportsTwoPass()
    {
        Assert.True(EncoderSettings.SupportsTwoPass(VideoEncoder.X264));
        Assert.All([VideoEncoder.Nvenc, VideoEncoder.Qsv, VideoEncoder.Amf, VideoEncoder.MediaFoundation],
            e => Assert.False(EncoderSettings.SupportsTwoPass(e)));
    }
}

public class NonX264PlannerTests
{
    private static readonly PixelSize FullHd = new(1920, 1080);
    private readonly ExportPlanner _planner = new();

    [Fact]
    public void FitsAtPresetQuality_KeepsPresetLevel_AndHasNoTwoPassFallback()
    {
        var plan = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(60), 2, FullHd, 2_000_000, VideoEncoder.Amf).Plan!;

        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.Equal(VideoEncoder.Amf, plan.Encoder);
        Assert.Equal(26, plan.Crf);
        Assert.Null(plan.Fallback);
    }

    [Fact]
    public void OverLimit_LowersQualityByEstimatedSteps_InsteadOfTwoPass()
    {
        // 5分・画質基準で 12MB の見込み → 映像予算（約 5.9MB）に入るまで段階を下げる。
        var plan = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(300), 2, FullHd, 12_000_000, VideoEncoder.Amf).Plan!;

        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.True(plan.Crf > 26);
        // 1段で ×1/1.105。12MB ×1.2（余裕）→ 予算以下になる最小の段数。
        double budget = (10_000_000 * 8 * 0.95 - 96_000 * 300) / 300 * 300 / 8;
        int steps = plan.Crf - 26;
        Assert.True(12_000_000 * 1.2 / Math.Pow(1.105, steps) <= budget);
        Assert.True(12_000_000 * 1.2 / Math.Pow(1.105, steps - 1) > budget);
        Assert.InRange(plan.EstimatedBytes!.Value, 1, 10_000_000);
    }

    [Fact]
    public void FarOverLimit_ReportsTooLong()
    {
        var result = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(300), 2, FullHd, 5_000_000_000, VideoEncoder.MediaFoundation);
        Assert.False(result.Fits);
    }

    [Fact]
    public void UnknownEstimate_StartsAtPresetLevel()
    {
        var plan = _planner.Plan(ExportPreset.Standard, TimeSpan.FromSeconds(60), 0, FullHd, null, VideoEncoder.MediaFoundation).Plan!;
        Assert.Equal(23, plan.Crf);
        Assert.Null(plan.EstimatedBytes);
    }

    [Fact]
    public void FfmpegArgs_UseEncoderQualityAndColorTagFilter()
    {
        var plan = _planner.Plan(ExportPreset.Standard, TimeSpan.FromSeconds(60), 0, FullHd, 1_000_000, VideoEncoder.MediaFoundation).Plan!;
        var args = FfmpegArguments.Build("in.mp4", FullHd, [], "out.mp4", TrimRange.Full(TimeSpan.FromSeconds(60)), plan, "log", "NUL")
            .Single().ToList();

        Assert.Equal("h264_mf", args[args.IndexOf("-c:v") + 1]);
        Assert.Equal("92", args[args.IndexOf("-quality") + 1]);
        Assert.Contains("-bsf:v", args);
        Assert.DoesNotContain("-crf", args);
        Assert.DoesNotContain("-preset", args);
    }

    [Fact]
    public void Analysis_UsesTheSameEncoder()
    {
        var args = FfmpegArguments.BuildAnalysis("in.mp4", FullHd, null, FullHd, "s.txt", "NUL", VideoEncoder.Amf).ToList();
        Assert.Equal("h264_amf", args[args.IndexOf("-c:v") + 1]);
        Assert.Equal("19", args[args.IndexOf("-qp_i") + 1]);
    }
}
