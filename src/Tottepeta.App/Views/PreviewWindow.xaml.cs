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
using Tottepeta.Core.Export;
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

    /// <summary>音声プレーヤーが映像からこれ以上ずれたら位置を合わせ直す。</summary>
    private static readonly TimeSpan AudioResyncThreshold = TimeSpan.FromMilliseconds(120);
    private CancellationTokenSource? _exportCts;
    private bool _playing;
    private bool _exported;

    public PreviewWindow(AppServices services, RecordingResult recording)
    {
        _services = services;
        _recording = recording;
        _vm = new PreviewViewModel(services.BitrateCalculator, recording, services.Settings);
        InitializeComponent();
        DataContext = _vm;
        CursorImage.Source = _spriteBitmap;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PreviewViewModel.IncludeCursor)) UpdateCursorOverlay();
            if (e.PropertyName is nameof(PreviewViewModel.IncludeMicrophone) or nameof(PreviewViewModel.IncludeSystemAudio)) UpdateMute();
        };
        CursorCanvas.SizeChanged += (_, _) => UpdateCursorOverlay();

        // 録っていない入力はスイッチを出さない。
        MicToggle.Visibility = _vm.HasMicrophone ? Visibility.Visible : Visibility.Collapsed;
        SystemAudioToggle.Visibility = _vm.HasSystemAudio ? Visibility.Visible : Visibility.Collapsed;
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
            Title = "保存先を選択",
            Filter = "MP4 動画 (*.mp4)|*.mp4",
            DefaultExt = ".mp4",
            AddExtension = true,
            FileName = $"録画 {DateTime.Now:yyyy-MM-dd HHmm}",
            InitialDirectory = Directory.Exists(_services.Settings.LastSaveFolder)
                ? _services.Settings.LastSaveFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        };
        if (dialog.ShowDialog(this) != true) return;

        string output = dialog.FileName;
        _services.Settings.LastSaveFolder = Path.GetDirectoryName(output);
        _services.Settings.Save();

        var transcoder = _services.CreateTranscoder();
        if (transcoder is null)
        {
            AppController.ShowError("書き出しに必要な ffmpeg が見つかりません。Tottepeta.exe と同じフォルダの ffmpeg フォルダを確認してください。");
            return;
        }

        _exportCts = new CancellationTokenSource();
        ExportTitle.Text = $"「{_vm.Selected.Name}」で書き出し中…";
        ExportProgress.Value = 0;
        ExportPercent.Text = "0%";
        ExportingPanel.Visibility = Visibility.Visible;
        var progress = new Progress<double>(p =>
        {
            ExportProgress.Value = p;
            ExportPercent.Text = $"{(int)(p * 100)}%";
        });

        try
        {
            var cursor = _vm.IncludeCursor ? _recording.Cursor : null;
            var request = new ExportRequest(_recording.TempFilePath, _vm.SelectedAudioPaths, output, _vm.Trim, plan, cursor);
            await transcoder.ExportAsync(request, progress, _exportCts.Token);
            _exported = true;
            // 書き出し中の印を外してから閉じる（残っていると OnClosing が「書き出し中に閉じた」とみなして閉じるのを止める）。
            _exportCts.Dispose();
            _exportCts = null;
            Close();
            Exported?.Invoke(this, output);
        }
        catch (OperationCanceledException)
        {
            ExportingPanel.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ExportingPanel.Visibility = Visibility.Collapsed;
            System.Diagnostics.Debug.WriteLine((ex as ExportFailedException)?.Diagnostics);
            AppController.ShowError("書き出しに失敗しました。保存先に書き込めるか、空き容量があるかを確認してください。", ex);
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
        if (!_exported && MessageBox.Show(this, "録画を保存せずに閉じますか？", "Tottepeta", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            e.Cancel = true;
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _tick.Stop();
        _vm.Dispose();
        Player.Close();
        foreach (var (player, _) in _audioPlayers) player.Close();
        base.OnClosed(e);
        if (!_exported) Discarded?.Invoke(this, EventArgs.Empty);
    }
}
