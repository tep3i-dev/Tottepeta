using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Export;

/// <summary>書き出し時の矩形切り抜き。</summary>
public static class VideoCrop
{
    /// <summary>これより小さくは切り抜かない（映像の縦横それぞれ）。</summary>
    public const int MinSize = 32;

    /// <summary>
    /// 切り抜き範囲を映像の内側に収め、位置・大きさを偶数に揃える（yuv420p は色差が 2×2 単位のため）。
    /// 映像全体と同じになる場合は null（切り抜かない）。
    /// </summary>
    public static PixelRect? Normalize(PixelRect crop, PixelSize video)
    {
        var even = video.ToEven();
        int x = Math.Clamp(crop.X, 0, Math.Max(0, even.Width - MinSize)) & ~1;
        int y = Math.Clamp(crop.Y, 0, Math.Max(0, even.Height - MinSize)) & ~1;
        int w = Math.Clamp(crop.Width, Math.Min(MinSize, even.Width), even.Width - x) & ~1;
        int h = Math.Clamp(crop.Height, Math.Min(MinSize, even.Height), even.Height - y) & ~1;
        if (x == 0 && y == 0 && w == even.Width && h == even.Height) return null;
        return new PixelRect(x, y, w, h);
    }

    /// <summary>書き出し後の映像サイズ。</summary>
    public static PixelSize OutputSize(PixelRect? crop, PixelSize video) =>
        crop is { } c ? new PixelSize(c.Width, c.Height) : video;
}
