using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Cursor;

/// <summary>
/// カーソル周囲の半透明円と、クリック時のリップル（広がって消える円）を BGRA フレームに描き込む。
/// MVP では色・サイズの設定を持たない（仕様§6）。
/// </summary>
public sealed class CursorOverlayRenderer
{
    // 固定値。資料の文字を隠さないよう、塗りは薄く、リップルは輪郭のみ。
    public const float HaloRadius = 22f;
    public const float HaloAlpha = 0.28f;
    public const float RippleStartRadius = 14f;
    public const float RippleEndRadius = 44f;
    public const float RippleThickness = 3.5f;
    public const float RippleStartAlpha = 0.85f;
    public static readonly TimeSpan RippleDuration = TimeSpan.FromMilliseconds(450);

    private static readonly (byte B, byte G, byte R) HaloColor = (0x00, 0xD7, 0xFF);   // 黄
    private static readonly (byte B, byte G, byte R) RippleColor = (0x2B, 0x6B, 0xFF); // 橙

    public void Render(Span<byte> bgra, int width, int height, int stride, PixelPoint frameOrigin, CursorSnapshot state)
    {
        if (!state.Visible && state.RecentClicks.Count == 0) return;

        if (state.Visible)
        {
            float cx = state.Position.X - frameOrigin.X, cy = state.Position.Y - frameOrigin.Y;
            DrawDisc(bgra, width, height, stride, cx, cy, HaloRadius, HaloColor, HaloAlpha);
        }

        foreach (var click in state.RecentClicks)
        {
            double t = (state.Now - click.At) / RippleDuration;
            if (t < 0 || t >= 1) continue;

            // ease-out で広がり、線形にフェードアウト。
            float eased = (float)(1 - Math.Pow(1 - t, 3));
            float radius = RippleStartRadius + (RippleEndRadius - RippleStartRadius) * eased;
            float alpha = RippleStartAlpha * (float)(1 - t);
            float cx = click.Position.X - frameOrigin.X, cy = click.Position.Y - frameOrigin.Y;
            DrawRing(bgra, width, height, stride, cx, cy, radius, RippleThickness, RippleColor, alpha);
        }
    }

    private static void DrawDisc(Span<byte> px, int w, int h, int stride, float cx, float cy, float r, (byte B, byte G, byte R) c, float alpha)
    {
        ForEachPixel(w, h, cx, cy, r + 1, (x, y, d) =>
        {
            // 縁 1px をアンチエイリアス。
            float coverage = Math.Clamp(r - d + 0.5f, 0f, 1f);
            return coverage * alpha;
        }, px, stride, c);
    }

    private static void DrawRing(Span<byte> px, int w, int h, int stride, float cx, float cy, float r, float thickness, (byte B, byte G, byte R) c, float alpha)
    {
        float half = thickness / 2;
        ForEachPixel(w, h, cx, cy, r + half + 1, (x, y, d) =>
        {
            float coverage = Math.Clamp(half - Math.Abs(d - r) + 0.5f, 0f, 1f);
            return coverage * alpha;
        }, px, stride, c);
    }

    private delegate float AlphaAt(int x, int y, float distance);

    private static void ForEachPixel(int w, int h, float cx, float cy, float extent, AlphaAt alphaAt, Span<byte> px, int stride, (byte B, byte G, byte R) c)
    {
        int x0 = Math.Max(0, (int)MathF.Floor(cx - extent)), x1 = Math.Min(w - 1, (int)MathF.Ceiling(cx + extent));
        int y0 = Math.Max(0, (int)MathF.Floor(cy - extent)), y1 = Math.Min(h - 1, (int)MathF.Ceiling(cy + extent));
        if (x0 > x1 || y0 > y1) return;

        for (int y = y0; y <= y1; y++)
        {
            var row = px.Slice(y * stride, w * 4);
            float dy = y + 0.5f - cy;
            for (int x = x0; x <= x1; x++)
            {
                float dx = x + 0.5f - cx;
                float a = alphaAt(x, y, MathF.Sqrt(dx * dx + dy * dy));
                if (a <= 0) continue;

                int i = x * 4;
                row[i + 0] = Blend(row[i + 0], c.B, a);
                row[i + 1] = Blend(row[i + 1], c.G, a);
                row[i + 2] = Blend(row[i + 2], c.R, a);
            }
        }
    }

    private static byte Blend(byte dst, byte src, float a) => (byte)(dst + (src - dst) * a + 0.5f);
}
