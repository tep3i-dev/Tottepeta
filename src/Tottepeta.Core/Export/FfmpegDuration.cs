using System.Globalization;
using System.Text.RegularExpressions;

namespace Tottepeta.Core.Export;

/// <summary>`ffmpeg -i &lt;ファイル&gt;` の出力から長さ（<c>Duration: 00:01:02.34</c>）を読む。落ちた録画の復元で、書けた分の長さを知るのに使う。</summary>
public static partial class FfmpegDuration
{
    [GeneratedRegex(@"Duration:\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)")]
    private static partial Regex Pattern();

    /// <summary>見つからない（N/A など）ときは null。</summary>
    public static TimeSpan? Parse(string ffmpegOutput)
    {
        var m = Pattern().Match(ffmpegOutput);
        if (!m.Success) return null;
        double seconds = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600
            + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60
            + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return TimeSpan.FromSeconds(seconds);
    }
}
