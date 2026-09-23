using Vortice.MediaFoundation;

namespace Tottepeta.Windows.Encoding;

/// <summary>MFStartup をプロセスで一度だけ呼ぶ。MFShutdown はプロセス終了に任せる。</summary>
internal static class MediaFoundationRuntime
{
    private static readonly Lazy<bool> Started = new(() =>
    {
        MediaFactory.MFStartup(false).CheckError();
        return true;
    });

    public static void EnsureStarted() => _ = Started.Value;
}
