using Tottepeta.Core.Recording;

namespace Tottepeta.Core.Tests.Recording;

public class RecordingKeyframesTests
{
    [Theory]
    [InlineData(24, 48u)]
    [InlineData(30, 60u)]
    [InlineData(60, 120u)]
    [InlineData(1, 2u)]
    public void GopSize_IsTwoSecondsOfFrames(int fps, uint expected)
    {
        Assert.Equal(expected, RecordingKeyframes.GopSize(fps));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void GopSize_IsPositiveEvenForInvalidFps(int fps)
    {
        Assert.True(RecordingKeyframes.GopSize(fps) >= 1);
    }
}
