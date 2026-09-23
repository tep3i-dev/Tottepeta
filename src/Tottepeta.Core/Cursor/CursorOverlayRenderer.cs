using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Cursor;

/// <summary>
/// カーソル本体・周囲の半透明円・クリック時のリップル（広がって消える円）を BGRA（ストレートアルファ）に描き込む。
/// 不透明なフレームにも、透明なカーソル用レイヤーにも描ける（Porter-Duff の over で合成）。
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

        float cx = state.Position.X - frameOrigin.X, cy = state.Position.Y - frameOrigin.Y;
        if (state.Visible)
            DrawDisc(bgra, width, height, stride, cx, cy, HaloRadius, HaloColor, HaloAlpha);

        foreach (var click in state.RecentClicks)
        {
            double t = (state.Now - click.At) / RippleDuration;
            if (t < 0 || t >= 1) continue;

            // ease-out で広がり、線形にフェードアウト。
            float eased = (float)(1 - Math.Pow(1 - t, 3));
            float radius = RippleStartRadius + (RippleEndRadius - RippleStartRadius) * eased;
            float alpha = RippleStartAlpha * (float)(1 - t);
            DrawRing(bgra, width, height, stride, click.Position.X - frameOrigin.X, click.Position.Y - frameOrigin.Y,
                radius, RippleThickness, RippleColor, alpha);
        }

        // カーソル本体は最前面に描き、輪郭をくっきり保つ。
        if (state.Visible && state.Shape is { } shape)
            DrawShape(bgra, width, height, stride, (int)cx - shape.Hotspot.X, (int)cy - shape.Hotspot.Y, shape);
    }

    private static void DrawShape(Span<byte> px, int w, int h, int stride, int left, int top, CursorShape shape)
    {
        for (int sy = 0; sy < shape.Height; sy++)
        {
            int y = top + sy;
            if (y < 0 || y >= h) continue;
            var row = px.Slice(y * stride, w * 4);
            for (int sx = 0; sx < shape.Width; sx++)
            {
                int x = left + sx;
                if (x < 0 || x >= w) continue;
                int si = (sy * shape.Width + sx) * 4;
                byte a = shape.Bgra[si + 3];
                if (a == 0) continue;
                BlendOver(row, x * 4, (shape.Bgra[si], shape.Bgra[si + 1], shape.Bgra[si + 2]), a / 255f);
            }
        }
    }

    private static void DrawDisc(Span<byte> px, int w, int h, int stride, float cx, float cy, float r, (byte B, byte G, byte R) c, float alpha)
    {
        // 縁 1px をアンチエイリアス。
        ForEachPixel(w, h, cx, cy, r + 1, d => Math.Clamp(r - d + 0.5f, 0f, 1f) * alpha, px, stride, c);
    }

    private static void DrawRing(Span<byte> px, int w, int h, int stride, float cx, float cy, float r, float thickness, (byte B, byte G, byte R) c, float alpha)
    {
        float half = thickness / 2;
        ForEachPixel(w, h, cx, cy, r + half + 1, d => Math.Clamp(half - Math.Abs(d - r) + 0.5f, 0f, 1f) * alpha, px, stride, c);
    }

    private static void ForEachPixel(int w, int h, float cx, float cy, float extent, Func<float, float> alphaAt, Span<byte> px, int stride, (byte B, byte G, byte R) c)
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
                float a = alphaAt(MathF.Sqrt(dx * dx + dy * dy));
                if (a > 0) BlendOver(row, x * 4, c, a);
            }
        }
    }

    /// <summary>ストレートアルファ同士の over 合成。不透明な下地では通常のアルファブレンドと一致する。</summary>
    private static void BlendOver(Span<byte> row, int i, (byte B, byte G, byte R) c, float a)
    {
        float da = row[i + 3] / 255f;
        float oa = a + da * (1 - a);
        if (oa <= 0) return;
        float k = da * (1 - a);
        row[i + 0] = (byte)((c.B * a + row[i + 0] * k) / oa + 0.5f);
        row[i + 1] = (byte)((c.G * a + row[i + 1] * k) / oa + 0.5f);
        row[i + 2] = (byte)((c.R * a + row[i + 2] * k) / oa + 0.5f);
        row[i + 3] = (byte)(oa * 255 + 0.5f);
    }
}
