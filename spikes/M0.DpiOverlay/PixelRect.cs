namespace M0.DpiOverlay;

// 仮想デスクトップ上の物理ピクセル座標で表した矩形。
// WGC に渡す座標も、範囲選択の確定値も、常にこの型で持ち回る
// (実装プラン §5-4「最終的にWGCへ渡す選択範囲は常に物理ピクセル座標で確定させる」)。
internal readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;

    public static PixelRect FromCorners(int x1, int y1, int x2, int y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    // 選択がモニタ境界をまたいだ場合の扱い。
    // MVP では「ドラッグを開始したモニタ」に収める方針で検証する
    // (複数モニタにまたがる1本の録画は WGC の CreateForMonitor では表現できないため)。
    public PixelRect ClampTo(MonitorDescription monitor)
    {
        int left = Math.Clamp(Left, monitor.Left, monitor.Right);
        int top = Math.Clamp(Top, monitor.Top, monitor.Bottom);
        int right = Math.Clamp(Right, monitor.Left, monitor.Right);
        int bottom = Math.Clamp(Bottom, monitor.Top, monitor.Bottom);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    public override string ToString() => $"({Left},{Top})-({Right},{Bottom}) {Width}x{Height}px";
}
