using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Tottepeta.App.Services;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Localization;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Views;

public partial class RecordingOverlayWindow : Window
{
    private const int HotKeyStop = 1;
    private const int HotKeyPause = 2;

    private static readonly TimeSpan MeterInterval = TimeSpan.FromMilliseconds(33);

    private readonly RecordingPipeline _pipeline;
    private readonly RecordingSession _session;
    private readonly CaptureTarget _target;
    private readonly DispatcherTimer _tick;
    private readonly DispatcherTimer _meterTick;
    private RecordingFrameWindow? _frame;
    private bool _stopping;

    /// <summary>「録画開始」を待っている（パイプラインは一時停止の状態で開いてある）。</summary>
    private bool _waiting;

    /// <param name="waitForStart">すぐには録らず、「録画開始」ボタンかホットキーを待つ（パイプラインは一時停止で開始済みのこと）。</param>
    public RecordingOverlayWindow(RecordingSession session, CaptureTarget target, bool waitForStart = false)
    {
        _session = session;
        _pipeline = session.Pipeline;
        _target = target;
        _waiting = waitForStart;
        InitializeComponent();
        if (_waiting) ShowWaiting();

        MicRow.Visibility = session.Microphone is null ? Visibility.Collapsed : Visibility.Visible;
        SystemRow.Visibility = session.SystemAudio is null ? Visibility.Collapsed : Visibility.Visible;
        Meters.Visibility = session.Microphone is null && session.SystemAudio is null ? Visibility.Collapsed : Visibility.Visible;

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) => { if (!_waiting) Refresh(); }, Dispatcher);
        _meterTick = new DispatcherTimer(MeterInterval, DispatcherPriority.Render, (_, _) => RefreshMeters(), Dispatcher);
        _pipeline.TargetLost += (_, _) => Dispatcher.BeginInvoke(Stop);
        _pipeline.Faulted += (_, _) => Dispatcher.BeginInvoke(Stop);

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            PlaceBar();
            _tick.Start();
            if (Meters.Visibility == Visibility.Visible) _meterTick.Start();
            if (target is not CaptureTarget.Monitor)
            {
                _frame = new RecordingFrameWindow(FrameBounds);
                _frame.Show();
            }
        };
        Closed += (_, _) =>
        {
            _tick.Stop();
            _meterTick.Stop();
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
        RegisterHotKey(hwnd, HotKeyStop, 'S', StopButton, Strings.Recording_Stop);
        RegisterHotKey(hwnd, HotKeyPause, 'P', PauseButton, Strings.Recording_PauseResume);
        HwndSource.FromHwnd(hwnd).AddHook(WndProc);
    }

    /// <summary>
    /// 他のアプリが同じキーを使っていると登録できない。ダイアログは録画に映り込むので、
    /// 録画に映らないこのバーのボタンの説明で知らせる。
    /// </summary>
    private static void RegisterHotKey(nint hwnd, int id, char key, FrameworkElement button, string label)
    {
        if (WindowInterop.RegisterCtrlShiftAltHotKey(hwnd, id, key)) return;
        Log.Info($"ホットキー Ctrl+Shift+Alt+{key} を登録できませんでした（他のアプリが使用中）");
        button.ToolTip = Strings.Format(Strings.Recording_HotKeyUnavailable, label, key);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WindowInterop.WM_HOTKEY) return 0;
        handled = true;
        switch ((int)wParam)
        {
            // 待機中は同じキーで録画を始める（始めたあとは停止）。
            case HotKeyStop when _waiting: BeginRecording(); break;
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

    /// <summary>一時停止中も入力の音量は見せる（再開前にマイクが生きているか確かめられるように）。</summary>
    private void RefreshMeters()
    {
        if (_session.Microphone is { } mic) MicLevel.Update(mic.TakePeak(), MeterInterval);
        if (_session.SystemAudio is { } system) SystemLevel.Update(system.TakePeak(), MeterInterval);
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void OnPause(object sender, RoutedEventArgs e) => TogglePause();

    private void OnStop(object sender, RoutedEventArgs e) => Stop();

    private void OnStart(object sender, RoutedEventArgs e) => BeginRecording();

    private void OnCancel(object sender, RoutedEventArgs e) => Stop();

    private void ShowWaiting()
    {
        Title = Strings.Recording_WaitingTitle;
        Dot.Fill = System.Windows.Media.Brushes.Gray;
        ElapsedText.Text = Strings.Recording_Waiting;
        StartButton.Visibility = Visibility.Visible;
        CancelButton.Visibility = Visibility.Visible;
        PauseButton.Visibility = Visibility.Collapsed;
        StopButton.Visibility = Visibility.Collapsed;
    }

    /// <summary>待機中から録画を始める。</summary>
    private void BeginRecording()
    {
        if (!_waiting || _stopping) return;
        _waiting = false;
        _pipeline.Resume();
        Log.Info("録画開始（待機から）");
        Title = Strings.Recording_Title;
        Dot.Fill = (System.Windows.Media.Brush)FindResource("Record");
        StartButton.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Collapsed;
        PauseButton.Visibility = Visibility.Visible;
        StopButton.Visibility = Visibility.Visible;
        Refresh();
    }

    private void TogglePause()
    {
        if (_stopping || _waiting) return;
        _pipeline.TogglePause();
        Refresh();
    }

    private async void Stop()
    {
        if (_stopping) return;
        _stopping = true;
        _tick.Stop();
        _meterTick.Stop();
        ElapsedText.Text = Strings.Recording_Saving;
        PauseButton.IsEnabled = false;

        nint hwnd = this.Handle();
        WindowInterop.UnregisterHotKeyId(hwnd, HotKeyStop);
        WindowInterop.UnregisterHotKeyId(hwnd, HotKeyPause);

        RecordingResult? result = null;
        CancelButton.IsEnabled = StartButton.IsEnabled = false;
        try
        {
            // エンコーダの確定処理は時間がかかることがあるため UI スレッドを塞がない。
            result = await Task.Run(_pipeline.Stop);
            if (_waiting)
            {
                // 始める前に取りやめた。
                Log.Info("録画を取りやめました（開始前）");
                result = null;
            }
            else if (result.Duration <= TimeSpan.Zero)
            {
                AppController.ShowError(Strings.Recording_NoContent);
                result = null;
            }
            else if (_pipeline.Fault is { } fault)
            {
                AppController.ShowError(fault is LowDiskSpaceException
                    ? Strings.Format(Strings.Recording_FaultCanSave, fault.Message)
                    : Strings.Recording_Faulted, fault);
            }
        }
        catch (Exception ex)
        {
            AppController.ShowError(Strings.Recording_SaveFailed, ex);
        }

        Close();
        Finished?.Invoke(this, result);
    }
}
