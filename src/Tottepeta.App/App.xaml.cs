using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Tottepeta.App.Services;
using Tottepeta.App.Views;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Localization;

namespace Tottepeta.App;

public partial class App : Application
{
    private AppServices? _services;
    private CrashGuard? _crashGuard;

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
            Log.Error("未処理の例外（アプリを終了します）。録画中の分は次の起動で復元できます", args.ExceptionObject as Exception);

        base.OnStartup(e);
        // 最初の窓（下の知らせを含む）より前に表示言語を決める。
        var settings = AppServices.LoadSettings();
        ApplyLanguage(settings.Language);
        Log.Info($"起動 {AppVersion.Display}（Windows {Environment.OSVersion.Version}）");
        _crashGuard = new CrashGuard(Path.Combine(localAppData, "Tottepeta"));
        _crashGuard.Begin();
        WarnIfOldWindows();
        try
        {
            _services = new AppServices(settings);
            var controller = new AppController(_services, this);
            controller.ShowLauncher();
            // 前回落ちて残った録画があれば、復元するか尋ねる。
            controller.OfferRecovery();
        }
        catch (Exception ex)
        {
            // 窓が 1 つも出ないまま残らないよう、知らせて終わる。
            Log.Error("起動に失敗", ex);
            ErrorDialog.Show(Strings.App_StartFailed);
            Shutdown(1);
        }
    }

    /// <summary>表示言語を切り替え、画面の書体もその言語に合わせる。</summary>
    public void ApplyLanguage(string? setting)
    {
        UiLanguage.Apply(setting);
        bool japanese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == UiLanguage.Japanese;
        Resources["UiFont"] = Resources[japanese ? "UiFontJapanese" : "UiFontEnglish"];
    }

    /// <summary>録画バーと赤枠を映像に映り込ませない仕組み（WDA_EXCLUDEFROMCAPTURE）は Windows 10 2004 から。それより前は知らせて続ける。</summary>
    private static void WarnIfOldWindows()
    {
        if (Environment.OSVersion.Version.Build >= MinimumWindowsBuild) return;
        MessageBox.Show(
            Strings.App_OldWindows,
            "Tottepeta", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>Windows 10 2004。</summary>
    private const int MinimumWindowsBuild = 19041;

    /// <summary>
    /// 画面の処理で受け止め損ねた例外。記録して知らせ、アプリは続ける（落とすと録画や編集中の内容が失われる）。
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("画面の処理で未処理の例外", e.Exception);
        e.Handled = true;
        ErrorDialog.Show(Strings.App_Unexpected);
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
        Log.Info("終了");
        _crashGuard?.End();
        base.OnExit(e);
    }
}
