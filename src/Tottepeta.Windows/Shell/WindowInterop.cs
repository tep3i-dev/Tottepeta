using System.Runtime.InteropServices;
using Tottepeta.Core.Capture;
using Tottepeta.Windows.Interop;

namespace Tottepeta.Windows.Shell;

/// <summary>UI 層（WPF）から使う Win32 操作。App 側に P/Invoke を置かないためのファサード。</summary>
public static class WindowInterop
{
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_NOREPEAT = 0x4000;
    public const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);

    /// <summary>物理ピクセルの矩形へウィンドウを配置する（モニタごとに DPI が違っても正確に合わせるため）。</summary>
    public static void MoveTo(nint hwnd, PixelRect rect) =>
        SetWindowPos(hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, SWP_NOZORDER | SWP_NOACTIVATE);

    /// <summary>マウス操作を透過させ、Alt+Tab にも出さない（赤枠表示用）。</summary>
    public static void MakeClickThrough(nint hwnd)
    {
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, (nint)(ex | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW));
    }

    /// <summary>自分のウィンドウを録画に映り込ませない。</summary>
    public static bool ExcludeFromCapture(nint hwnd) => Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE);

    /// <summary>
    /// Ctrl+Shift+Alt+&lt;key&gt; のグローバルホットキー。ほかのアプリが使用中なら false。
    /// Ctrl+Shift+&lt;key&gt; は「名前を付けて保存」やコマンドパレットと重なり、録画中にそのアプリで使えなくなるため Alt も足す。
    /// </summary>
    public static bool RegisterCtrlShiftAltHotKey(nint hwnd, int id, char key) =>
        RegisterHotKey(hwnd, id, MOD_CONTROL | MOD_SHIFT | MOD_ALT | MOD_NOREPEAT, char.ToUpperInvariant(key));

    public static void UnregisterHotKeyId(nint hwnd, int id) => UnregisterHotKey(hwnd, id);

    public static void BringToFront(nint hwnd) => SetForegroundWindow(hwnd);

    public static PixelPoint CursorPosition() =>
        Native.GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : default;
}

/// <summary>DWM のライブサムネイル（ウィンドウ選択画面用）。ソースを描画し直すコストがかからない。</summary>
public sealed class DwmThumbnail : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DWM_THUMBNAIL_PROPERTIES
    {
        public uint dwFlags;
        public Native.RECT rcDestination;
        public Native.RECT rcSource;
        public byte opacity;
        public int fVisible;
        public int fSourceClientAreaOnly;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx, cy; }

    private const uint DWM_TNP_RECTDESTINATION = 0x1;
    private const uint DWM_TNP_OPACITY = 0x4;
    private const uint DWM_TNP_VISIBLE = 0x8;
    private const uint DWM_TNP_SOURCECLIENTAREAONLY = 0x10;

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(nint dest, nint src, out nint thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(nint thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(nint thumb, ref DWM_THUMBNAIL_PROPERTIES props);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(nint thumb, out SIZE size);

    private nint _handle;

    private DwmThumbnail(nint handle) => _handle = handle;

    public static DwmThumbnail? TryCreate(nint destinationHwnd, nint sourceHwnd) =>
        DwmRegisterThumbnail(destinationHwnd, sourceHwnd, out nint h) == 0 ? new DwmThumbnail(h) : null;

    /// <summary>
    /// 宛先ウィンドウのクライアント座標（物理ピクセル）の枠内に、縦横比を保って中央配置する。
    /// </summary>
    public void Place(PixelRect frame)
    {
        if (_handle == 0) return;
        var dest = frame;
        if (DwmQueryThumbnailSourceSize(_handle, out var src) == 0 && src.cx > 0 && src.cy > 0)
        {
            double scale = Math.Min(frame.Width / (double)src.cx, frame.Height / (double)src.cy);
            int w = (int)(src.cx * scale), h = (int)(src.cy * scale);
            dest = new PixelRect(frame.X + (frame.Width - w) / 2, frame.Y + (frame.Height - h) / 2, w, h);
        }

        var props = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_OPACITY | DWM_TNP_VISIBLE | DWM_TNP_SOURCECLIENTAREAONLY,
            rcDestination = new Native.RECT { Left = dest.X, Top = dest.Y, Right = dest.Right, Bottom = dest.Bottom },
            opacity = 255,
            fVisible = 1,
            fSourceClientAreaOnly = 0,
        };
        DwmUpdateThumbnailProperties(_handle, ref props);
    }

    public void Dispose()
    {
        if (_handle != 0) DwmUnregisterThumbnail(_handle);
        _handle = 0;
    }
}
