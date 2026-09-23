using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Tottepeta.Windows.Interop;

/// <summary>
/// WinRT（Windows.Graphics.Capture）と D3D11 の橋渡し。
/// MSIX なしの自己完結 exe から WGC を使うため、キャプチャ対象は IGraphicsCaptureItemInterop で HWND / HMONITOR から作る。
/// </summary>
internal static unsafe class Direct3DInterop
{
    private static readonly Guid IID_IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid IID_IGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid IID_IDirect3DDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    private static readonly Guid IID_ID3D11Texture2D = typeof(ID3D11Texture2D).GUID;

    public static ID3D11Device CreateD3DDevice()
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
        var result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport, levels, out ID3D11Device? device);
        if (result.Failure || device is null)
        {
            // GPU ドライバが無い環境（VM 等）では WARP で動かす。
            D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, DeviceCreationFlags.BgraSupport, levels, out device).CheckError();
        }
        return device!;
    }

    public static IDirect3DDevice CreateWinRTDevice(ID3D11Device device)
    {
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out nint raw));
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(raw);
        }
        finally
        {
            Marshal.Release(raw);
        }
    }

    public static ID3D11Texture2D GetTexture(IDirect3DSurface surface)
    {
        var access = ((IWinRTObject)surface).NativeObject.As(IID_IDirect3DDxgiInterfaceAccess);
        nint thisPtr = access.ThisPtr;
        // IDirect3DDxgiInterfaceAccess::GetInterface は IUnknown の直後（vtable[3]）。
        var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(void***)thisPtr)[3];
        Guid iid = IID_ID3D11Texture2D;
        nint texture;
        Marshal.ThrowExceptionForHR(getInterface(thisPtr, &iid, &texture));
        GC.KeepAlive(access);
        return new ID3D11Texture2D(texture);
    }

    public static GraphicsCaptureItem CreateItemForWindow(nint hwnd) => CreateItem(hwnd, slot: 3);

    public static GraphicsCaptureItem CreateItemForMonitor(nint hmonitor) => CreateItem(hmonitor, slot: 4);

    private static GraphicsCaptureItem CreateItem(nint handle, int slot)
    {
        var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem", IID_IGraphicsCaptureItemInterop);
        nint thisPtr = factory.ThisPtr;
        // IGraphicsCaptureItemInterop: [3] CreateForWindow, [4] CreateForMonitor
        var create = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(void***)thisPtr)[slot];
        Guid iid = IID_IGraphicsCaptureItem;
        nint raw;
        Marshal.ThrowExceptionForHR(create(thisPtr, handle, &iid, &raw));
        GC.KeepAlive(factory);
        try
        {
            return GraphicsCaptureItem.FromAbi(raw);
        }
        finally
        {
            Marshal.Release(raw);
        }
    }
}
