using System.IO;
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
    public IBitrateCalculator BitrateCalculator { get; } = new BitrateCalculator();
    public IClipboardFileWriter Clipboard { get; } = new ClipboardFileWriter();

    public RecordingPipeline CreateRecordingPipeline(bool microphone)
    {
        IAudioCapturer? audio = microphone && MfMicrophoneCapturer.IsDeviceAvailable() ? new MfMicrophoneCapturer() : null;
        return new RecordingPipeline(new WgcScreenCapturer(), new MfRecordingEncoder(), new PollingCursorStateSource(), audio);
    }

    /// <summary>ffmpeg が見つからなければ null。</summary>
    public IExportTranscoder? CreateTranscoder()
    {
        var ffmpeg = FfmpegLocator.Find();
        return ffmpeg is null ? null : new FfmpegExportTranscoder(ffmpeg, Path.Combine(TempStore.RootDirectory, "work"));
    }
}
