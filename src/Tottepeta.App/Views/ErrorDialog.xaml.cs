using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.Core.Diagnostics;

namespace Tottepeta.App.Views;

/// <summary>エラーの知らせ（見出し・本文・ログを開く・OK）。メッセージの最初の文を見出しに、残りを本文にする。</summary>
public partial class ErrorDialog : Window
{
    public ErrorDialog(string message)
    {
        InitializeComponent();
        var (heading, body) = Split(message);
        HeadingText.Text = heading;
        BodyText.Text = body;
        BodyText.Visibility = body.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        LogButton.Visibility = Log.FilePath is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>今いちばん手前にあるアプリの窓の上に出す（無ければ画面の中央）。</summary>
    public static void Show(string message)
    {
        var dialog = new ErrorDialog(message);
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w != dialog)
            ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w != dialog && w.ShowInTaskbar);
        if (owner is not null) dialog.Owner = owner;
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.Topmost = owner?.Topmost ?? true;
        dialog.ShowDialog();
    }

    /// <summary>最初の改行か句点までを見出しに（句点は外す）、残りを本文にする。</summary>
    internal static (string Heading, string Body) Split(string message)
    {
        string text = message.Trim();
        int newline = text.IndexOf('\n');
        int period = text.IndexOf('。');
        int cut = (newline, period) switch
        {
            (< 0, < 0) => text.Length,
            (< 0, _) => period + 1,
            (_, < 0) => newline,
            _ => Math.Min(newline, period + 1),
        };
        string heading = text[..cut].Trim().TrimEnd('。');
        string body = text[cut..].Trim();
        return (heading, body);
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => LogFolder.Open();

    private void OnOk(object sender, RoutedEventArgs e) => Close();
}
