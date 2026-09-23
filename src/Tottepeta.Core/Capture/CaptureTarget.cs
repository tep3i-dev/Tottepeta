namespace Tottepeta.Core.Capture;

/// <summary>
/// 録画対象。ウィンドウ / 指定範囲 / モニタ全体のいずれか。
/// ハンドルはプラットフォーム側が解釈する不透明な識別子として扱う。
/// </summary>
public abstract record CaptureTarget
{
    private CaptureTarget() { }

    /// <summary>単一ウィンドウ。</summary>
    public sealed record Window(nint Handle, string Title) : CaptureTarget;

    /// <summary>モニタ内のドラッグ選択範囲。<paramref name="Bounds"/> は仮想デスクトップ座標。</summary>
    public sealed record Region(nint MonitorHandle, PixelRect MonitorBounds, PixelRect Bounds) : CaptureTarget;

    /// <summary>モニタ全体。</summary>
    public sealed record Monitor(nint Handle, PixelRect Bounds, string Name) : CaptureTarget;
}
