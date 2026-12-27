using System.Diagnostics;
using System.IO;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Services;

/// <summary>ログファイルをエクスプローラで見せる（不具合の報告に添えてもらう）。</summary>
public static class LogFolder
{
    public static void Open()
    {
        if (Log.FilePath is not { } path) return;
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return;
            }
            string? folder = Path.GetDirectoryName(path);
            if (folder is null) return;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppController.ShowError(Strings.Format(Strings.App_LogFolderFailed, path), ex);
        }
    }
}
