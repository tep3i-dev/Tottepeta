using Tottepeta.Core.Export;

namespace Tottepeta.App.Services;

/// <summary>
/// 見つかった ffmpeg が足りないときだけ出す知らせ。問題が無ければ null（何も表示しない）。
/// 書き出せないときは止め、画質が下がる・予想サイズが出ないだけのときは書き出しを続けられるようにする。
/// </summary>
public static class FfmpegNotice
{
    private const string InstallHint = "ffmpeg 同梱版の Tottepeta を使うか、ffmpeg を入れてください（例：winget install Gyan.FFmpeg）。";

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

        var notes = new List<string>();
        if (ffmpeg.Encoder != VideoEncoder.X264)
            notes.Add($"libx264 を含む ffmpeg が無いため、{EncoderName(ffmpeg.Encoder!.Value)}で書き出します。同じ容量では画質がやや下がります");
        if (!ffmpeg.HasEncodeStats)
            notes.Add("ffmpeg が古いため予想サイズを出せません（6.1 以降で表示されます）。容量の上限は書き出し後に確かめて守ります");
        return notes.Count == 0 ? null : string.Join("。", notes) + "。";
    }

    public static string EncoderName(VideoEncoder encoder) => encoder switch
    {
        VideoEncoder.X264 => "libx264",
        VideoEncoder.Nvenc => "NVIDIA の GPU エンコーダ",
        VideoEncoder.Qsv => "Intel の GPU エンコーダ",
        VideoEncoder.Amf => "AMD の GPU エンコーダ",
        VideoEncoder.MediaFoundation => "Windows 標準のエンコーダ",
        _ => encoder.ToString(),
    };
}
