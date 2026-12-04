using Tottepeta.Core.Export;

namespace Tottepeta.App.Services;

/// <summary>
/// 見つかった ffmpeg が足りないときだけ出す知らせ。問題が無ければ null（何も表示しない）。
/// 書き出せないときは止め、画質が下がる・予想サイズが出ないだけのときは書き出しを続けられるようにする。
/// </summary>
public static class FfmpegNotice
{
    private const string InstallHint = "Tottepeta を入れ直すか、環境変数 TOTTEPETA_FFMPEG で使う ffmpeg を指定してください。";

    public static string? For(FfmpegCapabilities? ffmpeg)
    {
        if (ffmpeg is null)
            return "書き出しに必要な ffmpeg が見つかりません。" + InstallHint;

        if (!ffmpeg.CanExport)
        {
            string reason = ffmpeg.Encoder is null ? "H.264 で書き出せるエンコーダがありません"
                : !ffmpeg.HasAacEncoder ? "AAC（音声）のエンコーダがありません"
                : $"必要なフィルタ（{string.Join(", ", ffmpeg.MissingFilters)}）がありません";
            return $"見つかった ffmpeg（{ffmpeg.Path}）では書き出せません：{reason}。" + InstallHint;
        }

        // 同梱版（LGPL）は GPU / Windows 標準のエンコーダで書き出すのが通常なので、エンコーダの種類では知らせない。
        if (!ffmpeg.HasEncodeStats)
            return "ffmpeg が古いため予想サイズを出せません（6.1 以降で表示されます）。容量の上限は書き出し後に確かめて守ります。";
        return null;
    }

}
