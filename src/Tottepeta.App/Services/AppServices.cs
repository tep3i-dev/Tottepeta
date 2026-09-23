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
    public AppServices()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        // 仕様§4：%LOCALAPPDATA%\Temp\Tottepeta\
        TempStore = new TempRecordingStore(Path.Combine(localAppData, "Temp", "Tottepeta"));
        Settings = UserSettings.Load(Path.Combine(localAppData, "Tottepeta", "settings.json"));
        Settings.PropertyChanged += (_, _) => Settings.Save();
    }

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

    /// <summary>書き出しと予想サイズ用の解析の両方を行う。ffmpeg が見つからなければ null。</summary>
    public FfmpegExportTranscoder? CreateTranscoder()
    {
        var ffmpeg = FfmpegLocator.Find();
        return ffmpeg is null ? null : new FfmpegExportTranscoder(ffmpeg, Path.Combine(TempStore.RootDirectory, "work"));
    }
}

/// <summary>録画1回分。メーターは録音しない入力では null。</summary>
public sealed record RecordingSession(RecordingPipeline Pipeline, AudioLevelMeter? Microphone, AudioLevelMeter? SystemAudio);
