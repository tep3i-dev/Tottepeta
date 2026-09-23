using System.IO;
using System.Text.Json;

namespace Tottepeta.App.Services;

/// <summary>
/// 前回の選択を覚えておくだけの小さな状態（設定画面は作らない：原則1）。
/// レジストリは使わず %LOCALAPPDATA%\Tottepeta\settings.json に置く。
/// </summary>
public sealed class UserSettings
{
    private string _path = "";

    public bool MicrophoneEnabled { get; set; }

    /// <summary>最後に保存したフォルダ。保存ダイアログの初期位置に使う。</summary>
    public string? LastSaveFolder { get; set; }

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
