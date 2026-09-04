using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using M0.CaptureConsole;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;

namespace M0.DpiOverlay;

// モニタ1枚分のキャプチャ結果。BGRA そのまま、行間の詰めも済んだ状態で持つ。
internal sealed record CapturedMonitor(MonitorDescription Monitor, int Width, int Height, byte[] Bgra)
{
    public int Stride => Width * 4;
}

// WGC で各モニタを1フレームずつ取得する。
// オーバーレイを表示する「前」に取っておくことで、暗転オーバーレイ自身が
// キャプチャに写り込む問題と、ウィンドウが消えるまでの待ち時間の問題を両方回避する。
// (座標変換の正しさを見るという検証目的には、選択直前の画面が写っていれば十分)
internal static class MonitorCapture
{
    public static List<CapturedMonitor> CaptureAll(IReadOnlyList<MonitorDescription> monitors)
    {
        var results = new List<CapturedMonitor>();

        ID3D11Device device = CreateD3D11Device();
        try
        {
            using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
            var winrtDevice = CaptureInterop.CreateDirect3DDeviceFromDXGIDevice(dxgiDevice.NativePointer);

            foreach (var monitor in monitors)
            {
                results.Add(CaptureOne(device, winrtDevice, monitor));
            }
        }
        finally
        {
            device.Dispose();
        }

        return results;
    }

    private static CapturedMonitor CaptureOne(
        ID3D11Device device,
        Windows.Graphics.DirectX.Direct3D11.IDirect3DDevice winrtDevice,
        MonitorDescription monitor)
    {
        var item = CaptureInterop.CreateItemForMonitor(monitor.Handle);

        // M0-1 の知見: DispatcherQueue のあるスレッドでも、Create ではなく
        // CreateFreeThreaded の方が確実に FrameArrived が発火する。
        // (このスパイクは WPF 起動前のメインスレッドから呼ばれる)
        using var framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            winrtDevice,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            2,
            item.Size);
        using var session = framePool.CreateCaptureSession(item);

        var frameEvent = new ManualResetEventSlim(false);
        Direct3D11CaptureFrame? frame = null;
        object gate = new();

        framePool.FrameArrived += (pool, _) =>
        {
            lock (gate)
            {
                if (frame != null)
                {
                    return;
                }

                frame = pool.TryGetNextFrame();
                frameEvent.Set();
            }
        };

        session.StartCapture();
        if (!frameEvent.Wait(TimeSpan.FromSeconds(5)) || frame == null)
        {
            throw new TimeoutException($"No frame arrived for {monitor.DeviceName} within 5s.");
        }

        try
        {
            int width = frame.ContentSize.Width;
            int height = frame.ContentSize.Height;
            byte[] bgra = ReadBackBgra(device, frame, width, height);
            return new CapturedMonitor(monitor, width, height, bgra);
        }
        finally
        {
            frame.Dispose();
        }
    }

    private static byte[] ReadBackBgra(ID3D11Device device, Direct3D11CaptureFrame frame, int width, int height)
    {
        // M0-2 の知見: ImmediateContext はデバイス所有の共有インスタンスなので Dispose しない。
        var context = device.ImmediateContext;

        // M0-2 の知見: ComObject(IntPtr) は参照を引き取る(adopt)ので、
        // ここで別途 Marshal.Release を呼んではいけない。
        var texture2DIid = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C"); // ID3D11Texture2D
        using var sourceTexture = new ID3D11Texture2D(
            CaptureInterop.GetNativeInterfaceFromSurface(frame.Surface, texture2DIid));

        var stagingDesc = sourceTexture.Description;
        stagingDesc.Usage = ResourceUsage.Staging;
        stagingDesc.BindFlags = BindFlags.None;
        stagingDesc.CPUAccessFlags = CpuAccessFlags.Read;
        stagingDesc.MiscFlags = ResourceOptionFlags.None;

        using var staging = device.CreateTexture2D(stagingDesc);
        context.CopyResource(staging, sourceTexture);

        var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            var buffer = new byte[width * height * 4];
            unsafe
            {
                var row = (byte*)mapped.DataPointer;
                for (int y = 0; y < height; y++)
                {
                    new ReadOnlySpan<byte>(row, width * 4).CopyTo(buffer.AsSpan(y * width * 4, width * 4));
                    row += mapped.RowPitch;
                }
            }

            return buffer;
        }
        finally
        {
            context.Unmap(staging, 0);
        }
    }

    // 選択範囲(仮想デスクトップ物理ピクセル)を、そのモニタのキャプチャから切り出して PNG 保存する。
    public static void SaveRegionPng(CapturedMonitor captured, PixelRect region, string path)
    {
        int offsetX = region.Left - captured.Monitor.Left;
        int offsetY = region.Top - captured.Monitor.Top;

        var source = BitmapSource.Create(
            captured.Width,
            captured.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            captured.Bgra,
            captured.Stride);

        var cropped = new CroppedBitmap(
            source,
            new System.Windows.Int32Rect(offsetX, offsetY, region.Width, region.Height));

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(cropped));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    // モニタ全景に選択枠を赤で描き込んだ PNG。ズレていれば一目で分かる。
    public static void SaveMonitorWithMarkerPng(CapturedMonitor captured, PixelRect region, string path)
    {
        var source = BitmapSource.Create(
            captured.Width,
            captured.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            captured.Bgra,
            captured.Stride);

        int offsetX = region.Left - captured.Monitor.Left;
        int offsetY = region.Top - captured.Monitor.Top;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(source, new System.Windows.Rect(0, 0, captured.Width, captured.Height));
            dc.DrawRectangle(
                null,
                new Pen(Brushes.Red, 4),
                new System.Windows.Rect(offsetX, offsetY, region.Width, region.Height));
        }

        var target = new RenderTargetBitmap(captured.Width, captured.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static ID3D11Device CreateD3D11Device()
    {
        var featureLevels = new[]
        {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
            FeatureLevel.Level_10_1,
            FeatureLevel.Level_10_0,
        };

        D3D11.D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            featureLevels,
            out ID3D11Device? device).CheckError();

        return device ?? throw new InvalidOperationException(
            "D3D11CreateDevice returned a null device despite a success HRESULT.");
    }
}
