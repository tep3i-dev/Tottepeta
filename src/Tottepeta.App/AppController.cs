using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.App.Views;
using Tottepeta.Core.Capture;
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
        var picker = new WindowPickerWindow(_services.Settings);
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
        RecordingPipeline? pipeline = null;
        try
        {
            pipeline = _services.CreateRecordingPipeline(_services.Settings.MicrophoneEnabled);
            pipeline.Start(target, _services.TempStore.CreateSessionPath());
        }
        catch (Exception ex)
        {
            pipeline?.Dispose();
            ShowError("録画を開始できませんでした。", ex);
            ShowLauncher();
            return;
        }

        var overlay = new RecordingOverlayWindow(pipeline, target);
        overlay.Finished += (_, result) =>
        {
            pipeline.Dispose();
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
        preview.Exported += (_, path) => ShowCompletion(path);
        preview.Discarded += (_, _) => ShowLauncher();
        preview.Show();
        preview.Activate();
    }

    private void ShowCompletion(string outputPath)
    {
        var done = new CompletionWindow(_services, outputPath);
        done.Closed += (_, _) => ShowLauncher();
        done.Show();
        done.Activate();
    }

    public static void ShowError(string message, Exception? ex = null)
    {
        System.Diagnostics.Debug.WriteLine(ex);
        MessageBox.Show(message, "Tottepeta", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
