using System.Windows;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Views;

/// <summary>残っていた録画への答え。</summary>
public enum RecoveryChoice
{
    /// <summary>何もせず、次の起動でもう一度尋ねる（Esc・× も）。</summary>
    Later,
    OpenPreview,
    Delete,
}

/// <summary>残っていた録画をどうするかの問い。OS の MessageBox はボタンが Windows の言語になるので自前で出す。</summary>
public partial class RecoveryDialog : Window
{
    private RecoveryChoice _choice = RecoveryChoice.Later;

    private RecoveryDialog(string message)
    {
        InitializeComponent();
        (HeadingText.Text, BodyText.Text) = MessageText.SplitHeading(message);
    }

    public static RecoveryChoice Ask(Window owner, string message)
    {
        var dialog = new RecoveryDialog(message) { Owner = owner, Topmost = owner.Topmost };
        dialog.ShowDialog();
        return dialog._choice;
    }

    private void OnOpen(object sender, RoutedEventArgs e) => Choose(RecoveryChoice.OpenPreview);

    private void OnDelete(object sender, RoutedEventArgs e) => Choose(RecoveryChoice.Delete);

    private void OnLater(object sender, RoutedEventArgs e) => Choose(RecoveryChoice.Later);

    private void Choose(RecoveryChoice choice)
    {
        _choice = choice;
        Close();
    }
}
