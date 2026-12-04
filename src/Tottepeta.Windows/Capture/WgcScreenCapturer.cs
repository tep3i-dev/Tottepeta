using Tottepeta.Core.Capture;
using Tottepeta.Windows.Interop;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Foundation.Metadata;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Tottepeta.Windows.Capture;

/// <summary>
/// Windows.Graphics.Capture によるキャプチャ。ウィンドウ / モニタを単一 API で扱い、範囲はモニタキャプチャを切り出す。
/// フレームは GPU → ステージングテクスチャ → CPU の順に読み戻して通知する。
/// </summary>
public sealed class WgcScreenCapturer : IScreenCapturer
{
    private const DirectXPixelFormat PixelFormat = DirectXPixelFormat.B8G8R8A8UIntNormalized;

    private readonly object _gate = new();
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private IDirect3DDevice? _winrtDevice;

    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private SizeInt32 _poolSize;
    private ID3D11Texture2D? _staging;
    private (int W, int H) _stagingSize;

    private CaptureTarget? _target;
    private CapturedFrameHandler? _onFrame;
    private bool _running;

    public event EventHandler? TargetLost;

    public event EventHandler<Exception>? Failed;

    private bool _failed;

    public static bool IsSupported => GraphicsCaptureSession.IsSupported();

    public PixelSize Start(CaptureTarget target, CapturedFrameHandler onFrame)
    {
        lock (_gate)
        {
            if (_running) throw new InvalidOperationException("Capture already running.");
            _failed = false;

            _device ??= Direct3DInterop.CreateD3DDevice();
            _context ??= _device.ImmediateContext;
            _winrtDevice ??= Direct3DInterop.CreateWinRTDevice(_device);

            _item = target switch
            {
                CaptureTarget.Window w => Direct3DInterop.CreateItemForWindow(w.Handle),
                CaptureTarget.Monitor m => Direct3DInterop.CreateItemForMonitor(m.Handle),
                CaptureTarget.Region r => Direct3DInterop.CreateItemForMonitor(r.MonitorHandle),
                _ => throw new ArgumentOutOfRangeException(nameof(target)),
            };
            _item.Closed += OnItemClosed;

            _target = target;
            _onFrame = onFrame;
            _poolSize = _item.Size;
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winrtDevice, PixelFormat, 2, _poolSize);
            _pool.FrameArrived += OnFrameArrived;
            _session = _pool.CreateCaptureSession(_item);
            ConfigureSession(_session);
            _running = true;
            _session.StartCapture();

            return target is CaptureTarget.Region region
                ? region.Bounds.Size
                : new PixelSize(_poolSize.Width, _poolSize.Height);
        }
    }

    private static void ConfigureSession(GraphicsCaptureSession session)
    {
        const string sessionType = "Windows.Graphics.Capture.GraphicsCaptureSession";
        // カーソルは映像に焼き込まない。含めるかどうかは書き出し時に選び、軌跡から合成する。
        // Windows 10 2004（19041）以降のみ。バージョン判定はコード解析（CA1416）が理解できる形で書く。
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            session.IsCursorCaptureEnabled = false;
        // 黄色いキャプチャ枠は出さない（録画範囲の明示は自前の赤枠で行う）。Windows 11 以降のみ。
        if (ApiInformation.IsPropertyPresent(sessionType, nameof(GraphicsCaptureSession.IsBorderRequired)))
        {
            try { session.IsBorderRequired = false; }
            catch (UnauthorizedAccessException) { /* 許可されない環境では枠が出るだけ */ }
        }
    }

    private void OnItemClosed(GraphicsCaptureItem sender, object args)
    {
        try
        {
            TargetLost?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            // WinRT のスレッドへ例外を返すとプロセスごと落ちることがある。
            ReportFailure(ex);
        }
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        try
        {
            ReadFrame(sender);
        }
        catch (Exception ex)
        {
            // GPU のリセット・ドライバのエラーなど。受け取りのスレッドの例外はプロセスごと落とすので、止めてもらう。
            ReportFailure(ex);
        }
    }

    private void ReportFailure(Exception ex)
    {
        lock (_gate)
        {
            if (_failed) return;
            _failed = true;
            _running = false;
        }
        Failed?.Invoke(this, ex);
    }

    private void ReadFrame(Direct3D11CaptureFramePool sender)
    {
        lock (_gate)
        {
            if (!_running || _pool is null || _context is null || _device is null || _target is null) return;

            using var frame = sender.TryGetNextFrame();
            if (frame is null) return;

            var contentSize = frame.ContentSize;
            if (contentSize.Width != _poolSize.Width || contentSize.Height != _poolSize.Height)
            {
                // ウィンドウのリサイズ。次フレームから新しいサイズで受け取る。
                _poolSize = contentSize;
                _pool.Recreate(_winrtDevice, PixelFormat, 2, _poolSize);
            }

            using var texture = Direct3DInterop.GetTexture(frame.Surface);
            var desc = texture.Description;
            int texW = (int)desc.Width, texH = (int)desc.Height;

            PixelRect source;
            PixelPoint origin;
            switch (_target)
            {
                case CaptureTarget.Region r:
                    source = new PixelRect(r.Bounds.X - r.MonitorBounds.X, r.Bounds.Y - r.MonitorBounds.Y, r.Bounds.Width, r.Bounds.Height)
                        .Intersect(new PixelRect(0, 0, texW, texH));
                    origin = r.Bounds.Origin;
                    break;
                case CaptureTarget.Monitor m:
                    source = new PixelRect(0, 0, Math.Min(texW, contentSize.Width), Math.Min(texH, contentSize.Height));
                    origin = m.Bounds.Origin;
                    break;
                case CaptureTarget.Window w:
                    source = new PixelRect(0, 0, Math.Min(texW, contentSize.Width), Math.Min(texH, contentSize.Height));
                    origin = WindowOrigin(w.Handle);
                    break;
                default:
                    return;
            }
            if (source.Width <= 0 || source.Height <= 0) return;

            var staging = EnsureStaging(source.Width, source.Height);
            _context.CopySubresourceRegion(staging, 0, 0, 0, 0, texture, 0,
                new Box(source.X, source.Y, 0, source.Right, source.Bottom, 1));

            var mapped = _context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                unsafe
                {
                    int stride = (int)mapped.RowPitch;
                    var span = new ReadOnlySpan<byte>((void*)mapped.DataPointer, stride * (source.Height - 1) + source.Width * 4);
                    _onFrame?.Invoke(new CapturedFrame(span, source.Width, source.Height, stride, origin));
                }
            }
            finally
            {
                _context.Unmap(staging, 0);
            }
        }
    }

    private static PixelPoint WindowOrigin(nint hwnd)
    {
        // WGC のウィンドウキャプチャは影を除いた拡張フレーム境界を写す。
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT rect, System.Runtime.InteropServices.Marshal.SizeOf<Native.RECT>()) == 0)
            return new PixelPoint(rect.Left, rect.Top);
        return default;
    }

    private ID3D11Texture2D EnsureStaging(int width, int height)
    {
        if (_staging is not null && _stagingSize == (width, height)) return _staging;

        _staging?.Dispose();
        _staging = _device!.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
        });
        _stagingSize = (width, height);
        return _staging;
    }

    public void Stop()
    {
        lock (_gate)
        {
            _running = false;
            if (_item is not null) _item.Closed -= OnItemClosed;
            if (_pool is not null) _pool.FrameArrived -= OnFrameArrived;
            _session?.Dispose();
            _pool?.Dispose();
            _session = null;
            _pool = null;
            _item = null;
            _onFrame = null;
            _target = null;
        }
    }

    public void Dispose()
    {
        Stop();
        lock (_gate)
        {
            _staging?.Dispose();
            _staging = null;
            (_winrtDevice as IDisposable)?.Dispose();
            _winrtDevice = null;
            _context?.Dispose();
            _context = null;
            _device?.Dispose();
            _device = null;
        }
    }
}
