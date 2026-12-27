using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Tottepeta.App.Services;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Localization;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

/// <summary>
/// 範囲選択：全モニタを暗転させ、ドラッグで矩形を選ぶ。選択中は物理ピクセルのサイズを表示する（仕様§5.1）。
/// 範囲は1枚のモニタ内に限る（ドラッグを始めたモニタ）。
/// </summary>
public sealed class RegionSelectWindow : Window
{
    /// <summary>これより小さい選択はクリックの誤操作とみなす。</summary>
    private const int MinSize = 16;

    private static readonly Brush Dim = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0));

    private readonly CaptureTarget.Monitor _monitor;
    private readonly Action<CaptureTarget.Region?> _complete;
    private readonly Canvas _canvas = new();
    private readonly Path _shade = new() { Fill = Dim, IsHitTestVisible = false };
    private readonly Rectangle _outline = new() { Stroke = Brushes.White, StrokeThickness = 1.5, StrokeDashArray = [4, 3], IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Border _sizeLabel;
    private readonly Border _hint;
    private readonly TextBlock _sizeText = new() { Foreground = Brushes.White, FontSize = 13, FontFamily = new FontFamily("Consolas, Yu Gothic UI") };
    private Point? _anchorDip;
    private PixelPoint _anchor;

    private RegionSelectWindow(CaptureTarget.Monitor monitor, UserSettings settings, Action<CaptureTarget.Region?> complete)
    {
        _monitor = monitor;
        _complete = complete;

        Title = Strings.Picker_RegionTitle;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        // 完全透明だとクリックが下のウィンドウへ抜けるため、ほぼ透明の背景を敷く。
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Cross;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        OverlayHelpers.CoverMonitor(this, monitor.Bounds);

        _sizeLabel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x1D, 0x1D, 0x1F)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            Child = _sizeText,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        var toggle = OverlayHelpers.CreateCursorToggle(settings, onDark: true);
        toggle.Margin = new Thickness(24, 0, 0, 0);
        _hint = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x1D, 0x1D, 0x1F)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 8, 16, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 40, 0, 0),
            Cursor = Cursors.Arrow,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = Strings.Picker_RegionHint, Foreground = Brushes.White, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                    toggle,
                },
            },
        };

        _canvas.Children.Add(_shade);
        _canvas.Children.Add(_outline);
        _canvas.Children.Add(_sizeLabel);
        var root = new Grid();
        root.Children.Add(_canvas);
        root.Children.Add(_hint);
        Content = root;

        SizeChanged += (_, _) => UpdateShade(null);
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        MouseRightButtonUp += (_, _) => _complete(null);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) _complete(null); };
    }

    public static Task<CaptureTarget.Region?> SelectAsync(UserSettings settings)
    {
        var tcs = new TaskCompletionSource<CaptureTarget.Region?>();
        var windows = new List<RegionSelectWindow>();
        void Complete(CaptureTarget.Region? r)
        {
            if (tcs.Task.IsCompleted) return;
            foreach (var w in windows) w.Close();
            tcs.SetResult(r);
        }

        foreach (var m in CaptureTargetEnumerator.Monitors())
            windows.Add(new RegionSelectWindow(m, settings, Complete));
        foreach (var w in windows) w.Show();

        // カーソルのあるモニタにフォーカスを置き、Esc がすぐ効くようにする。
        var cursor = WindowInterop.CursorPosition();
        (windows.FirstOrDefault(w => w._monitor.Bounds.Contains(cursor)) ?? windows[0]).Activate();
        return tcs.Task;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        // 案内バー（カーソルのスイッチ）の上ではドラッグを始めない。
        if (_hint.IsMouseOver) return;
        _anchorDip = e.GetPosition(_canvas);
        _anchor = OverlayHelpers.ToPhysical(this, _monitor.Bounds, _anchorDip.Value);
        CaptureMouse();
        Activate();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_anchorDip is null) return;
        var rect = CurrentRect(e.GetPosition(_canvas));
        var dip = OverlayHelpers.ToDip(this, _monitor.Bounds, rect);
        UpdateShade(dip);

        _outline.Visibility = Visibility.Visible;
        Canvas.SetLeft(_outline, dip.X);
        Canvas.SetTop(_outline, dip.Y);
        _outline.Width = dip.Width;
        _outline.Height = dip.Height;

        // H.264 の都合で録画は偶数サイズになるため、表示も実際に録画されるサイズにする。
        _sizeText.Text = $"{rect.Width & ~1} × {rect.Height & ~1}";
        _sizeLabel.Visibility = Visibility.Visible;
        _sizeLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double labelTop = dip.Y - _sizeLabel.DesiredSize.Height - 6;
        Canvas.SetLeft(_sizeLabel, dip.X);
        Canvas.SetTop(_sizeLabel, labelTop >= 0 ? labelTop : dip.Y + 6);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_anchorDip is null) return;
        ReleaseMouseCapture();
        var rect = CurrentRect(e.GetPosition(_canvas));
        _anchorDip = null;

        if (rect.Width < MinSize || rect.Height < MinSize)
        {
            // 小さすぎる選択はやり直し。
            _outline.Visibility = Visibility.Collapsed;
            _sizeLabel.Visibility = Visibility.Collapsed;
            UpdateShade(null);
            return;
        }
        _complete(new CaptureTarget.Region(_monitor.Handle, _monitor.Bounds, rect));
    }

    private PixelRect CurrentRect(Point dip) =>
        PixelRect.FromCorners(_anchor, OverlayHelpers.ToPhysical(this, _monitor.Bounds, dip)).Intersect(_monitor.Bounds);

    private void UpdateShade(Rect? hole)
    {
        var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        _shade.Data = hole is { } h
            ? new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(h))
            : all;
    }
}
