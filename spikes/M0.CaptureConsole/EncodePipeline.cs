using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;
using static Vortice.MediaFoundation.MediaFactory;

namespace M0.CaptureConsole;

// M0検証: WGCで取得したフレーム(ID3D11Texture2D、BGRA)をIMFSinkWriter経由で
// H.264/MP4にエンコードできることを確認する最小パイプライン。
// GPU->CPUコピー(システムメモリ経由)の単純な実装で、DXGIDeviceManagerによる
// ゼロコピーはM1以降の最適化対象とし、M0では扱わない。
internal static class EncodePipeline
{
    private const uint InterlaceModeProgressive = 2; // MFVideoInterlace_Progressive

    public static void EncodeSingleFrameRepeated(
        ID3D11Device device,
        ID3D11Texture2D frameTexture,
        string outputPath,
        int width,
        int height,
        uint bitrateBps,
        uint fps,
        int frameCount)
    {
        using var writer = MFCreateSinkWriterFromURL(outputPath, null, null);

        using var outputType = MfInterop.CreateMediaType();
        outputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        outputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264);
        outputType.Set(MediaTypeAttributeKeys.AvgBitrate, bitrateBps);
        outputType.Set(MediaTypeAttributeKeys.InterlaceMode, InterlaceModeProgressive);
        outputType.Set(MediaTypeAttributeKeys.FrameSize, PackSize((uint)width, (uint)height));
        outputType.Set(MediaTypeAttributeKeys.FrameRate, PackSize(fps, 1));

        var streamIndex = writer.AddStream(outputType);

        using var inputType = MfInterop.CreateMediaType();
        inputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        inputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatRgb32);
        inputType.Set(MediaTypeAttributeKeys.InterlaceMode, InterlaceModeProgressive);
        inputType.Set(MediaTypeAttributeKeys.FrameSize, PackSize((uint)width, (uint)height));
        inputType.Set(MediaTypeAttributeKeys.FrameRate, PackSize(fps, 1));

        writer.SetInputMediaType(streamIndex, inputType, null);

        var pixels = CopyTextureToBgraBytes(device, frameTexture, width, height, out var rowStride);

        writer.BeginWriting();

        var frameDuration = 10_000_000L / fps; // 100ns単位
        for (var i = 0; i < frameCount; i++)
        {
            using var buffer = MfInterop.CreateMemoryBuffer(pixels.Length);
            buffer.Lock(out var ptr, out _, out _);
            Marshal.Copy(pixels, 0, ptr, pixels.Length);
            buffer.CurrentLength = pixels.Length;
            buffer.Unlock();

            using var sample = MfInterop.CreateSample();
            sample.AddBuffer(buffer);
            sample.SampleTime = frameDuration * i;
            sample.SampleDuration = frameDuration;

            writer.WriteSample(streamIndex, sample);
        }

        writer.Finalize();
    }

    private static readonly Guid VideoFormatRgb32 = new("00000016-0000-0010-8000-00AA00389B71");

    private static ulong PackSize(uint high, uint low) => ((ulong)high << 32) | low;

    private static byte[] CopyTextureToBgraBytes(ID3D11Device device, ID3D11Texture2D sourceTexture, int width, int height, out int rowStride)
    {
        // device.ImmediateContext はデバイスが保持する単一のコンテキストを返す。
        // ここを using で Dispose すると、デバイス側が持つ同じインスタンスの
        // ネイティブ参照まで解放されてしまい、以降の ImmediateContext 取得が
        // 壊れたオブジェクト(NativePointer=0)を返すようになる。Disposeしないこと。
        var context = device.ImmediateContext;

        var desc = sourceTexture.Description;
        var stagingDesc = desc;
        stagingDesc.Usage = ResourceUsage.Staging;
        stagingDesc.BindFlags = BindFlags.None;
        stagingDesc.CPUAccessFlags = CpuAccessFlags.Read;
        stagingDesc.MiscFlags = ResourceOptionFlags.None;

        using var stagingTexture = device.CreateTexture2D(stagingDesc);
        context.CopyResource(stagingTexture, sourceTexture);

        var mapped = context.Map(stagingTexture, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        rowStride = width * 4;
        var bytes = new byte[rowStride * height];
        try
        {
            unsafe
            {
                var srcPtr = (byte*)mapped.DataPointer;
                for (var y = 0; y < height; y++)
                {
                    Marshal.Copy((IntPtr)(srcPtr + (long)y * mapped.RowPitch), bytes, y * rowStride, rowStride);
                }
            }
        }
        finally
        {
            context.Unmap(stagingTexture, 0);
        }

        return bytes;
    }
}
