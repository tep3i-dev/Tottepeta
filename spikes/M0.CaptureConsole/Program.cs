using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace M0.CaptureConsole;

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    private const uint MONITOR_DEFAULTTOPRIMARY = 1;

    private static int Main()
    {
        Console.WriteLine("=== M0 spike: Windows.Graphics.Capture (unpackaged, no MSIX) ===");

        var monitor = MonitorFromWindow(GetDesktopWindow(), MONITOR_DEFAULTTOPRIMARY);
        Console.WriteLine($"Primary monitor handle: 0x{monitor:X}");

        ID3D11Device d3dDevice = CreateD3D11Device();
        using var dxgiDevice = d3dDevice.QueryInterface<IDXGIDevice>();
        var winrtDevice = CaptureInterop.CreateDirect3DDeviceFromDXGIDevice(dxgiDevice.NativePointer);

        var item = CaptureInterop.CreateItemForMonitor(monitor);
        Console.WriteLine($"GraphicsCaptureItem created: {item.DisplayName}, size={item.Size.Width}x{item.Size.Height}");

        // Create() はメッセージポンプ(DispatcherQueue)を要求し、コンソールアプリでは
        // FrameArrived が発火しない。コンソール/バックグラウンドスレッドから使う場合は
        // CreateFreeThreaded を使う。
        using var framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            winrtDevice,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            2,
            item.Size);

        using var session = framePool.CreateCaptureSession(item);

        var frameEvent = new ManualResetEventSlim(false);
        Direct3D11CaptureFrame? capturedFrame = null;
        object gate = new();

        framePool.FrameArrived += (pool, _) =>
        {
            lock (gate)
            {
                if (capturedFrame != null)
                {
                    return;
                }
                capturedFrame = pool.TryGetNextFrame();
                frameEvent.Set();
            }
        };

        Console.WriteLine("Starting capture, waiting for first frame (5s timeout)...");
        session.StartCapture();

        if (!frameEvent.Wait(TimeSpan.FromSeconds(5)) || capturedFrame == null)
        {
            Console.Error.WriteLine("FAIL: no frame arrived within timeout.");
            return 1;
        }

        Console.WriteLine($"Frame received: {capturedFrame.ContentSize.Width}x{capturedFrame.ContentSize.Height}");

        var outputPath = Path.Combine(AppContext.BaseDirectory, "capture-m0.ppm");
        SaveFrameAsPpm(d3dDevice, capturedFrame, outputPath);
        Console.WriteLine($"OK: frame saved to {outputPath}");

        capturedFrame.Dispose();
        session.Dispose();
        d3dDevice.Dispose();

        Console.WriteLine("=== M0 capture spike PASSED ===");
        return 0;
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

        var result = D3D11.D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            featureLevels,
            out ID3D11Device? device);

        result.CheckError();
        return device ?? throw new InvalidOperationException("D3D11CreateDevice returned a null device despite a success HRESULT.");
    }

    private static void SaveFrameAsPpm(ID3D11Device device, Direct3D11CaptureFrame frame, string path)
    {
        using var context = device.ImmediateContext;

        var texture2DIid = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C"); // ID3D11Texture2D
        var texturePointer = CaptureInterop.GetNativeInterfaceFromSurface(frame.Surface, texture2DIid);
        using var sourceTexture = new ID3D11Texture2D(texturePointer);
        Marshal.Release(texturePointer);

        var desc = sourceTexture.Description;
        var stagingDesc = desc;
        stagingDesc.Usage = ResourceUsage.Staging;
        stagingDesc.BindFlags = BindFlags.None;
        stagingDesc.CPUAccessFlags = CpuAccessFlags.Read;
        stagingDesc.MiscFlags = ResourceOptionFlags.None;

        using var stagingTexture = device.CreateTexture2D(stagingDesc);
        context.CopyResource(stagingTexture, sourceTexture);

        var mapped = context.Map(stagingTexture, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            var width = (int)desc.Width;
            var height = (int)desc.Height;

            using var writer = new BinaryWriter(File.Create(path));
            var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n");
            writer.Write(header);

            unsafe
            {
                var rowPtr = (byte*)mapped.DataPointer;
                for (var y = 0; y < height; y++)
                {
                    var row = new ReadOnlySpan<byte>(rowPtr, width * 4);
                    for (var x = 0; x < width; x++)
                    {
                        var b = row[x * 4 + 0];
                        var g = row[x * 4 + 1];
                        var r = row[x * 4 + 2];
                        writer.Write(r);
                        writer.Write(g);
                        writer.Write(b);
                    }
                    rowPtr += mapped.RowPitch;
                }
            }
        }
        finally
        {
            context.Unmap(stagingTexture, 0);
        }
    }
}
