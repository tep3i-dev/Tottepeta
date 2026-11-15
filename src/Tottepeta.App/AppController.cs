using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.App.Views;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App;

/// <summary>
/// 画面遷移：ランチャー → 範囲選択 → 録画中オーバーレイ → プレビュー/書き出し → 完了。
/// どの画面からも最後はランチャーへ戻り、ランチャーを閉じるとアプリが終わる。
/// </summary>
public sealed class AppController
{
    private readonly AppServices _services;
    private readonly Application _app;
    private LauncherWindow? _launcher;

    public AppController(AppServices services, Application app)
    {
        _services = services;
        _app = app;
    }

    public void ShowLauncher()
    {
        if (_launcher is null)
        {
            _launcher = new LauncherWindow(_services.Settings);
            _launcher.WindowRequested += (_, _) => Run(PickWindow);
            _launcher.RegionRequested += (_, _) => Run(PickRegion);
            _launcher.MonitorRequested += (_, _) => Run(PickMonitor);
            _launcher.Closed += (_, _) => _app.Shutdown();
        }
        _launcher.Show();
        _launcher.Activate();
    }

    private async void Run(Func<Task<CaptureTarget?>> pick)
    {
        _launcher!.Hide();
        CaptureTarget? target;
        try
        {
            target = await pick();
        }
        catch (Exception ex)
        {
            ShowError("録画範囲を選べませんでした。", ex);
            target = null;
        }

        if (target is null)
        {
            ShowLauncher();
            return;
        }
        StartRecording(target);
    }

    private Task<CaptureTarget?> PickWindow()
    {
        var picker = new WindowPickerWindow();
        return Task.FromResult<CaptureTarget?>(picker.ShowDialog() == true ? picker.Selected : null);
    }

    private async Task<CaptureTarget?> PickRegion() => await RegionSelectWindow.SelectAsync(_services.Settings);

    private async Task<CaptureTarget?> PickMonitor()
    {
        var monitors = CaptureTargetEnumerator.Monitors();
        // 仕様§5.1：モニタが1枚なら選ばせずに即開始する。
        if (monitors.Count == 1) return monitors[0];
        return await MonitorPickWindow.SelectAsync(monitors, _services.Settings);
    }

    private void StartRecording(CaptureTarget target)
    {
        RecordingSession? session = null;
        try
        {
            session = _services.CreateRecordingSession(target);
            session.Pipeline.Start(target, _services.TempStore.CreateSessionPath());
        }
        catch (Exception ex)
        {
            session?.Pipeline.Dispose();
            ShowError(ex is LowDiskSpaceException ? ex.Message : "録画を開始できませんでした。", ex);
            ShowLauncher();
            return;
        }

        // 高 DPI の画面は、書き出しで 100% 相当まで縮められるよう拡大率を覚えておく。
        double displayScale = CaptureTargetEnumerator.DisplayScale(target);
        var overlay = new RecordingOverlayWindow(session, target);
        overlay.Finished += (_, result) =>
        {
            session.Pipeline.Dispose();
            if (result is not null) result = result with { DisplayScale = displayScale };
            if (result is null)
            {
                ShowLauncher();
                return;
            }
            ShowPreview(result);
        };
        overlay.Show();
    }

    private void ShowPreview(RecordingResult result)
    {
        var preview = new PreviewWindow(_services, result);
        // 書き出した後・保存せずに閉じた後は、録画をやり直す画面が無いので中間ファイルはその場で消す
        // （数 GB になることがある）。消せなかったものは終了時の 24 時間超の掃除に任せる。
        preview.Exported += (_, path) =>
        {
            _services.TempStore.Delete(result);
            ShowCompletion(path);
        };
        preview.Discarded += (_, _) =>
        {
            _services.TempStore.Delete(result);
            ShowLauncher();
        };
        preview.Show();
        preview.Activate();
    }

    private void ShowCompletion(string outputPath)
    {
        var done = new CompletionWindow(_services, outputPath);
        done.Closed += (_, _) =>
        {
            if (done.ExitRequested) _app.Shutdown();
            else ShowLauncher();
        };
        done.Show();
        done.Activate();
    }

    public static void ShowError(string message, Exception? ex = null)
    {
        Log.Error(message, ex);
        MessageBox.Show(message, "Tottepeta", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
