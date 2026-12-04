using System.Diagnostics;
using System.IO;
using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.Core.Export;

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
                    : $"{ffmpeg.VersionText}（{(ffmpeg.IsBundled ? "アプリに同梱" : "この PC に入っているもの")}）";
                FfmpegText.ToolTip = ffmpeg?.Path;
                // ffmpeg は同梱でも、GPU / Windows 標準のエンコーダはこの PC のものを使う。どこにあるかが分かるように書く。
                EncoderText.Text = ffmpeg is { CanExport: true, Encoder: { } encoder } ? EncoderLabel(encoder) : "この PC では書き出せません";
            }
            catch (Exception)
            {
                FfmpegText.Text = "確認できませんでした";
                EncoderText.Text = "確認できませんでした";
            }
        };
    }

    private static string EncoderLabel(VideoEncoder encoder) => encoder switch
    {
        VideoEncoder.Amf => "この PC の AMD GPU（AMF）",
        VideoEncoder.Nvenc => "この PC の NVIDIA GPU（NVENC）",
        VideoEncoder.Qsv => "この PC の Intel GPU（Quick Sync Video）",
        VideoEncoder.MediaFoundation => "この PC の Windows 標準エンコーダ（Media Foundation）",
        VideoEncoder.X264 => "libx264（ffmpeg に内蔵・CPU で処理）",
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
            AppController.ShowError("ライセンスの表記を開けませんでした。", ex);
        }
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => LogFolder.Open();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
