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
using static Vortice.MediaFoundation.MediaFactory;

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

        MFStartup(true).CheckError();
        try
        {
            Console.WriteLine("--- Hardware H.264 encoder MFT probe ---");
            var encoders = HardwareEncoderProbe.ListHardwareH264Encoders();
            if (encoders.Count == 0)
            {
                Console.WriteLine("No hardware H.264 encoder found. libx264 software fallback would be required.");
            }
            else
            {
                foreach (var name in encoders)
                {
                    Console.WriteLine($"  - {name}");
                }
            }
        }
        finally
        {
            MFShutdown().CheckError();
        }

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

        Console.WriteLine("--- Stage2 spike: SinkWriter H.264/MP4 encode ---");
        MFStartup(true).CheckError();
        try
        {
            using var frameTexture = GetTextureFromFrame(capturedFrame);
            var mp4Path = Path.Combine(AppContext.BaseDirectory, "capture-m0.mp4");
            const uint fps = 30;
            const int seconds = 2;
            EncodePipeline.EncodeSingleFrameRepeated(
                d3dDevice,
                frameTexture,
                mp4Path,
                capturedFrame.ContentSize.Width,
                capturedFrame.ContentSize.Height,
                bitrateBps: 6_000_000,
                fps: fps,
                frameCount: (int)fps * seconds);

            var mp4Info = new FileInfo(mp4Path);
            Console.WriteLine($"OK: mp4 written to {mp4Path} ({mp4Info.Length:N0} bytes)");
        }
        finally
        {
            MFShutdown().CheckError();
        }

        capturedFrame.Dispose();
        session.Dispose();
        d3dDevice.Dispose();

        Console.WriteLine("=== M0 capture spike PASSED ===");
        return 0;
    }

    private static ID3D11Texture2D GetTextureFromFrame(Direct3D11CaptureFrame frame)
    {
        // 注意: SharpGen.Runtime.ComObject(IntPtr) は QueryInterface で得た参照を
        // 「引き渡し(adopt)」として扱い、内部でAddRefしない。
        // ここでMarshal.Releaseを追加で呼ぶと二重解放になり、後続のCopyResourceなどで
        // ネイティブ側がダングリングポインタを参照してクラッシュする
        // (WinRT.MarshalInterface<T>.FromAbi とは所有権の規約が逆なので注意)。
        var texture2DIid = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C"); // ID3D11Texture2D
        var texturePointer = CaptureInterop.GetNativeInterfaceFromSurface(frame.Surface, texture2DIid);
        return new ID3D11Texture2D(texturePointer);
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
        // ImmediateContext はデバイス所有の共有インスタンスなので Dispose しない
        // (EncodePipeline.CopyTextureToBgraBytes 内のコメント参照)。
        var context = device.ImmediateContext;
        using var sourceTexture = GetTextureFromFrame(frame);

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
