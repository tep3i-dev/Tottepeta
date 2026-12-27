using System.Diagnostics;
using System.IO;
using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Views;

public partial class CompletionWindow : Window
{
    private readonly AppServices _services;
    private readonly string _path;

    public CompletionWindow(AppServices services, string path)
    {
        _services = services;
        _path = path;
        InitializeComponent();

        FileNameText.Text = Path.GetFileName(path);
        FileNameText.ToolTip = path;
        SizeText.Text = FileSizeText.Format(new FileInfo(path).Length);
        FolderText.Text = Path.GetDirectoryName(path);
        FolderText.ToolTip = FolderText.Text;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            _services.Clipboard.CopyFile(_path);
            CopyLabel.Text = Strings.Completion_Copied;
        }
        catch (Exception ex)
        {
            AppController.ShowError(Strings.Completion_CopyFailed, ex);
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        // 保存したファイルを選択した状態でエクスプローラを開く。
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_path}\"") { UseShellExecute = true });
    }

    /// <summary>「アプリ終了」で閉じた。それ以外の閉じ方はランチャー（ホーム）へ戻る。</summary>
    public bool ExitRequested { get; private set; }

    private void OnBackToHome(object sender, RoutedEventArgs e) => Close();

    private void OnExit(object sender, RoutedEventArgs e)
    {
        ExitRequested = true;
        Close();
    }
}
