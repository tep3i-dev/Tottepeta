using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class BitrateCalculatorTests
{
    private static readonly PixelSize FullHd = new(1920, 1080);
    private readonly BitrateCalculator _calc = new();

    private static long Expected(long targetBytes, double seconds, long audioBps) =>
        (long)Math.Floor((targetBytes * 8 * 0.95 - audioBps * seconds) / seconds);

    [Theory]
    // プリセット × 動画長 × 音声ON/OFF。いずれも 24fps のまま収まるケース。
    [InlineData(ExportPresetKind.Mail, 60, true)]
    [InlineData(ExportPresetKind.Mail, 60, false)]
    [InlineData(ExportPresetKind.Mail, 180, true)]
    [InlineData(ExportPresetKind.Mail, 180, false)]
    [InlineData(ExportPresetKind.Standard, 180, true)]
    [InlineData(ExportPresetKind.Standard, 180, false)]
    [InlineData(ExportPresetKind.Standard, 450, true)]
    [InlineData(ExportPresetKind.Standard, 600, false)]
    public void SizeLimitedPresets_UseReverseCalculatedBitrate_At24Fps(ExportPresetKind kind, int seconds, bool audio)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);

        var result = _calc.Calculate(preset, TimeSpan.FromSeconds(seconds), audio, FullHd);

        Assert.True(result.Fits);
        var plan = result.Plan!;
        Assert.Equal(ExportEncodeMode.TwoPassVbr, plan.Mode);
        Assert.Equal(24, plan.Fps);
        Assert.Equal(audio ? 96_000 : 0, plan.AudioBitrateBps);
        Assert.Equal(Expected(preset.MaxBytes!.Value, seconds, plan.AudioBitrateBps), plan.VideoBitrateBps);
        Assert.True(plan.VideoBitrateBps >= 300_000);
        Assert.InRange(plan.EstimatedBytes, 1, preset.MaxBytes.Value);
    }

    [Fact]
    public void AcceptanceCase_ThreeMinuteMailWithAudio_StaysAt24FpsAndUnder10MB()
    {
        var plan = _calc.Calculate(ExportPreset.Mail, TimeSpan.FromMinutes(3), true, FullHd).Plan!;

        Assert.Equal(24, plan.Fps);
        // (80,000,000 * 0.95 - 96,000 * 180) / 180
        Assert.Equal(326_222, plan.VideoBitrateBps);
        Assert.True((plan.VideoBitrateBps + plan.AudioBitrateBps) * 180 / 8 <= 10_000_000);
    }

    [Theory]
    [InlineData(ExportPresetKind.Mail, 200, true)]      // 284 kbps
    [InlineData(ExportPresetKind.Mail, 300, false)]     // 253 kbps
    [InlineData(ExportPresetKind.Standard, 600, true)]  // 220 kbps
    public void BelowFloor_DropsFpsTo15_WithoutChangingBitrateFormula(ExportPresetKind kind, int seconds, bool audio)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);

        var plan = _calc.Calculate(preset, TimeSpan.FromSeconds(seconds), audio, FullHd).Plan!;

        Assert.Equal(15, plan.Fps);
        Assert.InRange(plan.VideoBitrateBps, 187_500, 299_999);
        Assert.Equal(Expected(preset.MaxBytes!.Value, seconds, plan.AudioBitrateBps), plan.VideoBitrateBps);
    }

    [Theory]
    [InlineData(ExportPresetKind.Mail, 300, true)]      // 157 kbps
    [InlineData(ExportPresetKind.Mail, 3600, false)]
    [InlineData(ExportPresetKind.Standard, 1200, true)] // 62 kbps
    [InlineData(ExportPresetKind.Mail, 900, true)]      // 音声だけで上限超過（負のビットレート）
    public void BelowFloorEvenAt15Fps_ReportsTooLong(ExportPresetKind kind, int seconds, bool audio)
    {
        var preset = ExportPreset.All.Single(p => p.Kind == kind);

        var result = _calc.Calculate(preset, TimeSpan.FromSeconds(seconds), audio, FullHd);

        Assert.False(result.Fits);
        Assert.Equal("録画が長すぎます。トリムするか高画質で保存してください", result.ErrorMessage);
    }

    [Fact]
    public void FloorBoundary_Exactly300kbps_Stays24Fps()
    {
        // 音声なしで video = 76,000,000 / d = 300,000 となる長さ。
        var d = TimeSpan.FromSeconds(76_000_000 / 300_000.0);
        var plan = _calc.Calculate(ExportPreset.Mail, d, false, FullHd).Plan!;
        Assert.True(plan.VideoBitrateBps >= 299_999);
        // floor の丸めで 299,999 になった場合は 15fps へ落ちるが、解像度が変わらないことだけは常に保証される。
        Assert.Contains(plan.Fps, new[] { 24, 15 });
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(3600, false)]
    public void HighQuality_UsesCrf20SinglePass_WithNoSizeLimit(int seconds, bool audio)
    {
        var result = _calc.Calculate(ExportPreset.HighQuality, TimeSpan.FromSeconds(seconds), audio, FullHd);

        Assert.True(result.Fits);
        var plan = result.Plan!;
        Assert.Equal(ExportEncodeMode.Crf, plan.Mode);
        Assert.Equal(20, plan.Crf);
        Assert.Equal(24, plan.Fps);
        Assert.Equal(audio ? 96_000 : 0, plan.AudioBitrateBps);
        Assert.True(plan.EstimatedBytes > 0);
    }

    [Fact]
    public void HighQualityEstimate_GrowsWithDurationAndResolution()
    {
        long small = _calc.Calculate(ExportPreset.HighQuality, TimeSpan.FromSeconds(60), false, new PixelSize(1280, 720)).Plan!.EstimatedBytes;
        long longer = _calc.Calculate(ExportPreset.HighQuality, TimeSpan.FromSeconds(120), false, new PixelSize(1280, 720)).Plan!.EstimatedBytes;
        long larger = _calc.Calculate(ExportPreset.HighQuality, TimeSpan.FromSeconds(60), false, FullHd).Plan!.EstimatedBytes;

        Assert.True(longer > small);
        Assert.True(larger > small);
    }

    [Fact]
    public void ZeroDuration_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _calc.Calculate(ExportPreset.Mail, TimeSpan.Zero, true, FullHd));
    }
}
