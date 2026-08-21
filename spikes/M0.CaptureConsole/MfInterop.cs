using System.Runtime.InteropServices;
using Vortice.MediaFoundation;

namespace M0.CaptureConsole;

// Vortice.MediaFoundation (3.8.3) は IMFSinkWriter の取得(MFCreateSinkWriterFromURL)や
// IMFAttributes/IMFMediaType の操作、MFTEnumEx はラップしているが、
// もっとも基本的な MFCreateMediaType / MFCreateSample / MFCreateMemoryBuffer の
// 3関数はラップされていない(NuGetパッケージのMappings.xmlで確認)。
// この3つだけは mfplat.dll への直接P/Invokeで補い、生成されたポインタを
// Vortice.MediaFoundationの型 (ComObjectはIntPtrコンストラクタを持つ) でラップする。
internal static class MfInterop
{
    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int MFCreateMediaType(out IntPtr ppMFType);

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int MFCreateSample(out IntPtr ppIMFSample);

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int MFCreateMemoryBuffer(int cbMaxLength, out IntPtr ppBuffer);

    public static IMFMediaType CreateMediaType()
    {
        Marshal.ThrowExceptionForHR(MFCreateMediaType(out var ptr));
        return new IMFMediaType(ptr);
    }

    public static IMFSample CreateSample()
    {
        Marshal.ThrowExceptionForHR(MFCreateSample(out var ptr));
        return new IMFSample(ptr);
    }

    public static IMFMediaBuffer CreateMemoryBuffer(int maxLength)
    {
        Marshal.ThrowExceptionForHR(MFCreateMemoryBuffer(maxLength, out var ptr));
        return new IMFMediaBuffer(ptr);
    }
}
