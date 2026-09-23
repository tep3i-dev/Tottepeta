using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Tottepeta.Core.Capture;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

/// <summary>
/// 録画範囲を示す赤枠（範囲・ウィンドウ選択時）。枠は録画範囲の外側に描き、さらに録画対象からも除外する。
/// ウィンドウ録画ではウィンドウの移動・リサイズに追従する。
/// </summary>
public sealed class RecordingFrameWindow : Window
{
    private const int Thickness = 3;

    private readonly Func<PixelRect?> _bounds;
    private readonly DispatcherTimer _follow;
    private PixelRect? _last;

    public RecordingFrameWindow(Func<PixelRect?> bounds)
    {
        _bounds = bounds;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Content = new Rectangle { Stroke = (Brush)Application.Current.FindResource("Record"), StrokeThickness = Thickness };

        SourceInitialized += (_, _) =>
        {
            WindowInterop.MakeClickThrough(this.Handle());
            WindowInterop.ExcludeFromCapture(this.Handle());
            Follow(initializing: true);
        };

        _follow = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Follow(initializing: false), Dispatcher);
        Loaded += (_, _) => _follow.Start();
        Closed += (_, _) => _follow.Stop();
    }

    private void Follow(bool initializing)
    {
        var b = _bounds();
        if (b == _last) return;
        _last = b;
        if (b is not { } r)
        {
            // ウィンドウの最小化中などは枠を隠す。
            if (!initializing) Visibility = Visibility.Hidden;
            return;
        }
        // 枠の内側の辺が録画範囲の外周に接するよう、物理ピクセルで外側へ広げる。
        int t = (int)Math.Ceiling(Thickness * VisualTreeHelper.GetDpi(this).DpiScaleX);
        WindowInterop.MoveTo(this.Handle(), new PixelRect(r.X - t, r.Y - t, r.Width + t * 2, r.Height + t * 2));
        if (!initializing) Visibility = Visibility.Visible;
    }
}
