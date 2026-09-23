using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class TrimRangeTests
{
    private static readonly TimeSpan Source = TimeSpan.FromSeconds(10);

    [Fact]
    public void Clamp_KeepsInsideSource()
    {
        var r = TrimRange.Clamp(TimeSpan.FromSeconds(-3), TimeSpan.FromSeconds(99), Source);
        Assert.Equal(TimeSpan.Zero, r.Start);
        Assert.Equal(Source, r.End);
    }

    [Fact]
    public void Clamp_EnforcesMinimumLength_WhenHandlesCross()
    {
        var r = TrimRange.Clamp(TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(3), Source);
        Assert.Equal(TimeSpan.FromSeconds(8), r.Start);
        Assert.Equal(TrimRange.MinimumLength, r.Duration);
    }

    [Fact]
    public void Clamp_StartAtEnd_IsPulledBack()
    {
        var r = TrimRange.Clamp(Source, Source, Source);
        Assert.Equal(Source, r.End);
        Assert.Equal(TrimRange.MinimumLength, r.Duration);
    }

    [Fact]
    public void Constructor_RejectsEmptyRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TrimRange(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)));
    }
}

public class FfmpegProgressParserTests
{
    [Theory]
    [InlineData("out_time_us=1500000", 1.5)]
    [InlineData("out_time_ms=2000000", 2.0)]
    public void ParsesMicroseconds(string line, double seconds)
    {
        Assert.True(FfmpegProgressParser.TryParseOutTime(line, out var t));
        Assert.Equal(TimeSpan.FromSeconds(seconds), t);
    }

    [Theory]
    [InlineData("out_time=00:00:01.500000")]
    [InlineData("out_time_us=N/A")]
    [InlineData("progress=continue")]
    public void IgnoresOtherLines(string line)
    {
        Assert.False(FfmpegProgressParser.TryParseOutTime(line, out _));
    }

    [Fact]
    public void OverallProgress_SplitsAcrossPasses()
    {
        var d = TimeSpan.FromSeconds(10);
        Assert.Equal(0.25, FfmpegProgressParser.OverallProgress(0, 2, TimeSpan.FromSeconds(5), d), 3);
        Assert.Equal(0.75, FfmpegProgressParser.OverallProgress(1, 2, TimeSpan.FromSeconds(5), d), 3);
        Assert.Equal(1.0, FfmpegProgressParser.OverallProgress(1, 2, TimeSpan.FromSeconds(99), d), 3);
    }
}

public class FileSizeTextTests
{
    [Theory]
    [InlineData(999, "999 B")]
    [InlineData(9_500_000, "9.5 MB")]
    [InlineData(25_000_000, "25.0 MB")]
    [InlineData(250_000_000, "250 MB")]
    [InlineData(1_200_000_000, "1.2 GB")]
    public void Formats(long bytes, string expected) => Assert.Equal(expected, FileSizeText.Format(bytes));
}
