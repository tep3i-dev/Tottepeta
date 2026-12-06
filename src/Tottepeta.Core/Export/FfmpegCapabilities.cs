using System.Text.RegularExpressions;

namespace Tottepeta.Core.Export;

/// <summary>書き出しに使う H.264 エンコーダ。上ほど同じ容量で画質が高い（実測。docs/implementation-plan.md §5.2-11）。</summary>
public enum VideoEncoder
{
    /// <summary>libx264（GPL ビルドの ffmpeg にだけある）。画質基準・2パスが使える。</summary>
    X264,

    /// <summary>NVIDIA の GPU エンコーダ。</summary>
    Nvenc,

    /// <summary>Intel の GPU エンコーダ（Quick Sync）。</summary>
    Qsv,

    /// <summary>AMD の GPU エンコーダ。</summary>
    Amf,

    /// <summary>Windows 標準の Media Foundation エンコーダ（どの PC にもある）。</summary>
    MediaFoundation,
}

/// <summary>
/// 見つかった ffmpeg で何ができるか。同梱した ffmpeg（LGPL 版）と、環境変数で指定された ffmpeg の
/// どちらでも動くよう、機能の有無を確かめてから書き出し方を決める。
/// </summary>
/// <param name="Path">ffmpeg.exe の場所。</param>
/// <param name="IsBundled">アプリに同梱したものか（PATH 等で見つけたものでなく）。</param>
/// <param name="VersionText">`ffmpeg -version` の1行目の版の部分（表示・診断用）。</param>
/// <param name="VideoEncoders">この PC で実際に使えた H.264 エンコーダ（画質の高い順）。GPU のものは試し書きで確かめる。</param>
/// <param name="AacEncoder">音声に使う AAC エンコーダの名前（<see cref="AacEncoderNames"/> のどれか）。無ければ null。</param>
/// <param name="HasEncodeStats">`-stats_enc_post`（ffmpeg 6.1 以降）があるか。予想サイズの解析に使う。</param>
/// <param name="MissingFilters">書き出しに必要なのに無いフィルタ。</param>
public sealed record FfmpegCapabilities(
    string Path,
    bool IsBundled,
    string VersionText,
    IReadOnlyList<VideoEncoder> VideoEncoders,
    string? AacEncoder,
    bool HasEncodeStats,
    IReadOnlyList<string> MissingFilters)
{
    /// <summary>書き出しのフィルタグラフで使うもの（音声の形式合わせで自動挿入されるものを含む）。</summary>
    public static readonly IReadOnlyList<string> RequiredFilters =
        ["fps", "crop", "scale", "overlay", "sendcmd", "format", "pan", "amix", "aresample", "aformat"];

    /// <summary>ffmpeg の名前と <see cref="VideoEncoder"/> の対応（画質の高い順）。</summary>
    /// <summary>
    /// AAC エンコーダの候補（優先する順）。aac_mf は Windows の AAC エンコーダを呼ぶもので、特許の処理は Microsoft が済ませている。
    /// 同梱版は aac_mf だけを持つ（docs/implementation-plan.md §5.2-14）。aac は Media Foundation の無い ffmpeg を指定されたときのため。
    /// </summary>
    public static readonly IReadOnlyList<string> AacEncoderNames = ["aac_mf", "aac"];

    public bool HasAacEncoder => AacEncoder is not null;

    public static readonly IReadOnlyList<(string Name, VideoEncoder Encoder)> EncoderNames =
    [
        ("libx264", VideoEncoder.X264),
        ("h264_nvenc", VideoEncoder.Nvenc),
        ("h264_qsv", VideoEncoder.Qsv),
        ("h264_amf", VideoEncoder.Amf),
        ("h264_mf", VideoEncoder.MediaFoundation),
    ];

    /// <summary>書き出しに使うエンコーダ。使えるものが無ければ null。</summary>
    public VideoEncoder? Encoder => VideoEncoders.Count > 0 ? VideoEncoders[0] : null;

    public bool CanExport => Encoder is not null && HasAacEncoder && MissingFilters.Count == 0;

    /// <summary>予想サイズを出せるか。出せなくても書き出しはできる（上限は書き出し後の確認で守る）。</summary>
    public bool CanEstimate => CanExport && HasEncodeStats;

    /// <summary>`ffmpeg -hide_banner -encoders` の出力から、エンコーダ名の一覧を取る。</summary>
    public static IReadOnlySet<string> ParseEncoders(string text) => ParseCodecTable(text);

    /// <summary>`ffmpeg -hide_banner -filters` の出力から、フィルタ名の一覧を取る。</summary>
    public static IReadOnlySet<string> ParseFilters(string text)
    {
        // 例: " TS psnr              VV->V      Calculate ..." / " .. crop              V->V       Crop ..."
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(text, @"^\s*[.TSC]{2,3}\s+([A-Za-z0-9_]+)\s+\S+->\S+", RegexOptions.Multiline))
            set.Add(m.Groups[1].Value);
        return set;
    }

    /// <summary>`-h full` に `-stats_enc_post` があるか。</summary>
    public static bool ParseHasEncodeStats(string helpFull) => helpFull.Contains("-stats_enc_post", StringComparison.Ordinal);

    /// <summary>`ffmpeg -version` の1行目から版の部分を取る（例 "7.1-full_build-www.gyan.dev"、"n7.1.1"、"N-118000-g1234abcd"）。</summary>
    public static string ParseVersion(string text)
    {
        var m = Regex.Match(text, @"ffmpeg version (\S+)");
        return m.Success ? m.Groups[1].Value : "";
    }

    private static HashSet<string> ParseCodecTable(string text)
    {
        // 例: " V....D libx264              libx264 H.264 / AVC ..." / " A....D aac                  AAC ..."
        var set = new HashSet<string>(StringComparer.Ordinal);
        // 見出しの " V..... = Video" は名前が "=" なので除かれる。
        foreach (Match m in Regex.Matches(text, @"^\s*[VAS][.FSXBD]{5}\s+([A-Za-z0-9_]+)\s", RegexOptions.Multiline))
            set.Add(m.Groups[1].Value);
        return set;
    }
}
