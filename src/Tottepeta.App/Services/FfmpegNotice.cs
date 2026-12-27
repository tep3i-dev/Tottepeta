using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Services;

/// <summary>
/// 見つかった ffmpeg が足りないときだけ出す知らせ。問題が無ければ null（何も表示しない）。
/// 書き出せないときは止め、画質が下がる・予想サイズが出ないだけのときは書き出しを続けられるようにする。
/// </summary>
public static class FfmpegNotice
{
    public static string? For(FfmpegCapabilities? ffmpeg)
    {
        if (ffmpeg is null)
            return Strings.Format(Strings.Ffmpeg_NotFound, Strings.Ffmpeg_InstallHint);

        if (!ffmpeg.CanExport)
        {
            string reason = ffmpeg.Encoder is null ? Strings.Ffmpeg_NoH264Encoder
                : !ffmpeg.HasAacEncoder ? Strings.Ffmpeg_NoAacEncoder
                : Strings.Format(Strings.Ffmpeg_MissingFilters, string.Join(", ", ffmpeg.MissingFilters));
            return Strings.Format(Strings.Ffmpeg_CannotExport, ffmpeg.Path, reason, Strings.Ffmpeg_InstallHint);
        }

        // 同梱版（LGPL）は GPU / Windows 標準のエンコーダで書き出すのが通常なので、エンコーダの種類では知らせない。
        if (!ffmpeg.HasEncodeStats)
            return Strings.Ffmpeg_TooOld;
        return null;
    }

}
