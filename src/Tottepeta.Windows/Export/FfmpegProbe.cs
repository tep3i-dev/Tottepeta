using System.Diagnostics;
using System.Text.Json;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Export;

namespace Tottepeta.Windows.Export;

/// <summary>
/// 見つかった ffmpeg の機能を確かめ、書き出しに使うものを選ぶ。
/// libx264 のある ffmpeg を最優先し（同梱が LGPL 版でも、ユーザーが GPL 版を入れていればそちらを使う）、
/// 無ければ GPU / Windows 標準のエンコーダが使えるものを使う。
/// GPU のエンコーダは一覧に載っていても GPU が無ければ使えないため、数フレームの試し書きで確かめる。
/// 結果はファイルの大きさと更新日時をキーに保存し、次回からは確かめ直さない。
/// </summary>
public sealed class FfmpegProbe
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(15);

    private readonly string _cacheFile;

    public FfmpegProbe(string cacheFile) => _cacheFile = cacheFile;

    /// <summary>
    /// 書き出しに使う ffmpeg。書き出せるものが無ければ、見つかった中で最も良いもの（知らせる内容の判断用）。
    /// 1つも見つからなければ null。
    /// </summary>
    public async Task<FfmpegCapabilities?> SelectAsync(CancellationToken cancellationToken = default)
    {
        var cache = LoadCache();
        var probed = new List<FfmpegCapabilities>();
        foreach (var (path, bundled) in FfmpegLocator.Candidates())
        {
            string key = CacheKey(path);
            if (!cache.TryGetValue(key, out var caps))
            {
                try
                {
                    caps = await ProbeAsync(path, bundled, cancellationToken);
                    cache[key] = caps;
                }
                catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    Log.Error($"ffmpeg の機能を確かめられませんでした：{path}", e);
                    continue;
                }
            }
            probed.Add(caps with { IsBundled = bundled });
            // libx264 のある ffmpeg が見つかれば、それより良いものは無い。
            if (caps.CanExport && caps.Encoder == VideoEncoder.X264) break;
        }
        SaveCache(cache);

        var selected = probed.FirstOrDefault(c => c.CanExport && c.Encoder == VideoEncoder.X264)
            ?? probed.FirstOrDefault(c => c.CanExport)
            ?? probed.FirstOrDefault();
        // 書き出しに失敗したとき、どの ffmpeg・エンコーダだったかを追えるようにする。
        Log.Info(selected is null
            ? "ffmpeg が見つかりません"
            : $"ffmpeg：{selected.Path}（{selected.VersionText}）エンコーダ {selected.Encoder?.ToString() ?? "なし"}、書き出し{(selected.CanExport ? "可" : "不可")}");
        return selected;
    }

    public static async Task<FfmpegCapabilities> ProbeAsync(string path, bool bundled, CancellationToken ct)
    {
        string version = FfmpegCapabilities.ParseVersion(await RunAsync(path, ["-hide_banner", "-version"], null, ct));
        var encoders = FfmpegCapabilities.ParseEncoders(await RunAsync(path, ["-hide_banner", "-encoders"], null, ct));
        var filters = FfmpegCapabilities.ParseFilters(await RunAsync(path, ["-hide_banner", "-filters"], null, ct));
        bool stats = FfmpegCapabilities.ParseHasEncodeStats(await RunAsync(path, ["-hide_banner", "-h", "full"], null, ct));

        var usable = new List<VideoEncoder>();
        foreach (var (name, encoder) in FfmpegCapabilities.EncoderNames)
        {
            if (!encoders.Contains(name)) continue;
            // libx264 はソフトウェアなので必ず使える。GPU / MF は試し書きで確かめる。
            if (encoder == VideoEncoder.X264 || await TryEncodeAsync(path, encoder, ct)) usable.Add(encoder);
        }

        return new FfmpegCapabilities(
            path, bundled, version, usable, encoders.Contains("aac"), stats,
            FfmpegCapabilities.RequiredFilters.Where(f => !filters.Contains(f)).ToList());
    }

    /// <summary>
    /// 標準入力から数フレームの映像を渡して、そのエンコーダで実際に書き出せるか確かめる。
    /// 書き出しと同じ引数（プリセット・画質指定・色の記録）で試し、ドライバや GPU の世代が受け付けない設定なら使わない。
    /// </summary>
    private static async Task<bool> TryEncodeAsync(string path, VideoEncoder encoder, CancellationToken ct)
    {
        const int w = 256, h = 144, frames = 3;
        var frame = new byte[w * h * 3 / 2];
        Array.Fill(frame, (byte)128);
        try
        {
            await RunAsync(path,
                ["-hide_banner", "-v", "error", "-f", "rawvideo", "-pix_fmt", "nv12", "-s", $"{w}x{h}", "-r", "24", "-i", "pipe:0",
                 "-frames:v", $"{frames}",
                 .. EncoderSettings.CodecArgs(encoder, new PixelSize(w, h)),
                 .. EncoderSettings.QualityArgs(encoder, ProbeLevel),
                 .. EncoderSettings.ColorTagFilterArgs(encoder),
                 "-f", "null", "NUL"],
                stdin =>
                {
                    for (int i = 0; i < frames; i++) stdin.Write(frame);
                }, ct);
            return true;
        }
        catch (InvalidOperationException e)
        {
            Log.Info($"{encoder} は試し書きに失敗したため使いません：{e.Message}");
            return false;
        }
    }

    /// <summary>試し書きの画質（CRF 相当）。プリセットの標準的な値。</summary>
    private const int ProbeLevel = 23;

    /// <summary>ffmpeg を起動して標準出力（と標準エラー）を返す。終了コードが 0 以外なら InvalidOperationException。</summary>
    private static async Task<string> RunAsync(string path, IReadOnlyList<string> args, Action<Stream>? stdin, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = stdin is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg を起動できませんでした。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CommandTimeout);
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        if (stdin is not null)
        {
            try
            {
                stdin(process.StandardInput.BaseStream);
                process.StandardInput.Close();
            }
            catch (IOException) { /* 先に終了した。終了コードで判断する */ }
        }
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            if (ct.IsCancellationRequested) throw;
            throw new InvalidOperationException("ffmpeg が応答しませんでした。");
        }
        string output = await stdout + await stderr;
        if (process.ExitCode != 0) throw new InvalidOperationException($"ffmpeg exited with {process.ExitCode}: {output[..Math.Min(output.Length, 500)]}");
        return output;
    }

    private static string CacheKey(string path)
    {
        var info = new FileInfo(path);
        // 確かめ方を変えたら末尾の版を上げ、前の結果を使わせない。
        return $"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|v2";
    }

    private Dictionary<string, FfmpegCapabilities> LoadCache()
    {
        try
        {
            if (File.Exists(_cacheFile))
                return JsonSerializer.Deserialize<Dictionary<string, FfmpegCapabilities>>(File.ReadAllText(_cacheFile)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or NotSupportedException) { }
        return [];
    }

    private void SaveCache(Dictionary<string, FfmpegCapabilities> cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile)!);
            File.WriteAllText(_cacheFile, JsonSerializer.Serialize(cache));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
