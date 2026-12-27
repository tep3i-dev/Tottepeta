using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Tottepeta.App.Services;
using Tottepeta.App.Views;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Localization;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Export;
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
        _launcher ??= CreateLauncher();
        _launcher.Show();
        _launcher.Activate();
    }

    private LauncherWindow CreateLauncher()
    {
        var launcher = new LauncherWindow(_services.Settings);
        launcher.WindowRequested += (_, _) => Run(PickWindow);
        launcher.RegionRequested += (_, _) => Run(PickRegion);
        launcher.MonitorRequested += (_, _) => Run(PickMonitor);
        launcher.AboutRequested += (_, _) => new AboutWindow(_services) { Owner = _launcher }.ShowDialog();
        launcher.LanguageRequested += (_, language) => ChangeLanguage(language);
        // 言語の切り替えで作り直した古いホームを閉じても、アプリは終わらない。
        launcher.Closed += (_, _) => { if (launcher == _launcher) _app.Shutdown(); };
        return launcher;
    }

    /// <summary>表示言語を変える。XAML の文言は読み込み時に決まるので、ホームを同じ位置に作り直して反映する。</summary>
    private void ChangeLanguage(string? language)
    {
        _services.Settings.Language = language;
        _services.Settings.Save();
        UiLanguage.Apply(language);

        var old = _launcher!;
        _launcher = CreateLauncher();
        _launcher.WindowStartupLocation = WindowStartupLocation.Manual;
        _launcher.Left = old.Left;
        _launcher.Top = old.Top;
        ShowLauncher();
        old.Close();
    }

    /// <summary>録画を 1 本終えてホームへ戻る。初めてなら、録画の始め方を変えられることを 1 度だけ知らせる。</summary>
    private void ShowLauncherAfterRecording()
    {
        ShowLauncher();
        _launcher!.ShowStartTipOnce();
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
            ShowError(Strings.App_PickFailed, ex);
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

    /// <summary>録画中に記録（<see cref="RecordingManifest"/>）の経過時間を書き足す間隔。落ちたときに失う長さの目安。</summary>
    private static readonly TimeSpan ManifestInterval = TimeSpan.FromSeconds(2);

    private void StartRecording(CaptureTarget target)
    {
        RecordingSession? session = null;
        string videoPath = _services.TempStore.CreateSessionPath();
        // 高 DPI の画面は、書き出しで 100% 相当まで縮められるよう拡大率を覚えておく。
        double displayScale = CaptureTargetEnumerator.DisplayScale(target);
        RecordingManifest manifest;
        // 「自動で録画を開始する」を切っていれば、一時停止で開いて録画バーの「録画開始」を待つ。
        bool waitForStart = !_services.Settings.AutoStartRecording;
        try
        {
            session = _services.CreateRecordingSession(target);
            session.Pipeline.Start(target, videoPath, startPaused: waitForStart);
            var size = session.Pipeline.VideoSize;
            manifest = new RecordingManifest(size.Width, size.Height, displayScale, session.Pipeline.AudioTracks,
                DateTime.UtcNow, Environment.ProcessId, CrashGuard.CurrentProcessStartedUtc);
            Log.Info($"{(waitForStart ? "録画の準備（開始待ち）" : "録画開始")}：{Describe(target)} {size.Width}x{size.Height}（拡大率 {displayScale:0.##}）"
                + $" 音声 {(manifest.AudioTracks.Count == 0 ? "なし" : string.Join("・", manifest.AudioTracks.Select(t => t.Source)))}"
                + $" → {videoPath}");
        }
        catch (Exception ex)
        {
            session?.Pipeline.Dispose();
            ShowError(ex is LowDiskSpaceException ? ex.Message : Strings.App_StartRecordingFailed, ex);
            ShowLauncher();
            return;
        }

        // 落ちても次の起動で復元できるよう、録画中は記録を書き足す。
        SaveManifest(manifest, videoPath);
        var pipeline = session.Pipeline;
        var manifestTick = new DispatcherTimer(ManifestInterval, DispatcherPriority.Background,
            (_, _) => SaveManifest(manifest with { Elapsed = pipeline.Elapsed }, videoPath), Dispatcher.CurrentDispatcher);
        manifestTick.Start();

        var overlay = new RecordingOverlayWindow(session, target, waitForStart);
        overlay.Finished += (_, result) =>
        {
            manifestTick.Stop();
            session.Pipeline.Dispose();
            if (result is null)
            {
                if (pipeline.Elapsed <= TimeSpan.Zero)
                {
                    // 何も録れていない（開始前に取りやめた等）。中間ファイルは残さない。
                    _services.TempStore.Delete(new RecordingResult(videoPath, TimeSpan.Zero, pipeline.VideoSize, []));
                }
                else
                {
                    Log.Info("録画を保存できませんでした（中間ファイルは次の起動で復元を試みます）");
                }
                ShowLauncher();
                return;
            }
            result = result with { DisplayScale = displayScale };
            SaveManifest(manifest with { Elapsed = result.Duration, AudioTracks = result.AudioTracks, Completed = true }, videoPath);
            Log.Info($"録画終了：{result.Duration:hh\\:mm\\:ss\\.f}");
            ShowPreview(result);
        };
        overlay.Show();
    }

    private static string Describe(CaptureTarget target) => target switch
    {
        // 題名は書かない（ログを報告に添えてもらうときに、開いていた文書の名前などを出さないため）。
        CaptureTarget.Window => "ウィンドウ",
        CaptureTarget.Region => "範囲",
        CaptureTarget.Monitor => "全画面",
        _ => target.GetType().Name,
    };

    private static void SaveManifest(RecordingManifest manifest, string videoPath)
    {
        try
        {
            manifest.Save(videoPath);
        }
        catch (Exception ex)
        {
            // 記録が書けなくても録画は続ける（落ちたときに復元できないだけ）。
            Log.Error("録画の記録を書けませんでした", ex);
        }
    }

    /// <summary>
    /// 前回アプリが落ちて、書き出しも破棄もされずに残った録画があれば、プレビューを開いて保存するか尋ねる。
    /// 一番新しいもの 1 つだけを尋ね、それより古いものは終了時の 24 時間超の掃除に任せる。
    /// </summary>
    public async void OfferRecovery()
    {
        try
        {
            var found = _services.TempStore.FindRecoverable(CrashGuard.IsRunning);
            if (found.Count == 0) return;
            var (video, manifest) = found[0];
            Log.Info($"前回の録画が残っています：{video}（{(manifest.Completed ? "録画は完了" : "録画中に終了")}）");

            var duration = await RecoverableDurationAsync(video, manifest);
            if (duration is not { } length || length <= TimeSpan.Zero)
            {
                Log.Error($"残っていた録画を読めませんでした：{video}");
                return;
            }

            string when = manifest.StartedUtc.ToLocalTime().ToString(Strings.App_RecoveryDateFormat, CultureInfo.CurrentUICulture);
            string partial = manifest.Completed ? "" : Strings.App_RecoveryPartial;
            var answer = MessageBox.Show(_launcher!,
                Strings.Format(Strings.App_RecoveryQuestion, when, FormatLength(length), partial),
                Strings.App_RecoveryTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

            var result = manifest.ToResult(video, length);
            if (answer == MessageBoxResult.Yes)
            {
                Log.Info($"録画を復元：{FormatLength(length)}");
                _launcher!.Hide();
                ShowPreview(result);
            }
            else if (answer == MessageBoxResult.No)
            {
                Log.Info("残っていた録画を削除");
                _services.TempStore.Delete(result);
            }
        }
        catch (Exception ex)
        {
            ShowError(Strings.App_RecoveryFailed, ex);
        }
    }

    /// <summary>
    /// 復元する録画の長さ。正しく止めた録画は記録した長さ、途中で落ちた録画は WAV のヘッダを直し、Media Foundation で書けた分の長さを読む。
    /// </summary>
    private async Task<TimeSpan?> RecoverableDurationAsync(string video, RecordingManifest manifest)
    {
        if (manifest.Completed) return manifest.Elapsed;

        foreach (var track in manifest.AudioTracks)
        {
            try
            {
                if (File.Exists(track.Path)) WavFileWriter.Repair(track.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Error($"音声を直せませんでした：{track.Path}", ex);
            }
        }

        TimeSpan? probed = null;
        try
        {
            probed = await Task.Run(() => MfMediaInfo.Duration(video));
        }
        catch (Exception ex)
        {
            Log.Error("残っていた録画の長さを読めませんでした", ex);
        }
        // 読めないときは記録した経過時間で代える（プレビューで確かめられる）。
        return probed is { } p && p > TimeSpan.Zero ? p : manifest.Elapsed;
    }

    private static string FormatLength(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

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
            ShowLauncherAfterRecording();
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
            else ShowLauncherAfterRecording();
        };
        done.Show();
        done.Activate();
    }

    public static void ShowError(string message, Exception? ex = null)
    {
        Log.Error(message, ex);
        ErrorDialog.Show(message);
    }
}
