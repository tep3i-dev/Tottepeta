using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;

namespace M0.CaptureConsole;

// IGraphicsCaptureItemInterop.CreateForWindow / CreateForMonitor は
// パッケージID (MSIX) を要求しない相互運用インターフェース。
// 参考: https://github.com/robmikh/WPFCaptureSample (Robmikh.WindowsRuntimeHelpers/CaptureHelper.cs)
//
// 注意: UseWinRT=true (CsWinRT) を有効にした .NET プロジェクトでは、CsWinRT が
// ComWrappers をプロセス全体のIUnknownマーシャリングに登録するため、素の
// [ComImport] インターフェースへの managed キャスト (object -> IFoo) が
// InvalidCastException で失敗する。そのため、このクラスでは managed RCW を
// 一切経由せず、IntPtr と vtable 経由の unsafe 関数ポインタ呼び出しのみで
// COM 相互運用を行う。
internal static unsafe class CaptureInterop
{
    private static readonly Guid GraphicsCaptureItemInteropIid = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");

    // typeof(GraphicsCaptureItem).GUID は CsWinRT が合成した内部識別子であり、
    // ネイティブ既定インターフェース IGraphicsCaptureItem の実IIDとは異なる(E_NOINTERFACEになる)。
    // CreateForWindow/CreateForMonitor の riid には実IIDを直接指定する必要がある。
    private static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    private static readonly Guid Direct3DDxgiInterfaceAccessIid = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    [DllImport("combase.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int RoGetActivationFactory(
        IntPtr activatableClassId,
        [In] ref Guid iid,
        out IntPtr factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = true)]
    private static extern int WindowsCreateString(
        [MarshalAs(UnmanagedType.LPWStr)] string sourceString,
        int length,
        out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("d3d11.dll", EntryPoint = "CreateDirect3D11DeviceFromDXGIDevice", SetLastError = true, PreserveSig = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDeviceNative(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    // --- vtable slot indices (IUnknown: 0=QI,1=AddRef,2=Release) ---
    // IGraphicsCaptureItemInterop : IUnknown { CreateForWindow=3, CreateForMonitor=4 }
    private const int SlotCreateForWindow = 3;
    private const int SlotCreateForMonitor = 4;

    private static IntPtr GetInteropFactoryPointer()
    {
        const string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
        var hrString = WindowsCreateString(className, className.Length, out var hstring);
        Marshal.ThrowExceptionForHR(hrString);
        try
        {
            var iid = GraphicsCaptureItemInteropIid;
            var hr = RoGetActivationFactory(hstring, ref iid, out var factory);
            Marshal.ThrowExceptionForHR(hr);
            return factory;
        }
        finally
        {
            WindowsDeleteString(hstring);
        }
    }

    private static IntPtr InvokeCreateFor(int vtableSlot, IntPtr handle)
    {
        var factoryPtr = GetInteropFactoryPointer();
        try
        {
            var vtbl = *(IntPtr**)factoryPtr;
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)vtbl[vtableSlot];

            var iid = GraphicsCaptureItemIid;
            IntPtr itemPtr;
            int hr = fn(factoryPtr, handle, &iid, &itemPtr);
            Marshal.ThrowExceptionForHR(hr);
            return itemPtr;
        }
        finally
        {
            Marshal.Release(factoryPtr);
        }
    }

    public static GraphicsCaptureItem CreateItemForMonitor(IntPtr hmonitor)
    {
        var itemPointer = InvokeCreateFor(SlotCreateForMonitor, hmonitor);
        try
        {
            return WinRT.MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPointer);
        }
        finally
        {
            Marshal.Release(itemPointer);
        }
    }

    public static GraphicsCaptureItem CreateItemForWindow(IntPtr hwnd)
    {
        var itemPointer = InvokeCreateFor(SlotCreateForWindow, hwnd);
        try
        {
            return WinRT.MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPointer);
        }
        finally
        {
            Marshal.Release(itemPointer);
        }
    }

    // IDirect3DSurface (WinRT projected型) から、ネイティブの D3D11 インターフェース
    // (ここでは ID3D11Texture2D) のポインタを IDirect3DDxgiInterfaceAccess 経由で取得する。
    // frame.Surface を直接 [ComImport] インターフェースへ managed キャストすると
    // 同様に CsWinRT の ComWrappers 絡みで InvalidCastException になるため、
    // WinRT.IWinRTObject.NativeObject.ThisPtr から素の IUnknown ポインタを取り出し、
    // QueryInterface と vtable 呼び出しのみで完結させる。
    public static IntPtr GetNativeInterfaceFromSurface(IDirect3DSurface surface, Guid targetIid)
    {
        var winrtObject = (WinRT.IWinRTObject)surface;
        var thisPtr = winrtObject.NativeObject.ThisPtr;

        var accessIid = Direct3DDxgiInterfaceAccessIid;
        var hrQi = Marshal.QueryInterface(thisPtr, ref accessIid, out var accessPtr);
        Marshal.ThrowExceptionForHR(hrQi);
        try
        {
            var vtbl = *(IntPtr**)accessPtr;
            // IUnknown: 0=QI,1=AddRef,2=Release. IDirect3DDxgiInterfaceAccess: 3=GetInterface
            var getInterface = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)vtbl[3];

            var iid = targetIid;
            IntPtr resultPtr;
            var hr = getInterface(accessPtr, &iid, &resultPtr);
            Marshal.ThrowExceptionForHR(hr);
            return resultPtr;
        }
        finally
        {
            Marshal.Release(accessPtr);
        }
    }

    public static IDirect3DDevice CreateDirect3DDeviceFromDXGIDevice(IntPtr dxgiDevicePointer)
    {
        var hr = CreateDirect3D11DeviceFromDXGIDeviceNative(dxgiDevicePointer, out var graphicsDevicePointer);
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            return WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(graphicsDevicePointer);
        }
        finally
        {
            Marshal.Release(graphicsDevicePointer);
        }
    }
}
