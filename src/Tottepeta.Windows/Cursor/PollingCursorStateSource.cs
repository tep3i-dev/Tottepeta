using System.Diagnostics;
using System.Runtime.InteropServices;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;
using Tottepeta.Windows.Interop;

namespace Tottepeta.Windows.Cursor;

/// <summary>
/// GetCursorPos + GetAsyncKeyState を 60Hz でポーリングする。
/// ローレベルフック（WH_MOUSE_LL）は使わない：ウイルス対策ソフトの誤検知要因になり、導入できなくなるため（仕様§6）。
/// カーソルの形状は HCURSOR が変わったときだけ取り込み、ハンドルごとにキャッシュする。
/// </summary>
public sealed class PollingCursorStateSource : ICursorStateSource, IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1.0 / 60);

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();
    private readonly List<ClickEvent> _clicks = [];
    private PixelPoint _position;
    private bool _visible;
    private CursorShape? _shape;
    private readonly Dictionary<nint, CursorShape?> _shapes = [];
    private nint _lastCursor;
    private Thread? _thread;
    private volatile bool _running;

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Tottepeta.CursorPoll" };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join();
        _thread = null;
    }

    public CursorSnapshot Snapshot()
    {
        var now = _clock.Elapsed;
        lock (_gate)
        {
            _clicks.RemoveAll(c => now - c.At >= CursorOverlayRenderer.RippleDuration);
            return new CursorSnapshot(_position, _visible, _clicks.ToArray(), now, _shape);
        }
    }

    private void Loop()
    {
        Native.timeBeginPeriod(1);
        try
        {
            bool wasDown = false;
            var next = _clock.Elapsed;
            while (_running)
            {
                Sample(ref wasDown);
                next += Interval;
                var wait = next - _clock.Elapsed;
                if (wait > TimeSpan.Zero) Thread.Sleep(wait);
                else next = _clock.Elapsed; // 遅れは取り戻さない
            }
        }
        finally
        {
            Native.timeEndPeriod(1);
        }
    }

    private void Sample(ref bool wasDown)
    {
        var info = new Native.CURSORINFO { cbSize = Marshal.SizeOf<Native.CURSORINFO>() };
        bool ok = Native.GetCursorInfo(ref info);
        var pos = ok ? new PixelPoint(info.ptScreenPos.X, info.ptScreenPos.Y) : default;
        bool visible = ok && (info.flags & Native.CURSOR_SHOWING) != 0;

        CursorShape? shape = _shape;
        if (ok && info.hCursor != _lastCursor)
        {
            _lastCursor = info.hCursor;
            if (!_shapes.TryGetValue(info.hCursor, out shape))
            {
                shape = CursorShapeCapture.Capture(info.hCursor, _shapes.Count + 1);
                _shapes[info.hCursor] = shape;
            }
        }

        bool down = IsDown(Native.VK_LBUTTON) || IsDown(Native.VK_RBUTTON) || IsDown(Native.VK_MBUTTON);
        lock (_gate)
        {
            _position = pos;
            _visible = visible;
            _shape = shape;
            if (down && !wasDown) _clicks.Add(new ClickEvent(pos, _clock.Elapsed));
        }
        wasDown = down;
    }

    private static bool IsDown(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose() => Stop();
}
