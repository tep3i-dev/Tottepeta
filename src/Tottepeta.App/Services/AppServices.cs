using System.IO;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;
using Tottepeta.Core.Platform;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Audio;
using Tottepeta.Windows.Capture;
using Tottepeta.Windows.Cursor;
using Tottepeta.Windows.Encoding;
using Tottepeta.Windows.Export;
using Tottepeta.Windows.Shell;

namespace Tottepeta.App.Services;

/// <summary>
/// 合成ルート。UI は Core のインターフェースだけを使い、Windows 実装はここで注入する。
/// DI コンテナは依存を増やすだけなので使わない。
/// </summary>
public sealed class AppServices
{
    /// <summary>設定の読み込み。表示言語は最初の窓より前に決めるので、<see cref="AppServices"/> より先に読む。</summary>
    public static UserSettings LoadSettings() => UserSettings.Load(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tottepeta", "settings.json"));

    public AppServices(UserSettings settings)
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        // 仕様§4：%LOCALAPPDATA%\Temp\Tottepeta\
        TempStore = new TempRecordingStore(Path.Combine(localAppData, "Temp", "Tottepeta"));
        Settings = settings;
        Settings.PropertyChanged += (_, _) => Settings.Save();
        // ffmpeg の機能の確認は数秒かかることがあるため、起動と同時に裏で始めておく（結果はキャッシュされる）。
        Ffmpeg = Task.Run(() => new FfmpegProbe(Path.Combine(localAppData, "Tottepeta", "ffmpeg-probe.json")).SelectAsync());
    }

    /// <summary>書き出しに使う ffmpeg（見つからなければ null。書き出せない ffmpeg のこともある）。</summary>
    public Task<FfmpegCapabilities?> Ffmpeg { get; }

    public TempRecordingStore TempStore { get; }
    public UserSettings Settings { get; }
    public IExportPlanner ExportPlanner { get; } = new ExportPlanner();
    public IClipboardFileWriter Clipboard { get; } = new ClipboardFileWriter();

    public RecordingSession CreateRecordingSession(CaptureTarget target)
    {
        var audio = new List<AudioInput>();
        AudioLevelMeter? micMeter = null, systemMeter = null;
        if (Settings.MicrophoneEnabled && MfMicrophoneCapturer.IsDeviceAvailable())
        {
            micMeter = new AudioLevelMeter();
            audio.Add(new AudioInput(AudioSource.Microphone, new MeteredAudioCapturer(new MfMicrophoneCapturer(), micMeter)));
        }
        if (Settings.SystemAudioEnabled)
        {
            systemMeter = new AudioLevelMeter();
            var loopback = target is CaptureTarget.Window w ? WasapiLoopbackCapturer.ForWindow(w.Handle) : new WasapiLoopbackCapturer();
            audio.Add(new AudioInput(AudioSource.SystemAudio, new MeteredAudioCapturer(loopback, systemMeter)));
        }

        var pipeline = new RecordingPipeline(new WgcScreenCapturer(), new MfRecordingEncoder(), new PollingCursorStateSource(), audio);
        return new RecordingSession(pipeline, micMeter, systemMeter);
    }

    /// <summary>書き出しと予想サイズ用の解析の両方を行う。書き出せる ffmpeg が無ければ null。</summary>
    public async Task<FfmpegExportTranscoder?> CreateTranscoderAsync()
    {
        var ffmpeg = await Ffmpeg;
        return ffmpeg is { CanExport: true, Encoder: { } encoder, AacEncoder: { } aac }
            ? new FfmpegExportTranscoder(ffmpeg.Path, Path.Combine(TempStore.RootDirectory, "work"), encoder, aac)
            : null;
    }
}

/// <summary>録画1回分。メーターは録音しない入力では null。</summary>
public sealed record RecordingSession(RecordingPipeline Pipeline, AudioLevelMeter? Microphone, AudioLevelMeter? SystemAudio);
