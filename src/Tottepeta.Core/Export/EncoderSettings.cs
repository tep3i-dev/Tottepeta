using System.Globalization;
using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Export;

/// <summary>
/// エンコーダごとの ffmpeg 引数。画質は「libx264 の CRF 相当の段階」（<see cref="ExportPlan.Crf"/>）で扱い、
/// ここで各エンコーダの画質指定に読み替える。対応は画面素材での実測（docs/implementation-plan.md §5.2-12）。
/// </summary>
public static class EncoderSettings
{
    /// <summary>libx264 本番。画面素材で medium より約 12% 小さく、画質も上がる。</summary>
    public const string X264Preset = "slower";

    /// <summary>大きな映像（4K 等）で <see cref="X264Preset"/> が遅すぎる場合の代わり。</summary>
    public const string X264PresetLarge = "slow";

    /// <summary>予想サイズ用の解析（libx264）。本番との符号量の比が約 1.0 で、実時間の約 20 倍で終わる。</summary>
    public const string X264AnalysisPreset = "veryfast";

    private const long LargePixels = 2560L * 1600;

    /// <summary>画質を下げて上限に収めるときの限界（CRF 相当）。これより下げると文字が崩れる。</summary>
    public const int MaxLevel = 38;

    /// <summary>
    /// GPU エンコーダの QP と CRF 相当の段階の差。画面素材で libx264 の CRF 20 / 23 / 26 と同じ PSNR になる AMF の QP は
    /// 約 16 / 19 / 22（容量は libx264 の約 2.5 倍）。NVENC / QSV は手元に無く未計測のため、同じ値を使う。
    /// </summary>
    public const int GpuQpOffset = -4;

    public static bool SupportsTwoPass(VideoEncoder encoder) => encoder == VideoEncoder.X264;

    /// <summary>
    /// 画質の段階を1つ下げたときの符号量の減り方（実測）。libx264 は CRF 1 段で ×1/1.063、
    /// AMF は QP 1 で ×1/1.105、Media Foundation は <see cref="MediaFoundationQuality"/> の 1 段（画質 約 5.3）で ×1/1.165。
    /// </summary>
    public static double LevelStepFactor(VideoEncoder encoder) => encoder switch
    {
        VideoEncoder.X264 => 1.063,
        VideoEncoder.MediaFoundation => 1.165,
        _ => 1.105,
    };

    /// <summary>
    /// 出力に色の記録（BT.709）を書き込むビットストリームフィルタ。Media Foundation のエンコーダは記録を書かず、
    /// 記録の無い映像は BT.601 とみなされることがあるため（ffmpeg ではそうなる）。他のエンコーダでも害は無いので libx264 以外に付ける。
    /// </summary>
    public static IReadOnlyList<string> ColorTagFilterArgs(VideoEncoder encoder) => encoder == VideoEncoder.X264
        ? []
        : ["-bsf:v", "h264_metadata=matrix_coefficients=1:colour_primaries=1:transfer_characteristics=1:video_full_range_flag=0"];

    /// <summary>エンコーダ・画素形式・プロファイル。</summary>
    public static IReadOnlyList<string> CodecArgs(VideoEncoder encoder, PixelSize output, bool analysis = false) => encoder switch
    {
        VideoEncoder.X264 =>
            ["-c:v", "libx264", "-preset", analysis ? X264AnalysisPreset : output.Width * (long)output.Height > LargePixels ? X264PresetLarge : X264Preset,
             "-profile:v", "high", "-pix_fmt", "yuv420p"],
        VideoEncoder.Nvenc => ["-c:v", "h264_nvenc", "-preset", "p6", "-tune", "hq", "-profile:v", "high", "-pix_fmt", "yuv420p"],
        VideoEncoder.Qsv => ["-c:v", "h264_qsv", "-preset", "veryslow", "-profile:v", "high", "-pix_fmt", "nv12"],
        VideoEncoder.Amf => ["-c:v", "h264_amf", "-quality", "quality", "-profile:v", "high", "-pix_fmt", "nv12"],
        VideoEncoder.MediaFoundation => ["-c:v", "h264_mf", "-pix_fmt", "nv12"],
        _ => throw new ArgumentOutOfRangeException(nameof(encoder)),
    };

    /// <summary>画質基準（CRF 相当の <paramref name="level"/>）の指定。</summary>
    public static IReadOnlyList<string> QualityArgs(VideoEncoder encoder, int level)
    {
        string qp = Str(Math.Clamp(level + GpuQpOffset, 1, 51));
        return encoder switch
        {
            VideoEncoder.X264 => ["-crf", Str(level)],
            VideoEncoder.Nvenc => ["-rc", "vbr", "-cq", qp, "-b:v", "0"],
            VideoEncoder.Qsv => ["-global_quality", qp],
            VideoEncoder.Amf => ["-rc", "cqp", "-qp_i", qp, "-qp_p", Str(Math.Min(51, level + GpuQpOffset + 2)), "-qp_b", Str(Math.Min(51, level + GpuQpOffset + 4))],
            VideoEncoder.MediaFoundation => ["-rate_control", "quality", "-quality", Str(MediaFoundationQuality(level))],
            _ => throw new ArgumentOutOfRangeException(nameof(encoder)),
        };
    }

    /// <summary>
    /// Media Foundation の画質（0〜100、大きいほど高画質）と CRF 相当の段階の対応。画面素材で libx264 の CRF 23 / 26 と
    /// 同じ PSNR になるのが画質 約 92 / 76（容量は libx264 の約 3 倍）。CRF 20 相当は上限の 100 でも届かない（54.0dB 対 55.2dB）。
    /// </summary>
    public static int MediaFoundationQuality(int level) => Math.Clamp((int)Math.Round(92 - 5.3 * (level - 23)), 1, 100);

    private static string Str(int v) => v.ToString(CultureInfo.InvariantCulture);
}
