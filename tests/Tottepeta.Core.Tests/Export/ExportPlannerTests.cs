using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class ExportPlannerTests
{
    private static readonly PixelSize FullHd = new(1920, 1080);
    private readonly ExportPlanner _planner = new();

    private static long Budget(long targetBytes, double seconds, long audioBps) =>
        (long)Math.Floor((targetBytes * 8 * 0.95 - audioBps * seconds) / seconds);

    [Theory]
    [InlineData(ExportPresetKind.Mail, 26)]
    [InlineData(ExportPresetKind.Standard, 23)]
    [InlineData(ExportPresetKind.HighQuality, 20)]
    public void SmallEstimate_UsesQualityMode_AndShowsEstimateInsteadOfLimit(ExportPresetKind kind, int crf)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);
        // 静止の多い 60 秒の画面：画質基準なら 1MB 程度で済む。
        var plan = _planner.Plan(preset, TimeSpan.FromSeconds(60), 2, FullHd, estimatedVideoBytes: 1_000_000).Plan!;

        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.Equal(crf, plan.Crf);
        Assert.Equal(24, plan.Fps);
        // 上限いっぱい（旧仕様の「最大 9.6MB」）ではなく、見積もりどおりの大きさを出す。
        Assert.InRange(plan.EstimatedBytes!.Value, 1_000_000, 2_500_000);
    }

    [Fact]
    public void QualityMode_WithLimit_CarriesTwoPassFallback()
    {
        var plan = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(60), 2, FullHd, 1_000_000).Plan!;

        var fallback = Assert.IsType<ExportPlan>(plan.Fallback);
        Assert.Equal(ExportEncodeMode.TwoPassVbr, fallback.Mode);
        Assert.Equal(Budget(10_000_000, 60, 96_000), fallback.VideoBitrateBps);
        Assert.Null(fallback.Fallback);
    }

    [Fact]
    public void HighQuality_HasNoLimitAndNoFallback()
    {
        var plan = _planner.Plan(ExportPreset.HighQuality, TimeSpan.FromMinutes(30), 2, FullHd, 900_000_000).Plan!;

        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.Null(plan.Fallback);
        Assert.Null(plan.MaxBytes);
    }

    [Fact]
    public void EstimateOverLimit_UsesTwoPassAtReverseCalculatedBitrate()
    {
        // 5 分・動きの多い録画：画質基準だと 15MB を超える見込み。
        var seconds = 300;
        var result = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(seconds), 2, FullHd, 15_000_000);

        var plan = result.Plan!;
        Assert.Equal(ExportEncodeMode.TwoPassVbr, plan.Mode);
        Assert.Equal(Budget(10_000_000, seconds, 96_000), plan.VideoBitrateBps);
        Assert.InRange(plan.EstimatedBytes!.Value, 1, 10_000_000);
    }

    [Fact]
    public void EstimateNearLimit_GoesStraightToTwoPass_ToAvoidEncodingTwice()
    {
        // 見積もりのぶれ（×1.2）を見込むと上限を超えうる。
        long budgetBytes = Budget(10_000_000, 60, 96_000) * 60 / 8;
        var plan = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(60), 2, FullHd, (long)(budgetBytes * 0.9)).Plan!;

        Assert.Equal(ExportEncodeMode.TwoPassVbr, plan.Mode);
    }

    [Fact]
    public void TightTwoPassBudget_DropsTo15Fps_KeepingResolution()
    {
        // 1080p で 1 画素あたり 0.005 bit/frame（24fps で約 250kbps）を下回る。
        var plan = _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(300), 2, FullHd, 20_000_000).Plan!;

        Assert.Equal(ExportEncodeMode.TwoPassVbr, plan.Mode);
        Assert.Equal(15, plan.Fps);
        Assert.Equal(FullHd, plan.OutputSize);
    }

    [Fact]
    public void LongButStaticRecording_StillFits_WhenQualityModeIsSmall()
    {
        // 旧仕様では 1 時間はメール用に収まらず弾いていたが、ほぼ静止したスライドなら画質基準で収まる。
        var plan = _planner.Plan(ExportPreset.Mail, TimeSpan.FromHours(1), 0, FullHd, 4_000_000).Plan!;

        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.Null(plan.Fallback);   // 2パスに落とせるほどのビットレートは無い
    }

    [Fact]
    public void TooMuchForEvenTwoPassAt15Fps_ReportsTooLong()
    {
        var result = _planner.Plan(ExportPreset.Mail, TimeSpan.FromHours(1), 2, FullHd, 200_000_000);

        Assert.False(result.Fits);
        Assert.Equal("録画が長すぎます。トリムするか高画質で保存してください", result.ErrorMessage);
    }

    [Fact]
    public void UnknownEstimate_StartsInQualityModeWithFallback()
    {
        var plan = _planner.Plan(ExportPreset.Standard, TimeSpan.FromSeconds(120), 1, FullHd, null).Plan!;

        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.Null(plan.EstimatedBytes);
        Assert.NotNull(plan.Fallback);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 64_000, 96_000)]
    [InlineData(2, 96_000, 128_000)]
    public void AudioBitrate_DependsOnChannelsAndPreset(int channels, long mail, long standard)
    {
        Assert.Equal(mail, _planner.Plan(ExportPreset.Mail, TimeSpan.FromSeconds(10), channels, FullHd, 1).Plan!.AudioBitrateBps);
        Assert.Equal(standard, _planner.Plan(ExportPreset.Standard, TimeSpan.FromSeconds(10), channels, FullHd, 1).Plan!.AudioBitrateBps);
    }

    [Fact]
    public void ZeroDuration_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _planner.Plan(ExportPreset.Mail, TimeSpan.Zero, 2, FullHd, null));
    }
}

public class ExportGeometryTests
{
    private static readonly PixelSize Uhd = new(3840, 2160);

    [Fact]
    public void HiDpi_IsShrunkToLogicalSize_ExceptHighQuality()
    {
        Assert.Equal(new PixelSize(1920, 1080), ExportGeometry.OutputSize(Uhd, null, 2.0, ExportPreset.Mail));
        Assert.Equal(new PixelSize(1920, 1080), ExportGeometry.OutputSize(Uhd, null, 2.0, ExportPreset.Standard));
        Assert.Equal(Uhd, ExportGeometry.OutputSize(Uhd, null, 2.0, ExportPreset.HighQuality));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.1)]   // 小さな拡大率は縮めても容量がほぼ変わらず、文字が滲むだけ
    public void NormalDpi_IsNeverShrunk(double scale)
    {
        Assert.Equal(new PixelSize(3440, 1440), ExportGeometry.OutputSize(new PixelSize(3440, 1440), null, scale, ExportPreset.Mail));
    }

    [Fact]
    public void Crop_IsAppliedBeforeShrinking_AndSizesStayEven()
    {
        var crop = new PixelRect(100, 100, 1002, 602);
        var size = ExportGeometry.OutputSize(Uhd, crop, 1.5, ExportPreset.Mail);
        Assert.Equal(new PixelSize(668, 400), size);
        Assert.Equal(0, size.Width % 2);
        Assert.Equal(0, size.Height % 2);
    }
}

public class ComplexityProfileTests
{
    private static readonly PixelSize FullHd = new(1920, 1080);

    // 0〜10 秒は静止（1フレーム 100 バイト）、10〜20 秒は動き（1フレーム 10,000 バイト）。
    private static ComplexityProfile Profile() => new(
        Enumerable.Range(0, 480).Select(i => (i / 24.0, i < 240 ? 100L : 10_000L)).ToList(), FullHd);

    [Fact]
    public void TrimRange_SumsOnlyThatSection()
    {
        var p = Profile();
        long still = p.EstimateVideoBytes(new TrimRange(TimeSpan.Zero, TimeSpan.FromSeconds(10)), ComplexityProfile.ReferenceCrf, FullHd);
        long moving = p.EstimateVideoBytes(new TrimRange(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)), ComplexityProfile.ReferenceCrf, FullHd);

        Assert.Equal(240 * 100, still);
        Assert.Equal(240 * 10_000, moving);
    }

    [Fact]
    public void LowerCrfAndLargerOutput_IncreaseEstimate()
    {
        var p = Profile();
        var all = new TrimRange(TimeSpan.Zero, TimeSpan.FromSeconds(20));
        long reference = p.EstimateVideoBytes(all, 23, FullHd);

        Assert.True(p.EstimateVideoBytes(all, 20, FullHd) > reference);
        Assert.True(p.EstimateVideoBytes(all, 26, FullHd) < reference);
        // 画素数 4 倍 → 約 2.2 倍（実測に合わせた 0.57 乗）
        Assert.InRange(p.EstimateVideoBytes(all, 23, new PixelSize(3840, 2160)) / (double)reference, 2.1, 2.3);
    }

    [Fact]
    public void Parse_ReadsFfmpegStatsLines()
    {
        var p = ComplexityProfile.Parse(["0.000000 1200", "0.041667 300", "garbage", "0.083333 300"], FullHd);
        Assert.Equal(1800, p.EstimateVideoBytes(new TrimRange(TimeSpan.Zero, TimeSpan.FromSeconds(1)), 23, FullHd));
    }
}
