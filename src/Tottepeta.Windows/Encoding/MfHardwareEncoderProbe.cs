using Tottepeta.Core.Platform;
using Vortice.MediaFoundation;

namespace Tottepeta.Windows.Encoding;

/// <summary>
/// H.264 ハードウェアエンコーダ MFT の有無を調べる。
/// 見つからない場合も UI には何も出さない（SinkWriter が Windows 標準のソフトウェアエンコーダを使う）。
/// </summary>
public sealed class MfHardwareEncoderProbe : IHardwareEncoderProbe
{
    public HardwareEncoderInfo Probe()
    {
        try
        {
            MediaFoundationRuntime.EnsureStarted();
            var output = new RegisterTypeInfo { GuidMajorType = MfGuids.MFMediaType_Video, GuidSubtype = MfGuids.MFVideoFormat_H264 };
            using var activates = MediaFactory.MFTEnumEx(
                MfGuids.MFT_CATEGORY_VIDEO_ENCODER,
                MfGuids.MFT_ENUM_FLAG_HARDWARE | MfGuids.MFT_ENUM_FLAG_SORTANDFILTER,
                null,
                output);

            foreach (var activate in activates)
            {
                string? name = null;
                try { name = activate.GetString(MfGuids.MFT_FRIENDLY_NAME_Attribute); } catch { }
                activate.Dispose();
                return new HardwareEncoderInfo(true, name);
            }
        }
        catch
        {
            // 列挙に失敗する環境はハードウェアなしとして扱う。
        }
        return new HardwareEncoderInfo(false, null);
    }
}
