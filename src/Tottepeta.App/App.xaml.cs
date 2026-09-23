using System.Windows;
using Tottepeta.App.Services;

namespace Tottepeta.App;

public partial class App : Application
{
    private AppServices? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _services = new AppServices();
        new AppController(_services, this).ShowLauncher();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 仕様§4：アプリ終了時に 24 時間以上前の中間ファイルを削除する。
        _services?.TempStore.CleanupExpired(DateTime.UtcNow);
        base.OnExit(e);
    }
}
