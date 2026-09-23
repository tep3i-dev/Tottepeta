using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Tests.Cursor;

public class CursorOverlayRendererTests
{
    private const int W = 200, H = 120, Stride = W * 4;

    private static byte[] Gray() { var px = new byte[Stride * H]; Array.Fill(px, (byte)128); return px; }

    private static Span<byte> Pixel(byte[] px, int x, int y) => px.AsSpan(y * Stride + x * 4, 4);

    [Fact]
    public void Halo_TintsAroundCursor_AndLeavesFarPixelsUntouched()
    {
        var px = Gray();
        var origin = new PixelPoint(1000, 500);
        var state = new CursorSnapshot(new PixelPoint(1100, 560), true, [], TimeSpan.Zero);

        new CursorOverlayRenderer().Render(px, W, H, Stride, origin, state);

        Assert.NotEqual(128, Pixel(px, 100, 60)[1]); // 中心（フレーム座標）
        Assert.Equal(128, Pixel(px, 5, 5)[1]);
        Assert.Equal(128, Pixel(px, 100, 60)[3]);    // アルファは触らない
    }

    [Fact]
    public void Ripple_IsDrawnDuringAnimationAndGoneAfter()
    {
        var click = new ClickEvent(new PixelPoint(100, 60), TimeSpan.FromSeconds(1));
        var renderer = new CursorOverlayRenderer();

        var during = Gray();
        renderer.Render(during, W, H, Stride, default, new CursorSnapshot(default, false, [click], TimeSpan.FromSeconds(1.1)));
        Assert.Contains(during, b => b != 128);

        var after = Gray();
        renderer.Render(after, W, H, Stride, default, new CursorSnapshot(default, false, [click], TimeSpan.FromSeconds(2)));
        Assert.All(after, b => Assert.Equal(128, b));
    }

    [Fact]
    public void CursorOutsideFrame_DoesNotThrow()
    {
        var px = Gray();
        new CursorOverlayRenderer().Render(px, W, H, Stride, default, new CursorSnapshot(new PixelPoint(-500, 9000), true, [], TimeSpan.Zero));
        Assert.All(px, b => Assert.Equal(128, b));
    }
}
