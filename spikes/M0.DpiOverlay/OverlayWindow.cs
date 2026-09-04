using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace M0.DpiOverlay;

// モニタ1枚を覆う暗転オーバーレイ。
// 実装プラン §5-4 の決定に従い、
//   * 全モニタをまたぐ1枚の巨大ウィンドウは作らず、モニタごとに1枚生成する
//   * ウィンドウ配置は WPF の Left/Top(DIP) ではなく SetWindowPos(物理ピクセル) で行う
//   * ドラッグ座標は WPF のマウスイベントではなく GetCursorPos(物理ピクセル) を使う
//   * DIP への変換は「矩形の見た目を描く最終段」だけで行う
// を実装している。
internal sealed class OverlayWindow : Window
{
    private readonly MonitorDescription _monitor;
    private readonly Action<MonitorDescription, PixelRect> _onSelected;
    private readonly Action _onCancelled;

    private readonly Canvas _canvas = new();
    private readonly Rectangle _selectionVisual;
    private readonly TextBlock _sizeLabel;
    private readonly TextBlock _monitorLabel;

    private (int X, int Y)? _dragStart;

    public OverlayWindow(
        MonitorDescription monitor,
        Action<MonitorDescription, PixelRect> onSelected,
        Action onCancelled)
    {
        _monitor = monitor;
        _onSelected = onSelected;
        _onCancelled = onCancelled;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.Cross;

        _selectionVisual = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0x4F, 0x9C, 0xFF)),
            StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(0x30, 0x4F, 0x9C, 0xFF)),
            Visibility = Visibility.Collapsed,
        };

        // 原仕様書 §5.1「選択中はピクセルサイズを表示」。表示するのは常に物理ピクセル。
        _sizeLabel = new TextBlock
        {
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)),
            Padding = new Thickness(6, 3, 6, 3),
            FontSize = 14,
            Visibility = Visibility.Collapsed,
        };

        // 検証用の表示。本実装では出さない。
        _monitorLabel = new TextBlock
        {
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)),
            Padding = new Thickness(8, 4, 8, 4),
            FontSize = 13,
            Text = $"{monitor.DeviceName}  {monitor.Width}x{monitor.Height}px  dpi={monitor.Dpi} " +
                   $"({monitor.ScaleFactor * 100:0}%)   ドラッグで範囲選択 / Esc で中止",
        };

        _canvas.Children.Add(_selectionVisual);
        _canvas.Children.Add(_sizeLabel);
        _canvas.Children.Add(_monitorLabel);
        Canvas.SetLeft(_monitorLabel, 24);
        Canvas.SetTop(_monitorLabel, 24);
        Content = _canvas;

        SourceInitialized += OnSourceInitialized;
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        KeyDown += OnKeyDown;
    }

    // このウィンドウにおける「物理ピクセル / DIP」。PerMonitorV2 では
    // ウィンドウの載っているモニタのDPIに応じて WPF 側がこの値を変える。
    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // WPF の Left/Top/Width/Height は DIP であり、モニタ毎にDPIが違う環境では
        // 「どのDPIで解釈されるか」が直感に反する。物理ピクセルで確実に置くため
        // SetWindowPos を直接使う。
        var handle = new WindowInteropHelper(this).Handle;
        if (!SetWindowPos(
                handle,
                IntPtr.Zero,
                _monitor.Left,
                _monitor.Top,
                _monitor.Width,
                _monitor.Height,
                SWP_NOZORDER | SWP_NOACTIVATE))
        {
            throw new InvalidOperationException(
                $"SetWindowPos failed for {_monitor.DeviceName}. Win32Error={Marshal.GetLastWin32Error()}");
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = MonitorEnum.GetCursorPosition();
        _selectionVisual.Visibility = Visibility.Visible;
        _sizeLabel.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelectionVisual(_dragStart.Value);
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart == null)
        {
            return;
        }

        UpdateSelectionVisual(MonitorEnum.GetCursorPosition());
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStart == null)
        {
            return;
        }

        ReleaseMouseCapture();
        var start = _dragStart.Value;
        _dragStart = null;

        var current = MonitorEnum.GetCursorPosition();
        var selection = PixelRect
            .FromCorners(start.X, start.Y, current.X, current.Y)
            .ClampTo(_monitor);

        if (selection.Width < 8 || selection.Height < 8)
        {
            // 誤クリック相当。選択をやり直させる。
            _selectionVisual.Visibility = Visibility.Collapsed;
            _sizeLabel.Visibility = Visibility.Collapsed;
            return;
        }

        _onSelected(_monitor, selection);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _onCancelled();
        }
    }

    private void UpdateSelectionVisual((int X, int Y) current)
    {
        var start = _dragStart!.Value;
        var selection = PixelRect
            .FromCorners(start.X, start.Y, current.X, current.Y)
            .ClampTo(_monitor);

        // ここが唯一の 物理ピクセル -> DIP 変換地点。
        // ウィンドウのクライアント原点はモニタ左上(物理)に一致させてあるので、
        // モニタ相対の物理座標を PixelsPerDip で割るだけでよい。
        double scale = PixelsPerDip;
        double left = (selection.Left - _monitor.Left) / scale;
        double top = (selection.Top - _monitor.Top) / scale;

        Canvas.SetLeft(_selectionVisual, left);
        Canvas.SetTop(_selectionVisual, top);
        _selectionVisual.Width = selection.Width / scale;
        _selectionVisual.Height = selection.Height / scale;

        _sizeLabel.Text = $"{selection.Width} x {selection.Height} px";
        Canvas.SetLeft(_sizeLabel, left);
        Canvas.SetTop(_sizeLabel, Math.Max(0, top - 26));
    }

    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);
}
