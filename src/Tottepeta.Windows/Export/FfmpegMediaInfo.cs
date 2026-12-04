using System.Diagnostics;
using Tottepeta.Core.Export;

namespace Tottepeta.Windows.Export;

/// <summary>ffmpeg でファイルの長さを読む（落ちた録画の復元で、書けた分の長さを知るのに使う）。</summary>
public static class FfmpegMediaInfo
{
    /// <summary>読めなければ null。</summary>
    public static async Task<TimeSpan?> DurationAsync(string ffmpegPath, string mediaPath, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "-hide_banner", "-i", mediaPath }) psi.ArgumentList.Add(a);

        using var process = Process.Start(psi);
        if (process is null) return null;
        // 出力先を指定しないので ffmpeg は終了コード 1 で終わる。情報は標準エラーに出る。
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return FfmpegDuration.Parse(await stderr + await stdout);
    }
}
