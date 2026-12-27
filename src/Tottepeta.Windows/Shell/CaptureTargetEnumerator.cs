using System.Runtime.InteropServices;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Localization;
using Tottepeta.Windows.Interop;

namespace Tottepeta.Windows.Shell;

/// <summary>録画対象として選べるモニタとウィンドウを列挙する。</summary>
public static class CaptureTargetEnumerator
{
    public static IReadOnlyList<CaptureTarget.Monitor> Monitors()
    {
        var list = new List<(CaptureTarget.Monitor Monitor, bool Primary)>();
        Native.EnumDisplayMonitors(0, 0, (nint h, nint _, ref Native.RECT _, nint _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfoW(h, ref info))
            {
                var r = info.rcMonitor;
                bool primary = (info.dwFlags & Native.MONITORINFOF_PRIMARY) != 0;
                list.Add((new CaptureTarget.Monitor(h, new PixelRect(r.Left, r.Top, r.Width, r.Height), info.szDevice), primary));
            }
            return true;
        }, 0);

        // プライマリを先頭に、残りは左から順に。表示名は「ディスプレイ 1」形式。
        return list
            .OrderByDescending(m => m.Primary)
            .ThenBy(m => m.Monitor.Bounds.X)
            .ThenBy(m => m.Monitor.Bounds.Y)
            .Select((m, i) => m.Monitor with { Name = Strings.Format(Strings.Picker_DisplayName, i + 1) })
            .ToList();
    }

    /// <summary>仮想デスクトップ座標の点を含むモニタ。</summary>
    public static CaptureTarget.Monitor MonitorAt(PixelPoint point)
    {
        var monitors = Monitors();
        return monitors.FirstOrDefault(m => m.Bounds.Contains(point)) ?? monitors[0];
    }

    /// <summary>録画対象があるモニタの拡大率（100% = 1.0）。取れなければ 1.0。</summary>
    public static double DisplayScale(CaptureTarget target)
    {
        nint monitor = target switch
        {
            CaptureTarget.Monitor m => m.Handle,
            CaptureTarget.Region r => r.MonitorHandle,
            CaptureTarget.Window w => Native.MonitorFromWindow(w.Handle, Native.MONITOR_DEFAULTTONEAREST),
            _ => 0,
        };
        return monitor != 0 && Native.GetDpiForMonitor(monitor, Native.MDT_EFFECTIVE_DPI, out uint dpi, out _) == 0 && dpi > 0
            ? dpi / 96.0
            : 1.0;
    }

    /// <summary>Alt+Tab に出るのと同等のトップレベルウィンドウ。自プロセスのウィンドウは除く。</summary>
    public static IReadOnlyList<CaptureTarget.Window> Windows()
    {
        uint self = (uint)Environment.ProcessId;
        nint shell = Native.GetShellWindow();
        var list = new List<CaptureTarget.Window>();

        Native.EnumWindows((hwnd, _) =>
        {
            if (hwnd == shell || !IsCapturable(hwnd)) return true;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == self) return true;

            string title = Native.GetWindowText(hwnd);
            if (title.Length > 0) list.Add(new CaptureTarget.Window(hwnd, title));
            return true;
        }, 0);
        return list;
    }

    private static bool IsCapturable(nint hwnd)
    {
        if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return false;

        long exStyle = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
        long style = Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE);
        if ((exStyle & Native.WS_EX_TOOLWINDOW) != 0) return false;
        if ((style & Native.WS_DISABLED) != 0) return false;

        // 所有されたポップアップではなくルートのウィンドウだけ。
        if (Native.GetWindow(hwnd, Native.GW_OWNER) != 0) return false;

        // 仮想デスクトップの別画面や UWP の待機ウィンドウは cloaked。
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT rect, Marshal.SizeOf<Native.RECT>()) == 0
            && (rect.Width < 32 || rect.Height < 32)) return false;

        string cls = Native.GetClassName(hwnd);
        return cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    public static bool IsAlive(nint hwnd) => Native.IsWindow(hwnd);

    /// <summary>録画中の UI（オーバーレイ・赤枠）を録画に映り込ませない。Windows 10 2004 以降。</summary>
    public static bool ExcludeFromCapture(nint hwnd) => Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE);

    /// <summary>ウィンドウの画面上の矩形（影を除く）。</summary>
    public static PixelRect? WindowBounds(nint hwnd)
    {
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT r, Marshal.SizeOf<Native.RECT>()) != 0) return null;
        return new PixelRect(r.Left, r.Top, r.Width, r.Height);
    }

    public static void EnablePerMonitorDpiAwareness() => Native.SetProcessDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
}
