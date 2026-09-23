namespace Tottepeta.Core.Capture;

/// <summary>物理ピクセル単位の座標（仮想デスクトップ座標系）。</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>物理ピクセル単位のサイズ。</summary>
public readonly record struct PixelSize(int Width, int Height)
{
    /// <summary>H.264 は奇数サイズを扱えないため、偶数に切り下げる。</summary>
    public PixelSize ToEven() => new(Width & ~1, Height & ~1);

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public override string ToString() => $"{Width} × {Height}";
}

/// <summary>物理ピクセル単位の矩形（仮想デスクトップ座標系）。</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public PixelPoint Origin => new(X, Y);
    public PixelSize Size => new(Width, Height);
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public static PixelRect FromCorners(PixelPoint a, PixelPoint b)
    {
        int left = Math.Min(a.X, b.X), top = Math.Min(a.Y, b.Y);
        return new PixelRect(left, top, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    public PixelRect Intersect(PixelRect other)
    {
        int left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        int right = Math.Min(Right, other.Right), bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? default : new PixelRect(left, top, right - left, bottom - top);
    }

    public bool Contains(PixelPoint p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;
}
