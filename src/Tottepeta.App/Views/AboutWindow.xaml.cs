using System.Diagnostics;
using System.IO;
using System.Windows;
using Tottepeta.App.Services;

namespace Tottepeta.App.Views;

/// <summary>「アプリについて」：版・使っている ffmpeg・Windows の版と、ライセンス・ログへの入口。不具合の報告で版を伝えてもらう用。</summary>
public partial class AboutWindow : Window
{
    /// <summary>配布物で exe の隣に置くライセンス表記（build/package.ps1）。</summary>
    private static readonly string NoticesPath = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md");

    public AboutWindow(AppServices services)
    {
        InitializeComponent();
        VersionText.Text = $"バージョン {AppVersion.Display}";
        WindowsText.Text = Environment.OSVersion.Version.ToString();
        LicenseButton.IsEnabled = File.Exists(NoticesPath);
        Loaded += async (_, _) =>
        {
            try
            {
                var ffmpeg = await services.Ffmpeg;
                FfmpegText.Text = ffmpeg is null
                    ? "見つかりません（書き出しには ffmpeg が必要です）"
                    : $"{ffmpeg.VersionText}（{(ffmpeg.IsBundled ? "同梱" : "PC に入っているもの")}・{(ffmpeg.Encoder?.ToString() ?? "書き出し不可")}）";
                FfmpegText.ToolTip = ffmpeg?.Path;
            }
            catch (Exception)
            {
                FfmpegText.Text = "確認できませんでした";
            }
        };
    }

    private void OnLicense(object sender, RoutedEventArgs e)
    {
        try
        {
            // .md に関連付けが無い PC もあるので、メモ帳で開く。
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{NoticesPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppController.ShowError("ライセンスの表記を開けませんでした。", ex);
        }
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => LogFolder.Open();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
