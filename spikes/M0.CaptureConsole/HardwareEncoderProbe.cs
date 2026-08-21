using Vortice.MediaFoundation;
using static Vortice.MediaFoundation.MediaFactory;

namespace M0.CaptureConsole;

// M0検証: このマシンでH.264のハードウェアエンコーダMFT (NVENC/QSV/AMF) が
// 列挙できるかを確認する。ここで見つからない環境向けに、libx264への
// 自動フォールバック(§7 非機能要件)が必要になる。
internal static unsafe class HardwareEncoderProbe
{
    // MFT_ENUM_FLAG_HARDWARE (0x4) | MFT_ENUM_FLAG_SORTANDFILTER (0x40)
    // 参考: mfobjects.h の _MFT_ENUM_FLAG (Win32 API, 値は長期安定)
    private const uint MftEnumFlagHardware = 0x00000004;
    private const uint MftEnumFlagSortAndFilter = 0x00000040;

    public static List<string> ListHardwareH264Encoders()
    {
        var names = new List<string>();

        var outputType = new RegisterTypeInfo
        {
            GuidMajorType = MediaTypeGuids.Video,
            GuidSubtype = VideoFormatGuids.H264,
        };

        using var activates = MFTEnumEx(
            TransformCategoryGuids.VideoEncoder,
            MftEnumFlagHardware | MftEnumFlagSortAndFilter,
            null,
            outputType);

        foreach (var activate in activates)
        {
            // IMFActivate.FriendlyName はキャプチャデバイス用のキー(MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME)
            // を見るため、MFTのactivateオブジェクトでは常に空文字列になる。
            // MFTの表示名は MFT_FRIENDLY_NAME_Attribute キーで取得する。
            names.Add(activate.GetString(TransformAttributeKeys.MftFriendlyNameAttribute));
        }

        return names;
    }
}
