using System.Runtime.InteropServices;

namespace M0.DpiOverlay;

// モニタ1台分の情報。座標は「仮想デスクトップ上の物理ピクセル」で統一する
// (実装プラン §5-4 の決定)。WPF の DIP は一切混ぜない。
internal sealed record MonitorDescription(
    IntPtr Handle,
    string DeviceName,
    bool IsPrimary,
    int Left,
    int Top,
    int Width,
    int Height,
    uint Dpi)
{
    public double ScaleFactor => Dpi / 96.0;

    public int Right => Left + Width;

    public int Bottom => Top + Height;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    public override string ToString() =>
        $"{DeviceName}{(IsPrimary ? " (primary)" : string.Empty)} " +
        $"rect=({Left},{Top})-({Right},{Bottom}) size={Width}x{Height} " +
        $"dpi={Dpi} scale={ScaleFactor * 100:0}%";
}

internal static class MonitorEnum
{
    public static List<MonitorDescription> GetMonitors()
    {
        var monitors = new List<MonitorDescription>();

        bool ok = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMonitor, _, _, _) =>
        {
            var info = new MONITORINFOEXW { cbSize = Marshal.SizeOf<MONITORINFOEXW>() };
            if (!GetMonitorInfoW(hMonitor, ref info))
            {
                throw new InvalidOperationException(
                    $"GetMonitorInfoW failed. Win32Error={Marshal.GetLastWin32Error()}");
            }

            // GetDpiForMonitor は PerMonitorV2 でなくても実際のDPIを返す(仮想化されない)。
            // WPF 側の PixelsPerDip とは別物なので、座標計算はこちらを基準にする。
            int hr = GetDpiForMonitor(hMonitor, MonitorDpiType.Effective, out uint dpiX, out _);
            if (hr != 0)
            {
                throw new InvalidOperationException($"GetDpiForMonitor failed. HRESULT=0x{hr:X8}");
            }

            var rect = info.rcMonitor;
            monitors.Add(new MonitorDescription(
                Handle: hMonitor,
                DeviceName: info.szDevice,
                IsPrimary: (info.dwFlags & MONITORINFOF_PRIMARY) != 0,
                Left: rect.left,
                Top: rect.top,
                Width: rect.right - rect.left,
                Height: rect.bottom - rect.top,
                Dpi: dpiX));

            return true;
        }, IntPtr.Zero);

        if (!ok)
        {
            throw new InvalidOperationException(
                $"EnumDisplayMonitors failed. Win32Error={Marshal.GetLastWin32Error()}");
        }

        return monitors;
    }

    public static (int X, int Y) GetCursorPosition()
    {
        if (!GetCursorPos(out POINT point))
        {
            throw new InvalidOperationException(
                $"GetCursorPos failed. Win32Error={Marshal.GetLastWin32Error()}");
        }

        return (point.x, point.y);
    }

    private const int MONITORINFOF_PRIMARY = 1;

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr lprcClip, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEXW
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private enum MonitorDpiType
    {
        Effective = 0,
        Angular = 1,
        Raw = 2,
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFOEXW lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("shcore.dll", PreserveSig = true)]
    private static extern int GetDpiForMonitor(IntPtr hMonitor, MonitorDpiType dpiType, out uint dpiX, out uint dpiY);
}
