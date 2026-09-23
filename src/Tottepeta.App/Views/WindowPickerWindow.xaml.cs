using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Tottepeta.App.Services;
using Tottepeta.Core.Capture;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

/// <summary>キャプチャ可能なウィンドウをライブサムネイルの一覧で示す（仕様§5.1）。</summary>
public partial class WindowPickerWindow : Window
{
    /// <summary>サムネイルが小さくなりすぎないよう、表示は Z オーダー上位のものに絞る。</summary>
    private const int MaxWindows = 20;

    private readonly List<(Border Host, DwmThumbnail Thumb)> _thumbs = [];
    private readonly IReadOnlyList<CaptureTarget.Window> _windows;

    public WindowPickerWindow(UserSettings settings)
    {
        InitializeComponent();
        CursorToggleHost.Content = OverlayHelpers.CreateCursorToggle(settings, onDark: false);
        _windows = CaptureTargetEnumerator.Windows().Take(MaxWindows).ToList();

        int columns = _windows.Count switch { <= 4 => 2, <= 9 => 3, <= 16 => 4, _ => 5 };
        Tiles.Columns = columns;
        Tiles.Rows = Math.Max(1, (int)Math.Ceiling(_windows.Count / (double)columns));
        EmptyText.Visibility = _windows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var w in _windows)
        {
            var host = new Border { Background = (Brush)FindResource("Surface"), CornerRadius = new CornerRadius(6) };
            var title = new TextBlock
            {
                Text = w.Title,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 8, 2, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var content = new Grid();
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.Children.Add(host);
            Grid.SetRow(title, 1);
            content.Children.Add(title);

            var button = new Button
            {
                Style = (Style)FindResource("BigChoice"),
                Margin = new Thickness(6),
                Content = content,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Tag = w,
                ToolTip = w.Title,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, w.Title);
            button.Click += (_, _) => Choose(w);
            Tiles.Children.Add(button);
            _thumbs.Add((host, null!));
        }

        SourceInitialized += (_, _) => RegisterThumbnails();
        LayoutUpdated += (_, _) => PlaceThumbnails();
        DpiChanged += (_, _) => PlaceThumbnails();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; } };
        Closed += (_, _) => { foreach (var t in _thumbs) t.Thumb?.Dispose(); };
    }

    public CaptureTarget.Window? Selected { get; private set; }

    private void Choose(CaptureTarget.Window window)
    {
        if (!CaptureTargetEnumerator.IsAlive(window.Handle))
        {
            AppController.ShowError("このウィンドウは閉じられました。");
            return;
        }
        Selected = window;
        DialogResult = true;
    }

    private void RegisterThumbnails()
    {
        nint self = new WindowInteropHelper(this).Handle;
        for (int i = 0; i < _thumbs.Count; i++)
            _thumbs[i] = (_thumbs[i].Host, DwmThumbnail.TryCreate(self, _windows[i].Handle)!);
    }

    private void PlaceThumbnails()
    {
        if (!IsLoaded) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        foreach (var (host, thumb) in _thumbs)
        {
            if (thumb is null || host.ActualWidth < 1 || !host.IsVisible) continue;
            var topLeft = host.TransformToAncestor(this).Transform(new Point(0, 0));
            const double inset = 4;
            thumb.Place(new PixelRect(
                (int)Math.Round((topLeft.X + inset) * dpi.DpiScaleX),
                (int)Math.Round((topLeft.Y + inset) * dpi.DpiScaleY),
                (int)Math.Round((host.ActualWidth - inset * 2) * dpi.DpiScaleX),
                (int)Math.Round((host.ActualHeight - inset * 2) * dpi.DpiScaleY)));
        }
    }
}
