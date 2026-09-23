using System.Globalization;

namespace Tottepeta.Core.Export;

/// <summary><c>-progress pipe:1</c> の出力行から処理済み時間を読み取る。</summary>
public static class FfmpegProgressParser
{
    public static bool TryParseOutTime(string line, out TimeSpan outTime)
    {
        outTime = default;
        // out_time_ms は名前に反してマイクロ秒。out_time_us を優先し、古いビルド向けに out_time_ms も受ける。
        foreach (var key in (ReadOnlySpan<string>)["out_time_us=", "out_time_ms="])
        {
            if (!line.StartsWith(key, StringComparison.Ordinal)) continue;
            if (!long.TryParse(line.AsSpan(key.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out long us) || us < 0)
                return false;
            outTime = TimeSpan.FromTicks(us * 10);
            return true;
        }
        return false;
    }

    /// <summary>パス数を考慮した全体進捗（0〜1）。</summary>
    public static double OverallProgress(int passIndex, int passCount, TimeSpan outTime, TimeSpan duration)
    {
        double inPass = duration <= TimeSpan.Zero ? 0 : Math.Clamp(outTime / duration, 0, 1);
        return Math.Clamp((passIndex + inPass) / passCount, 0, 1);
    }
}
