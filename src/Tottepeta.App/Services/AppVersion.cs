using System.Reflection;

namespace Tottepeta.App.Services;

/// <summary>アプリの版。リリースでは CI が -p:Version で渡す（手元のビルドは Directory.Build.props の 0.0.0-dev）。</summary>
public static class AppVersion
{
    /// <summary>画面に出す版（例 0.1.0）。ビルド時に付くコミットの印（+以降）は除く。</summary>
    public static string Display { get; } = Read();

    private static string Read()
    {
        var version = typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        int plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }
}
