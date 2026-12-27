using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Views;

/// <summary>エラーの知らせ（見出し・本文・ログを開く・OK）。メッセージの最初の文を見出しに、残りを本文にする。</summary>
public partial class ErrorDialog : Window
{
    public ErrorDialog(string message)
    {
        InitializeComponent();
        var (heading, body) = MessageText.SplitHeading(message);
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

    private void OnOpenLog(object sender, RoutedEventArgs e) => LogFolder.Open();

    private void OnOk(object sender, RoutedEventArgs e) => Close();
}
