using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Tests.Cursor;

public class CursorOverlayRendererTests
{
    private const int W = 200, H = 120, Stride = W * 4;

    /// <summary>不透明な灰色のフレーム。</summary>
    private static byte[] Gray()
    {
        var px = new byte[Stride * H];
        for (int i = 0; i < px.Length; i += 4) { px[i] = px[i + 1] = px[i + 2] = 128; px[i + 3] = 255; }
        return px;
    }

    private static Span<byte> Pixel(byte[] px, int x, int y) => px.AsSpan(y * Stride + x * 4, 4);

    /// <summary>ホットスポット (0,0) の 4×4 の不透明な黒い四角。</summary>
    internal static CursorShape BlackSquare()
    {
        var bgra = new byte[4 * 4 * 4];
        for (int i = 3; i < bgra.Length; i += 4) bgra[i] = 255;
        return new CursorShape(1, 4, 4, new PixelPoint(0, 0), bgra);
    }

    [Fact]
    public void Halo_TintsAroundCursor_AndLeavesFarPixelsUntouched()
    {
        var px = Gray();
        var origin = new PixelPoint(1000, 500);
        var state = new CursorSnapshot(new PixelPoint(1100, 560), true, [], TimeSpan.Zero);

        new CursorOverlayRenderer().Render(px, W, H, Stride, origin, state);

        Assert.NotEqual(128, Pixel(px, 100, 60)[1]); // 中心（フレーム座標）
        Assert.Equal(128, Pixel(px, 5, 5)[1]);
        Assert.Equal(255, Pixel(px, 100, 60)[3]);    // 不透明なフレームは不透明のまま
    }

    [Fact]
    public void Shape_IsDrawnAtHotspot_OnTopOfHalo()
    {
        var px = Gray();
        var state = new CursorSnapshot(new PixelPoint(50, 40), true, [], TimeSpan.Zero, BlackSquare());

        new CursorOverlayRenderer().Render(px, W, H, Stride, default, state);

        Assert.Equal(0, Pixel(px, 51, 41)[0]);        // カーソル本体（黒）
        Assert.NotEqual(0, Pixel(px, 45, 40)[1]);     // 本体の外は円の色
    }

    [Fact]
    public void TransparentLayer_GainsAlphaOnlyWhereDrawn()
    {
        var layer = new byte[Stride * H];
        var state = new CursorSnapshot(new PixelPoint(50, 40), true, [], TimeSpan.Zero, BlackSquare());

        new CursorOverlayRenderer().Render(layer, W, H, Stride, default, state);

        Assert.Equal(255, Pixel(layer, 51, 41)[3]);                          // 本体は不透明
        Assert.InRange(Pixel(layer, 45, 40)[3], 40, 110);                    // 円は半透明（0.28）
        Assert.True(Pixel(layer, 45, 40)[1] > 150, "円の色がそのまま残る");   // 透明な下地で色が薄まらない
        Assert.Equal(0, Pixel(layer, 150, 100)[3]);
    }

    [Fact]
    public void Ripple_IsDrawnDuringAnimationAndGoneAfter()
    {
        var click = new ClickEvent(new PixelPoint(100, 60), TimeSpan.FromSeconds(1));
        var renderer = new CursorOverlayRenderer();

        var during = Gray();
        renderer.Render(during, W, H, Stride, default, new CursorSnapshot(default, false, [click], TimeSpan.FromSeconds(1.1)));
        Assert.False(during.AsSpan().SequenceEqual(Gray()));

        var after = Gray();
        renderer.Render(after, W, H, Stride, default, new CursorSnapshot(default, false, [click], TimeSpan.FromSeconds(2)));
        Assert.True(after.AsSpan().SequenceEqual(Gray()));
    }

    [Fact]
    public void CursorOutsideFrame_DoesNotThrow()
    {
        var px = Gray();
        new CursorOverlayRenderer().Render(px, W, H, Stride, default, new CursorSnapshot(new PixelPoint(-500, 9000), true, [], TimeSpan.Zero, BlackSquare()));
        Assert.True(px.AsSpan().SequenceEqual(Gray()));
    }
}
