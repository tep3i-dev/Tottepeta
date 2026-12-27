using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Tottepeta.App.Services;
using Tottepeta.Core.Cursor;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;
using Tottepeta.Core.Recording;

namespace Tottepeta.App.Views;

/// <summary>録画後のプレビュー・前後トリム・プリセット選択・書き出し（仕様§5.3）。</summary>
public partial class PreviewWindow : Window
{
    private readonly AppServices _services;
    private readonly RecordingResult _recording;
    private readonly PreviewViewModel _vm;
    private readonly DispatcherTimer _tick;
    private readonly CursorOverlayRenderer _cursorRenderer = new();
    private readonly byte[] _sprite = new byte[CursorLayer.SpriteSize * CursorLayer.SpriteSize * 4];
    private readonly WriteableBitmap _spriteBitmap = new(CursorLayer.SpriteSize, CursorLayer.SpriteSize, 96, 96, PixelFormats.Bgra32, null);
    private readonly List<(MediaElement Player, RecordedAudioTrack Track)> _audioPlayers = [];

    private readonly Dictionary<AudioSource, AudioEnvelope> _envelopes = [];
    private readonly CancellationTokenSource _closing = new();
    private readonly DispatcherTimer _analysisDelay;
    private CancellationTokenSource? _analysisCts;

    /// <summary>メーターに出す区間（再生位置の直前）。表示の更新間隔と揃える。</summary>
    private static readonly TimeSpan MeterWindow = TimeSpan.FromMilliseconds(40);

    /// <summary>音声プレーヤーが映像からこれ以上ずれたら位置を合わせ直す。</summary>
    private static readonly TimeSpan AudioResyncThreshold = TimeSpan.FromMilliseconds(120);
    private CancellationTokenSource? _exportCts;
    private bool _playing;
    private bool _exported;

    public PreviewWindow(AppServices services, RecordingResult recording)
    {
        _services = services;
        _recording = recording;
        _vm = new PreviewViewModel(services.ExportPlanner, recording, services.Settings);
        InitializeComponent();
        DataContext = _vm;
        CursorImage.Source = _spriteBitmap;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PreviewViewModel.IncludeCursor)) UpdateCursorOverlay();
            if (e.PropertyName is nameof(PreviewViewModel.IncludeMicrophone) or nameof(PreviewViewModel.IncludeSystemAudio)) UpdateMute();
            if (e.PropertyName == nameof(PreviewViewModel.CropEnabled))
            {
                CropFrame.Visibility = _vm.CropEnabled ? Visibility.Visible : Visibility.Collapsed;
                ScheduleAnalysis();
            }
        };
        CropFrame.VideoSize = recording.VideoSize;
        CropFrame.CropChanged += (_, _) =>
        {
            _vm.CropRect = CropFrame.Crop;
            ScheduleAnalysis();
        };
        // 枠を動かしている間は解析をやり直さず、止まってから少し待って始める。
        _analysisDelay = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) =>
        {
            _analysisDelay!.Stop();
            _ = AnalyzeAsync();
        }, Dispatcher);
        _analysisDelay.Stop();
        // 切り抜き枠の上でも、ドラッグしないクリックはこれまでどおり再生・一時停止にする。
        CropFrame.Clicked += (_, _) => TogglePlay();
        CursorCanvas.SizeChanged += (_, _) => UpdateCursorOverlay();

        // 録っていない入力はスイッチを出さない。
        MicGroup.Visibility = _vm.HasMicrophone ? Visibility.Visible : Visibility.Collapsed;
        SystemAudioGroup.Visibility = _vm.HasSystemAudio ? Visibility.Visible : Visibility.Collapsed;
        if (recording.Track(AudioSource.Microphone) is { } mic) _audioPlayers.Add((MicPlayer, mic));
        if (recording.Track(AudioSource.SystemAudio) is { } system) _audioPlayers.Add((SystemPlayer, system));
        UpdateMute();

        Timeline.Duration = recording.Duration;
        Timeline.RangeChanged += (_, isStart) =>
        {
            _vm.Trim = Timeline.Range;
            Pause();
            Seek(isStart ? Timeline.Range.Start : Timeline.Range.End);
        };
        Timeline.SeekRequested += (_, t) => Seek(t);

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, (_, _) => OnTick(), Dispatcher);
        Loaded += (_, _) =>
        {
            Player.Source = new Uri(recording.TempFilePath);
            // Manual モードでは Play → Pause で最初のフレームを表示させる。
            Player.Play();
            Player.Pause();
            foreach (var (player, track) in _audioPlayers)
            {
                player.Source = new Uri(track.Path);
                player.Play();
                player.Pause();
            }
            _ = LoadEnvelopesAsync();
            _ = InitializeFfmpegAsync();
            _tick.Start();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; } };
    }

    /// <summary>書き出しが完了した。引数は保存先パス。</summary>
    public event EventHandler<string>? Exported;

    /// <summary>保存せずに閉じた。</summary>
    public event EventHandler? Discarded;

    private void OnMediaOpened(object sender, RoutedEventArgs e) => Seek(TimeSpan.Zero);

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        // プレビューが再生できない環境（Media Feature Pack が無い N エディション等）でも、トリムと書き出しはできる。
        PlayBadge.Visibility = Visibility.Collapsed;
    }

    private void OnTick()
    {
        UpdateCursorOverlay();
        UpdateMeters();
        if (!_playing) return;
        var pos = Player.Position;
        if (pos >= _vm.Trim.End)
        {
            Pause();
            Seek(_vm.Trim.Start);
            return;
        }
        Timeline.Position = pos;

        // 別々のプレーヤーは少しずつずれるので、映像を基準に合わせる。
        foreach (var (player, _) in _audioPlayers)
        {
            if ((player.Position - pos).Duration() > AudioResyncThreshold) player.Position = pos;
        }
    }

    private void UpdateMute()
    {
        MicPlayer.IsMuted = !_vm.IncludeMicrophone;
        SystemPlayer.IsMuted = !_vm.IncludeSystemAudio;
        // 含めない入力のメーターは薄くする（音が入っているかは確かめられるよう、振れはそのまま）。
        MicLevel.Opacity = _vm.IncludeMicrophone ? 1 : 0.4;
        SystemLevel.Opacity = _vm.IncludeSystemAudio ? 1 : 0.4;
    }

    /// <summary>見つかった ffmpeg に合わせて書き出し方を決め、足りないときだけ知らせる。</summary>
    private async Task InitializeFfmpegAsync()
    {
        var ffmpeg = await _services.Ffmpeg;
        if (ffmpeg is { CanExport: true, Encoder: { } encoder }) _vm.SetFfmpeg(encoder, ffmpeg.CanEstimate);
        else _vm.SetFfmpeg(VideoEncoder.X264, canEstimate: false);

        if (FfmpegNotice.For(ffmpeg) is { } notice)
        {
            FfmpegNoticeText.Text = notice;
            FfmpegNoticeBar.Visibility = Visibility.Visible;
        }
        if (ffmpeg?.CanEstimate == true) await AnalyzeAsync();
    }

    private void ScheduleAnalysis()
    {
        _analysisDelay.Stop();
        _analysisDelay.Start();
    }

    /// <summary>
    /// 予想サイズのための解析エンコード（録画全体、書き出しと同じ切り抜き・大きさ）。切り抜きが変わったらやり直す。
    /// やり直している間は前回の結果を画素数で換算した概算を出しておく。
    /// </summary>
    private async Task AnalyzeAsync()
    {
        _analysisCts?.Cancel();
        if (_exportCts is not null || (await _services.Ffmpeg)?.CanEstimate != true) return;
        if (await _services.CreateTranscoderAsync() is not { } analyzer) return;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _analysisCts = cts;
        var crop = _vm.Crop;
        var size = _vm.AnalysisSize;
        try
        {
            var profile = await analyzer.AnalyzeAsync(_recording.TempFilePath, _recording.VideoSize, crop, size, _recording.Duration, null, cts.Token);
            if (!cts.IsCancellationRequested) _vm.Profile = profile;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            // 見積もれなくても書き出しはできる（予想サイズが「見積もり中」のまま）。
            Log.Error("予想サイズの見積もりに失敗", ex);
        }
        finally
        {
            if (_analysisCts == cts) _analysisCts = null;
            cts.Dispose();
        }
    }

    /// <summary>メーター用に、録音した WAV の音量の推移を先に読んでおく。長い録画でも UI を止めない。</summary>
    private async Task LoadEnvelopesAsync()
    {
        foreach (var track in _recording.AudioTracks)
        {
            try
            {
                var envelope = await Task.Run(() => AudioEnvelope.Read(track.Path, _closing.Token));
                _envelopes[track.Source] = envelope;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException)
            {
                // 読めなくてもメーターが出ないだけ。
                Log.Error($"音量の推移を読めませんでした：{track.Path}", ex);
            }
        }
    }

    /// <summary>再生中は再生位置の直前の音量を、止まっているときは0へ戻す。</summary>
    private void UpdateMeters()
    {
        var pos = Player.Position;
        foreach (var (source, bar) in new[] { (AudioSource.Microphone, MicLevel), (AudioSource.SystemAudio, SystemLevel) })
        {
            double peak = _playing && _envelopes.TryGetValue(source, out var env)
                ? env.PeakBetween(pos - MeterWindow, pos)
                : 0;
            bar.Update(peak, MeterWindow);
        }
    }

    private void OnTogglePlay(object sender, MouseButtonEventArgs e) => TogglePlay();

    private void TogglePlay()
    {
        if (_playing)
        {
            Pause();
            return;
        }
        var pos = Player.Position;
        if (pos < _vm.Trim.Start || pos >= _vm.Trim.End - TimeSpan.FromMilliseconds(50)) Seek(_vm.Trim.Start);
        foreach (var (player, _) in _audioPlayers) player.Position = Player.Position;
        Player.Play();
        foreach (var (player, _) in _audioPlayers) player.Play();
        _playing = true;
        PlayBadge.Visibility = Visibility.Collapsed;
    }

    private void Pause()
    {
        Player.Pause();
        foreach (var (player, _) in _audioPlayers) player.Pause();
        _playing = false;
        PlayBadge.Visibility = Visibility.Visible;
    }

    private void Seek(TimeSpan t)
    {
        Player.Position = t;
        foreach (var (player, _) in _audioPlayers) player.Position = t;
        Timeline.Position = t;
        UpdateCursorOverlay();
    }

    /// <summary>プレビューの現在位置のカーソルを、動画の表示領域に合わせて重ねる。</summary>
    private void UpdateCursorOverlay()
    {
        if (!_vm.IncludeCursor || _recording.Cursor is not { } track || CursorCanvas.ActualWidth <= 0)
        {
            CursorImage.Visibility = Visibility.Collapsed;
            return;
        }

        var t = _playing ? Player.Position : Timeline.Position;
        var origin = CursorLayer.RenderSprite(track, t, _sprite, _cursorRenderer);
        int size = CursorLayer.SpriteSize;
        _spriteBitmap.WritePixels(new Int32Rect(0, 0, size, size), _sprite, size * 4, 0);

        // Stretch=Uniform と同じ配置を計算する。
        double vw = _recording.VideoSize.Width, vh = _recording.VideoSize.Height;
        double scale = Math.Min(CursorCanvas.ActualWidth / vw, CursorCanvas.ActualHeight / vh);
        double ox = (CursorCanvas.ActualWidth - vw * scale) / 2, oy = (CursorCanvas.ActualHeight - vh * scale) / 2;
        CursorCanvas.Clip = new RectangleGeometry(new Rect(ox, oy, vw * scale, vh * scale));
        CursorImage.Width = CursorImage.Height = size * scale;
        Canvas.SetLeft(CursorImage, ox + origin.X * scale);
        Canvas.SetTop(CursorImage, oy + origin.Y * scale);
        CursorImage.Visibility = Visibility.Visible;
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => Close();

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPlan is not { } plan) return;
        Pause();

        var dialog = new SaveFileDialog
        {
            Title = Strings.Preview_SaveDialogTitle,
            Filter = Strings.Preview_SaveFilter,
            DefaultExt = ".mp4",
            AddExtension = true,
            FileName = Strings.Format(Strings.Preview_DefaultFileName, DateTime.Now),
            InitialDirectory = Directory.Exists(_services.Settings.LastSaveFolder)
                ? _services.Settings.LastSaveFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        };
        if (dialog.ShowDialog(this) != true) return;

        string output = dialog.FileName;
        try
        {
            _services.Settings.LastSaveFolder = Path.GetDirectoryName(output);
            _services.Settings.Save();

            var transcoder = await _services.CreateTranscoderAsync();
            if (transcoder is null)
            {
                AppController.ShowError(FfmpegNotice.For(await _services.Ffmpeg) ?? Strings.Preview_FfmpegMissing);
                return;
            }

            // 書き出しと解析を同時に走らせると両方遅くなるので、解析は止める。
            _analysisDelay.Stop();
            _analysisCts?.Cancel();
            _exportCts = new CancellationTokenSource();
            ExportTitle.Text = Strings.Format(Strings.Preview_ExportingAs, _vm.Selected.Name);
            ExportProgress.Value = 0;
            ExportPercent.Text = "0%";
            ExportingPanel.Visibility = Visibility.Visible;
            var progress = new Progress<double>(p =>
            {
                // 画質基準で上限を超え、2パスで作り直し始めると進捗が戻る。
                if (p + 0.2 < ExportProgress.Value) ExportTitle.Text = Strings.Preview_Refitting;
                ExportProgress.Value = p;
                ExportPercent.Text = $"{(int)(p * 100)}%";
            });

            var cursor = _vm.IncludeCursor ? _recording.Cursor : null;
            var request = new ExportRequest(_recording.TempFilePath, _recording.VideoSize, _vm.SelectedAudioPaths, output, _vm.Trim, plan, cursor, _vm.Crop);
            Log.Info($"書き出し開始：「{_vm.Selected.Name}」{transcoder.Encoder} 長さ {_vm.Trim.Duration:hh\\:mm\\:ss\\.f}");
            await transcoder.ExportAsync(request, progress, _exportCts.Token);
            Log.Info($"書き出し完了：{FileSizeText.Format(new FileInfo(output).Length)}");
            _exported = true;
            // 書き出し中の印を外してから閉じる（残っていると OnClosing が「書き出し中に閉じた」とみなして閉じるのを止める）。
            _exportCts.Dispose();
            _exportCts = null;
            Close();
            Exported?.Invoke(this, output);
        }
        catch (OperationCanceledException)
        {
            Log.Info("書き出しを中断");
            ExportingPanel.Visibility = Visibility.Collapsed;
        }
        catch (ExportFailedException ex) when (ex.IsTooLong)
        {
            // 画質基準でも2パスでも上限に収まらなかった。
            ExportingPanel.Visibility = Visibility.Collapsed;
            AppController.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ExportingPanel.Visibility = Visibility.Collapsed;
            var failed = ex as ExportFailedException;
            if (failed?.Diagnostics is { } diagnostics) Log.Error("ffmpeg の出力" + Environment.NewLine + diagnostics);
            string message = Strings.Preview_ExportFailed;
            if (failed?.Reason is { } reason) message += "\n\n" + Strings.Format(Strings.Preview_FfmpegError, reason);
            AppController.ShowError(message, ex);
        }
        finally
        {
            _exportCts?.Dispose();
            _exportCts = null;
        }
    }

    private void OnCancelExport(object sender, RoutedEventArgs e) => _exportCts?.Cancel();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_exportCts is not null)
        {
            // 書き出し中に閉じようとした場合はまず中断する。
            _exportCts.Cancel();
            e.Cancel = true;
            return;
        }
        if (!_exported && MessageBox.Show(this, Strings.Preview_DiscardQuestion, "Tottepeta", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            e.Cancel = true;
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing.Cancel();
        _analysisDelay.Stop();
        _tick.Stop();
        _vm.Dispose();
        Player.Close();
        foreach (var (player, _) in _audioPlayers) player.Close();
        base.OnClosed(e);
        if (!_exported) Discarded?.Invoke(this, EventArgs.Empty);
    }
}
