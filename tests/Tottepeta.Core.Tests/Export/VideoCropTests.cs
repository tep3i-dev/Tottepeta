using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class VideoCropTests
{
    private static readonly PixelSize Video = new(1920, 1080);

    [Fact]
    public void FullFrame_IsNoCrop()
    {
        Assert.Null(VideoCrop.Normalize(new PixelRect(0, 0, 1920, 1080), Video));
        Assert.Null(VideoCrop.Normalize(new PixelRect(-10, -10, 5000, 5000), Video));
    }

    [Fact]
    public void OddValues_AreRoundedDownToEven()
    {
        Assert.Equal(new PixelRect(100, 50, 640, 360), VideoCrop.Normalize(new PixelRect(101, 51, 641, 361), Video));
    }

    [Fact]
    public void OutOfFrame_IsClampedInside()
    {
        var c = VideoCrop.Normalize(new PixelRect(1800, 1000, 400, 400), Video)!.Value;
        Assert.Equal(new PixelRect(1800, 1000, 120, 80), c);
        Assert.True(c.Right <= 1920 && c.Bottom <= 1080);
    }

    [Fact]
    public void TooSmall_IsEnlargedToMinimum()
    {
        var c = VideoCrop.Normalize(new PixelRect(1910, 1075, 2, 2), Video)!.Value;
        Assert.Equal(VideoCrop.MinSize, c.Width);
        Assert.Equal(VideoCrop.MinSize, c.Height);
        Assert.Equal(1920, c.Right);
        Assert.Equal(1080, c.Bottom);
    }
}
