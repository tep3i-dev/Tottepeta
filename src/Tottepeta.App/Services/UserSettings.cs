using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tottepeta.App.Services;

/// <summary>
/// 前回の選択を覚えておくだけの小さな状態（設定画面は作らない：原則1）。
/// レジストリは使わず %LOCALAPPDATA%\Tottepeta\settings.json に置く。
/// </summary>
public sealed class UserSettings : INotifyPropertyChanged
{
    private string _path = "";
    private bool _includeCursor = true;

    public bool MicrophoneEnabled { get; set; }

    /// <summary>
    /// PC の音も録るか。ウィンドウ録画ではそのアプリの音だけ、範囲・全画面では PC 全体の音になる。
    /// マイクとあわせ、録ったものを書き出しに含めるかはトリム画面で録画ごとに選ぶ（ここには残さない）。
    /// </summary>
    public bool SystemAudioEnabled { get; set; }

    /// <summary>
    /// マウスカーソル（強調表示を含む）を書き出しに含めるか。録画前の選択画面とトリム画面の両方で切り替えられ、
    /// どの画面のスイッチもこの値を共有する。
    /// </summary>
    public bool IncludeCursor
    {
        get => _includeCursor;
        set
        {
            if (_includeCursor == value) return;
            _includeCursor = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IncludeCursor)));
        }
    }

    /// <summary>
    /// 録画範囲を選んだらすぐ録り始めるか。切ると録画バーが「待機中」になり、「録画開始」ボタンかホットキーで始める。
    /// </summary>
    public bool AutoStartRecording { get; set; } = true;

    /// <summary>ランチャーを常に他のウィンドウの手前に出すか。</summary>
    public bool LauncherTopmost { get; set; }

    /// <summary>録画の始め方を ⚙ で変えられるという案内を出し終えたか（初めて録画したあとに 1 度だけ出す）。</summary>
    public bool StartTipShown { get; set; }

    /// <summary>最後に保存したフォルダ。保存ダイアログの初期位置に使う。</summary>
    public string? LastSaveFolder { get; set; }

    /// <summary>画面の表示言語（"ja" / "en"）。null と知らない値は自動（Windows の表示言語が日本語なら日本語、ほかは英語）。</summary>
    public string? Language { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static UserSettings Load(string path)
    {
        UserSettings? s = null;
        try
        {
            if (File.Exists(path)) s = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // 壊れていれば既定値で起動する。
        }
        s ??= new UserSettings();
        s._path = path;
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 保存できなくても動作に支障はない。
        }
    }
}
