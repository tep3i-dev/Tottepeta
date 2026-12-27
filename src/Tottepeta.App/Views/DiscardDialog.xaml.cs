using System.Windows;

namespace Tottepeta.App.Views;

/// <summary>録画を保存せずに閉じるかの問い。OS の MessageBox はボタンが Windows の言語になるので自前で出す。</summary>
public partial class DiscardDialog : Window
{
    private DiscardDialog() => InitializeComponent();

    /// <summary>破棄してよければ true。Esc・× は取り消し。</summary>
    public static bool Ask(Window owner) =>
        new DiscardDialog { Owner = owner, Topmost = owner.Topmost }.ShowDialog() == true;

    private void OnDiscard(object sender, RoutedEventArgs e) => DialogResult = true;
}
