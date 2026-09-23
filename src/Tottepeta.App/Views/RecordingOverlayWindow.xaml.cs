using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

public partial class RecordingOverlayWindow : Window
{
    private const int HotKeyStop = 1;
    private const int HotKeyPause = 2;

    private readonly RecordingPipeline _pipeline;
    private readonly CaptureTarget _target;
    private readonly DispatcherTimer _tick;
    private RecordingFrameWindow? _frame;
    private bool _stopping;

    public RecordingOverlayWindow(RecordingPipeline pipeline, CaptureTarget target)
    {
        _pipeline = pipeline;
        _target = target;
        InitializeComponent();

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) => Refresh(), Dispatcher);
        _pipeline.TargetLost += (_, _) => Dispatcher.BeginInvoke(Stop);

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            PlaceBar();
            _tick.Start();
            if (target is not CaptureTarget.Monitor)
            {
                _frame = new RecordingFrameWindow(FrameBounds);
                _frame.Show();
            }
        };
        Closed += (_, _) =>
        {
            _tick.Stop();
            _frame?.Close();
        };
    }

    /// <summary>録画が終わった。失敗時・中断時は null。</summary>
    public event EventHandler<RecordingResult?>? Finished;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        nint hwnd = this.Handle();
        // オーバーレイ自身は録画に映り込ませない（仕様§5.2）。
        WindowInterop.ExcludeFromCapture(hwnd);
        WindowInterop.RegisterCtrlShiftHotKey(hwnd, HotKeyStop, 'S');
        WindowInterop.RegisterCtrlShiftHotKey(hwnd, HotKeyPause, 'P');
        HwndSource.FromHwnd(hwnd).AddHook(WndProc);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WindowInterop.WM_HOTKEY) return 0;
        handled = true;
        switch ((int)wParam)
        {
            case HotKeyStop: Stop(); break;
            case HotKeyPause: TogglePause(); break;
        }
        return 0;
    }

    private PixelRect? FrameBounds() => _target switch
    {
        CaptureTarget.Region r => r.Bounds,
        CaptureTarget.Window w => CaptureTargetEnumerator.WindowBounds(w.Handle),
        _ => null,
    };

    /// <summary>録画範囲の上辺中央の少し上に置く。入らなければモニタ上端。</summary>
    private void PlaceBar()
    {
        var area = FrameBounds() ?? ((CaptureTarget.Monitor)_target).Bounds;
        var monitor = CaptureTargetEnumerator.MonitorAt(new PixelPoint(area.X + area.Width / 2, area.Y + Math.Max(0, area.Height / 2)));
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        int margin = (int)(12 * dpi.DpiScaleY);

        int x = Math.Clamp(area.X + (area.Width - w) / 2, monitor.Bounds.X, monitor.Bounds.Right - w);
        int y = area.Y - h - margin;
        if (y < monitor.Bounds.Y) y = monitor.Bounds.Y + margin;
        WindowInterop.MoveTo(this.Handle(), new PixelRect(x, y, w, h));
    }

    private void Refresh()
    {
        var t = _pipeline.Elapsed;
        ElapsedText.Text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        bool paused = _pipeline.State == RecordingState.Paused;
        PausedText.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        PauseButton.Content = paused ? "" : "";
        // 録画中は赤丸を点滅させず、一時停止中だけ薄くする。
        Dot.Opacity = paused ? 0.35 : 1;
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void OnPause(object sender, RoutedEventArgs e) => TogglePause();

    private void OnStop(object sender, RoutedEventArgs e) => Stop();

    private void TogglePause()
    {
        if (_stopping) return;
        _pipeline.TogglePause();
        Refresh();
    }

    private async void Stop()
    {
        if (_stopping) return;
        _stopping = true;
        _tick.Stop();
        ElapsedText.Text = "保存中…";
        PauseButton.IsEnabled = false;

        nint hwnd = this.Handle();
        WindowInterop.UnregisterHotKeyId(hwnd, HotKeyStop);
        WindowInterop.UnregisterHotKeyId(hwnd, HotKeyPause);

        RecordingResult? result = null;
        try
        {
            // エンコーダの確定処理は時間がかかることがあるため UI スレッドを塞がない。
            result = await Task.Run(_pipeline.Stop);
            if (result.Duration <= TimeSpan.Zero)
            {
                AppController.ShowError("録画できませんでした。画面の内容を取得できませんでした。");
                result = null;
            }
        }
        catch (Exception ex)
        {
            AppController.ShowError("録画の保存に失敗しました。", ex);
        }

        Close();
        Finished?.Invoke(this, result);
    }
}
