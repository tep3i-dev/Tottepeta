using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace M0.DpiOverlay;

// M0 スパイク: PerMonitorV2 + 物理ピクセル座標方針の検証。
// 実装プラン §4 M0 の最終項目
// 「PerMonitorV2 + 物理ピクセル座標方針(§5-4で決定)で、マルチモニタ・異なるDPI環境でも
//   選択範囲とキャプチャ結果がズレないことを最小UIで確認」に対応する。
//
// モード:
//   --info   DPI awareness とモニタ構成を出力するだけ (人手不要)
//   --auto   各モニタの中央に固定サイズの矩形を取り、切り出し結果を PNG 保存する (人手不要)
//   (既定)   暗転オーバーレイを出してドラッグ選択させ、選択範囲を切り出す (目視確認用)
internal static class Program
{
    private static MonitorDescription? _selectedMonitor;
    private static PixelRect _selectedRegion;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Console.WriteLine("=== M0 spike: PerMonitorV2 + physical pixel coordinates ===");
            PrintDpiAwareness();

            var monitors = MonitorEnum.GetMonitors();
            Console.WriteLine($"--- {monitors.Count} monitor(s) ---");
            foreach (var monitor in monitors)
            {
                Console.WriteLine($"  {monitor}");
            }

            bool mixedDpi = monitors.Select(m => m.Dpi).Distinct().Count() > 1;
            Console.WriteLine(mixedDpi
                ? "  => Mixed-DPI setup: this is the configuration the plan needs verified."
                : "  => All monitors share the same DPI. Mixed-DPI cannot be verified on this setup.");

            string mode = args.FirstOrDefault() ?? string.Empty;
            if (mode == "--info")
            {
                return 0;
            }

            Console.WriteLine("--- Capturing each monitor once (before showing any overlay) ---");
            var captures = MonitorCapture.CaptureAll(monitors);
            foreach (var capture in captures)
            {
                Console.WriteLine(
                    $"  {capture.Monitor.DeviceName}: frame {capture.Width}x{capture.Height} " +
                    $"(monitor rect says {capture.Monitor.Width}x{capture.Monitor.Height})");

                // ここが一致しないと、そもそも物理ピクセル前提が崩れている。
                if (capture.Width != capture.Monitor.Width || capture.Height != capture.Monitor.Height)
                {
                    Console.Error.WriteLine(
                        "  FAIL: WGC frame size differs from MONITORINFO.rcMonitor size. " +
                        "The coordinate space assumption is wrong.");
                    return 1;
                }
            }

            return mode switch
            {
                "--auto" => RunAuto(captures),
                "--overlay-check" => RunOverlayPlacementCheck(monitors),
                _ => RunInteractive(monitors, captures),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL: {ex}");
            return 1;
        }
    }

    // 人手なしで座標変換と切り出しを通す。各モニタ中央の 800x450 を取り出す。
    private static int RunAuto(List<CapturedMonitor> captures)
    {
        Console.WriteLine("--- --auto: cropping a fixed region from the center of each monitor ---");

        foreach (var capture in captures)
        {
            var monitor = capture.Monitor;
            const int regionWidth = 800;
            const int regionHeight = 450;

            var region = new PixelRect(
                monitor.Left + (monitor.Width - regionWidth) / 2,
                monitor.Top + (monitor.Height - regionHeight) / 2,
                regionWidth,
                regionHeight);

            string safeName = monitor.DeviceName.Replace("\\", string.Empty).Replace(".", string.Empty);
            string regionPath = Path.Combine(AppContext.BaseDirectory, $"auto-{safeName}-region.png");
            string markerPath = Path.Combine(AppContext.BaseDirectory, $"auto-{safeName}-marker.png");

            MonitorCapture.SaveRegionPng(capture, region, regionPath);
            MonitorCapture.SaveMonitorWithMarkerPng(capture, region, markerPath);

            Console.WriteLine($"  {monitor.DeviceName} dpi={monitor.Dpi}");
            Console.WriteLine($"    selection (virtual desktop, physical px): {region}");
            Console.WriteLine($"    monitor-relative crop offset: ({region.Left - monitor.Left},{region.Top - monitor.Top})");
            Console.WriteLine($"    region png : {regionPath}");
            Console.WriteLine($"    marker png : {markerPath}");
        }

        Console.WriteLine("=== --auto completed ===");
        return 0;
    }

    // 人手なしでオーバーレイの配置だけを検証する。
    // §5-4 の核心は「WPF の DIP ではなく SetWindowPos(物理ピクセル)で置く」ことなので、
    // 実際に表示したウィンドウの GetWindowRect がモニタの rcMonitor と一致するかを見る。
    // (このプロセス自身が PerMonitorV2 なので、GetWindowRect の値は仮想化されない)
    private static int RunOverlayPlacementCheck(List<MonitorDescription> monitors)
    {
        Console.WriteLine("--- --overlay-check: verifying overlay window placement ---");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var windows = new Dictionary<MonitorDescription, OverlayWindow>();
        bool allMatched = true;

        app.Startup += (_, _) =>
        {
            foreach (var monitor in monitors)
            {
                var window = new OverlayWindow(monitor, (_, _) => { }, app.Shutdown);
                windows.Add(monitor, window);
                window.Show();
            }

            // レイアウトと SetWindowPos が反映されたあとに測る
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(700),
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();

                foreach ((MonitorDescription monitor, OverlayWindow window) in windows)
                {
                    IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                    if (!GetWindowRect(handle, out RECT rect))
                    {
                        Console.Error.WriteLine($"  GetWindowRect failed for {monitor.DeviceName}.");
                        allMatched = false;
                        continue;
                    }

                    bool matched = rect.left == monitor.Left
                                   && rect.top == monitor.Top
                                   && rect.right == monitor.Right
                                   && rect.bottom == monitor.Bottom;
                    allMatched &= matched;

                    double pixelsPerDip = VisualTreeHelper.GetDpi(window).DpiScaleX;
                    Console.WriteLine($"  {monitor.DeviceName} dpi={monitor.Dpi}");
                    Console.WriteLine($"    monitor rcMonitor : ({monitor.Left},{monitor.Top})-({monitor.Right},{monitor.Bottom})");
                    Console.WriteLine($"    overlay GetWindowRect: ({rect.left},{rect.top})-({rect.right},{rect.bottom})");
                    Console.WriteLine($"    WPF PixelsPerDip     : {pixelsPerDip} (expected {monitor.ScaleFactor})");
                    Console.WriteLine($"    => {(matched ? "MATCH" : "MISMATCH")}");
                }

                app.Shutdown();
            };
            timer.Start();
        };

        app.Run();

        foreach (var window in windows.Values)
        {
            window.Close();
        }

        Console.WriteLine(allMatched
            ? "=== overlay placement OK: physical pixel coordinates survive mixed DPI ==="
            : "=== FAIL: overlay placement does not match the monitor rects ===");
        return allMatched ? 0 : 1;
    }

    private static int RunInteractive(
        List<MonitorDescription> monitors,
        List<CapturedMonitor> captures)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var windows = new List<OverlayWindow>();

        Console.WriteLine("--- Showing one overlay per monitor. Drag to select, Esc to cancel. ---");

        app.Startup += (_, _) =>
        {
            foreach (var monitor in monitors)
            {
                var window = new OverlayWindow(
                    monitor,
                    onSelected: (selectedMonitor, region) =>
                    {
                        _selectedMonitor = selectedMonitor;
                        _selectedRegion = region;
                        app.Shutdown();
                    },
                    onCancelled: () => app.Shutdown());

                windows.Add(window);
                window.Show();
            }
        };

        app.Run();

        foreach (var window in windows)
        {
            window.Close();
        }

        if (_selectedMonitor == null)
        {
            Console.WriteLine("Cancelled. No region selected.");
            return 0;
        }

        var capture = captures.Single(c => c.Monitor.Handle == _selectedMonitor.Handle);
        string regionPath = Path.Combine(AppContext.BaseDirectory, "selected-region.png");
        string markerPath = Path.Combine(AppContext.BaseDirectory, "selected-marker.png");

        MonitorCapture.SaveRegionPng(capture, _selectedRegion, regionPath);
        MonitorCapture.SaveMonitorWithMarkerPng(capture, _selectedRegion, markerPath);

        Console.WriteLine("--- Selection result ---");
        Console.WriteLine($"  monitor    : {_selectedMonitor}");
        Console.WriteLine($"  selection  : {_selectedRegion}  (virtual desktop, physical px)");
        Console.WriteLine($"  crop offset: ({_selectedRegion.Left - _selectedMonitor.Left}," +
                          $"{_selectedRegion.Top - _selectedMonitor.Top})  (monitor relative)");
        Console.WriteLine($"  region png : {regionPath}");
        Console.WriteLine($"  marker png : {markerPath}");
        Console.WriteLine();
        Console.WriteLine("Compare selected-region.png with what you dragged over.");
        Console.WriteLine("If the content is shifted or scaled, the DPI/coordinate policy is broken.");
        return 0;
    }

    private static void PrintDpiAwareness()
    {
        // 注意: DPI_AWARENESS enum に PerMonitorV2 の値は存在しない。
        // GetAwarenessFromDpiAwarenessContext は V2 のコンテキストに対しても
        // PER_MONITOR_AWARE(2) を返すため、これだけでは V1 と V2 を区別できない。
        // V2 かどうかは AreDpiAwarenessContextsEqual で既定コンテキストと比較して判定する。
        IntPtr context = GetThreadDpiAwarenessContext();

        string name;
        if (AreDpiAwarenessContextsEqual(context, DpiAwarenessContextPerMonitorAwareV2))
        {
            name = "PER_MONITOR_AWARE_V2";
        }
        else if (AreDpiAwarenessContextsEqual(context, DpiAwarenessContextPerMonitorAware))
        {
            name = "PER_MONITOR_AWARE (V1)";
        }
        else if (AreDpiAwarenessContextsEqual(context, DpiAwarenessContextSystemAware))
        {
            name = "SYSTEM_AWARE";
        }
        else if (AreDpiAwarenessContextsEqual(context, DpiAwarenessContextUnaware))
        {
            name = "UNAWARE";
        }
        else
        {
            name = $"other (DPI_AWARENESS={GetAwarenessFromDpiAwarenessContext(context)})";
        }

        Console.WriteLine($"DPI awareness of this process: {name}");
        if (name != "PER_MONITOR_AWARE_V2")
        {
            Console.Error.WriteLine(
                "  WARNING: expected PER_MONITOR_AWARE_V2 from app.manifest. " +
                "Coordinates will be virtualized by the OS.");
        }
    }

    private static readonly IntPtr DpiAwarenessContextUnaware = new(-1);
    private static readonly IntPtr DpiAwarenessContextSystemAware = new(-2);
    private static readonly IntPtr DpiAwarenessContextPerMonitorAware = new(-3);
    private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new(-4);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDpiAwarenessContext();

    [DllImport("user32.dll")]
    private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool AreDpiAwarenessContextsEqual(IntPtr dpiContextA, IntPtr dpiContextB);
}
