using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tottepeta.Core.Capture;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

/// <summary>複数モニタ時だけ出す全画面録画のモニタ選択。各モニタ上に「このディスプレイを録画」を重ねる。</summary>
public sealed class MonitorPickWindow : Window
{
    private readonly CaptureTarget.Monitor _monitor;

    private MonitorPickWindow(CaptureTarget.Monitor monitor, Action<CaptureTarget.Monitor?> complete)
    {
        _monitor = monitor;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Hand;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        OverlayHelpers.CoverMonitor(this, monitor.Bounds);

        var card = new Button
        {
            Style = (Style)Application.Current.FindResource("BigChoice"),
            Padding = new Thickness(40, 28, 40, 28),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Margin = new Thickness(28, 16, 28, 16),
                Children =
                {
                    new TextBlock { Text = "\uE7F4", FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 44, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = $"{monitor.Name} を録画", FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4), HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = $"{monitor.Bounds.Width} × {monitor.Bounds.Height}", FontSize = 14, Foreground = (Brush)Application.Current.FindResource("InkMuted"), HorizontalAlignment = HorizontalAlignment.Center },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(card, $"{monitor.Name} を録画");
        card.Click += (_, _) => complete(_monitor);
        Content = new Grid { Children = { card } };

        // カード以外の場所をクリックしても、そのモニタを選んだことにする。
        MouseLeftButtonUp += (_, _) => complete(_monitor);
        MouseRightButtonUp += (_, _) => complete(null);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) complete(null); };
    }

    public static Task<CaptureTarget?> SelectAsync(IReadOnlyList<CaptureTarget.Monitor> monitors)
    {
        var tcs = new TaskCompletionSource<CaptureTarget?>();
        var windows = new List<MonitorPickWindow>();
        void Complete(CaptureTarget.Monitor? m)
        {
            if (tcs.Task.IsCompleted) return;
            foreach (var w in windows) w.Close();
            tcs.SetResult(m);
        }

        foreach (var m in monitors) windows.Add(new MonitorPickWindow(m, Complete));
        foreach (var w in windows) w.Show();
        var cursor = WindowInterop.CursorPosition();
        (windows.FirstOrDefault(w => w._monitor.Bounds.Contains(cursor)) ?? windows[0]).Activate();
        return tcs.Task;
    }
}
