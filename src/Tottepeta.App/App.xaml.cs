using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Tottepeta.App.Services;
using Tottepeta.Core.Diagnostics;

namespace Tottepeta.App;

public partial class App : Application
{
    private AppServices? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Log.Initialize(Path.Combine(localAppData, "Tottepeta", "logs", "tottepeta.log"));
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("待たれずに失敗したタスク", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("未処理の例外（アプリを終了します）", args.ExceptionObject as Exception);

        base.OnStartup(e);
        try
        {
            _services = new AppServices();
            new AppController(_services, this).ShowLauncher();
        }
        catch (Exception ex)
        {
            // 窓が 1 つも出ないまま残らないよう、知らせて終わる。
            Log.Error("起動に失敗", ex);
            MessageBox.Show("Tottepeta を起動できませんでした。\n詳しい内容はログに記録しました：\n" + Log.FilePath,
                "Tottepeta", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>
    /// 画面の処理で受け止め損ねた例外。記録して知らせ、アプリは続ける（落とすと録画や編集中の内容が失われる）。
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("画面の処理で未処理の例外", e.Exception);
        e.Handled = true;
        MessageBox.Show(
            "予期しないエラーが起きました。操作をやり直してください。\n詳しい内容はログに記録しました：\n" + Log.FilePath,
            "Tottepeta", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 仕様§4：アプリ終了時に 24 時間以上前の中間ファイルを削除する。
        try
        {
            _services?.TempStore.CleanupExpired(DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            Log.Error("中間ファイルの削除に失敗", ex);
        }
        base.OnExit(e);
    }
}
