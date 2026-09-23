using System.Diagnostics;
using System.IO;
using System.Windows;
using Tottepeta.App.Services;
using Tottepeta.Core.Export;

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
            CopyLabel.Text = "コピーしました";
        }
        catch (Exception ex)
        {
            AppController.ShowError("クリップボードにコピーできませんでした。", ex);
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        // 保存したファイルを選択した状態でエクスプローラを開く。
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_path}\"") { UseShellExecute = true });
    }

    /// <summary>「閉じる」で閉じた（アプリを終了する）。それ以外の閉じ方はランチャーへ戻る。</summary>
    public bool ExitRequested { get; private set; }

    private void OnNewRecording(object sender, RoutedEventArgs e) => Close();

    private void OnExit(object sender, RoutedEventArgs e)
    {
        ExitRequested = true;
        Close();
    }
}
