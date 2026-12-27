using System.Diagnostics;
using System.IO;
using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Views;

/// <summary>「アプリについて」：版・使っている ffmpeg・Windows の版と、ライセンス・ログへの入口。不具合の報告で版を伝えてもらう用。</summary>
public partial class AboutWindow : Window
{
    /// <summary>配布物で exe の隣に置くライセンス表記（build/package.ps1）。</summary>
    private static readonly string NoticesPath = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md");

    public AboutWindow(AppServices services)
    {
        InitializeComponent();
        VersionText.Text = Strings.Format(Strings.About_Version, AppVersion.Display);
        WindowsText.Text = Environment.OSVersion.Version.ToString();
        LicenseButton.IsEnabled = File.Exists(NoticesPath);
        Loaded += async (_, _) =>
        {
            try
            {
                var ffmpeg = await services.Ffmpeg;
                FfmpegText.Text = ffmpeg is null
                    ? Strings.About_FfmpegNotFound
                    : Strings.Format(Strings.About_FfmpegVersion, ffmpeg.VersionText, ffmpeg.IsBundled ? Strings.About_FfmpegBundled : Strings.About_FfmpegInstalled);
                FfmpegText.ToolTip = ffmpeg?.Path;
                // ffmpeg は同梱でも、GPU / Windows 標準のエンコーダはこの PC のものを使う。どこにあるかが分かるように書く。
                EncoderText.Text = ffmpeg is { CanExport: true, Encoder: { } encoder } ? EncoderLabel(encoder) : Strings.About_CannotExport;
            }
            catch (Exception)
            {
                FfmpegText.Text = Strings.About_CheckFailed;
                EncoderText.Text = Strings.About_CheckFailed;
            }
        };
    }

    private static string EncoderLabel(VideoEncoder encoder) => encoder switch
    {
        VideoEncoder.Amf => Strings.About_EncoderAmf,
        VideoEncoder.Nvenc => Strings.About_EncoderNvenc,
        VideoEncoder.Qsv => Strings.About_EncoderQsv,
        VideoEncoder.MediaFoundation => Strings.About_EncoderMediaFoundation,
        VideoEncoder.X264 => Strings.About_EncoderX264,
        _ => encoder.ToString(),
    };

    private void OnLicense(object sender, RoutedEventArgs e)
    {
        try
        {
            // .md に関連付けが無い PC もあるので、メモ帳で開く。
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{NoticesPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppController.ShowError(Strings.About_LicensesFailed, ex);
        }
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => LogFolder.Open();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
