namespace Tottepeta.Core.Platform;

/// <summary>ファイル参照をクリップボードへ入れる（Windows では CF_HDROP）。</summary>
public interface IClipboardFileWriter
{
    void CopyFile(string path);
}

public sealed record HardwareEncoderInfo(bool IsAvailable, string? Name);

/// <summary>H.264 ハードウェアエンコーダ（NVENC / QSV / AMF）の利用可否。</summary>
public interface IHardwareEncoderProbe
{
    HardwareEncoderInfo Probe();
}
