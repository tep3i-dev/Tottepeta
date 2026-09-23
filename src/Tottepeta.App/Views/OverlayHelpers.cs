using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Tottepeta.Core.Capture;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

/// <summary>モニタ全面を覆うオーバーレイ窓の共通処理。</summary>
internal static class OverlayHelpers
{
    /// <summary>ウィンドウを物理ピクセルでモニタ全面に合わせる。WPF の DIP 配置はモニタ間 DPI 差でずれるため使わない。</summary>
    public static void CoverMonitor(Window window, PixelRect bounds)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.SourceInitialized += (_, _) => WindowInterop.MoveTo(new WindowInteropHelper(window).Handle, bounds);
    }

    public static nint Handle(this Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>ウィンドウ内の DIP 座標を仮想デスクトップの物理ピクセルへ。</summary>
    public static PixelPoint ToPhysical(Window window, PixelRect monitorBounds, Point dip)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        int x = monitorBounds.X + (int)Math.Round(dip.X * dpi.DpiScaleX);
        int y = monitorBounds.Y + (int)Math.Round(dip.Y * dpi.DpiScaleY);
        return new PixelPoint(Math.Clamp(x, monitorBounds.X, monitorBounds.Right), Math.Clamp(y, monitorBounds.Y, monitorBounds.Bottom));
    }

    /// <summary>仮想デスクトップの物理ピクセル矩形を、そのウィンドウの DIP 座標へ。</summary>
    public static Rect ToDip(Window window, PixelRect monitorBounds, PixelRect physical)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        return new Rect(
            (physical.X - monitorBounds.X) / dpi.DpiScaleX,
            (physical.Y - monitorBounds.Y) / dpi.DpiScaleY,
            physical.Width / dpi.DpiScaleX,
            physical.Height / dpi.DpiScaleY);
    }
}
