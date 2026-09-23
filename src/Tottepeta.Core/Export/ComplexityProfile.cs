using System.Globalization;
using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Export;

/// <summary>
/// 録画の「圧縮しにくさ」。書き出し前に高速な設定で一度だけ解析エンコードし、フレームごとの符号量を記録したもの。
/// トリム範囲・プリセットを変えるたびに解析し直さず、ここから予想サイズを計算する。
/// </summary>
public sealed class ComplexityProfile
{
    /// <summary>解析エンコードの画質（libx264 の CRF）。</summary>
    public const int ReferenceCrf = 23;

    /// <summary>
    /// CRF が1下がるごとの符号量の増え方。画面素材で CRF 18〜30 を実測すると約 6.3% / 段（一般の映像でいう「6 で半分」とほぼ同じ）。
    /// </summary>
    private const double CrfStepFactor = 1.063;

    /// <summary>
    /// 画素数と符号量の関係（符号量 ∝ 画素数^この値）。4K・200% の画面と、それを 1080p に縮めたもので実測すると
    /// 画素数 4 倍で符号量 2.2 倍（≒ 0.57 乗）。文字の輪郭の量は画素数ほどには増えないため。
    /// </summary>
    private const double PixelExponent = 0.57;

    /// <summary>
    /// 解析（veryfast）と本番（slower）の符号量の比。画面素材 5 種で 0.91〜1.19、平均 ≒ 1.0 だったので補正しない。
    /// ぶれの分は、上限への当てはめ側（<see cref="ExportPlanner"/>）の余裕で吸収する。
    /// </summary>
    private const double PresetFactor = 1.0;

    private readonly double[] _times;
    private readonly long[] _prefixBytes;

    public ComplexityProfile(IReadOnlyList<(double Seconds, long Bytes)> frames, PixelSize analyzedSize)
    {
        AnalyzedSize = analyzedSize;
        var sorted = frames.OrderBy(f => f.Seconds).ToArray();
        _times = sorted.Select(f => f.Seconds).ToArray();
        _prefixBytes = new long[sorted.Length + 1];
        for (int i = 0; i < sorted.Length; i++) _prefixBytes[i + 1] = _prefixBytes[i] + sorted[i].Bytes;
    }

    /// <summary>解析したときの映像の大きさ。</summary>
    public PixelSize AnalyzedSize { get; }

    /// <summary>ffmpeg の <c>-stats_enc_post_fmt "{t} {size}"</c> の出力（1行1フレーム）を読む。</summary>
    public static ComplexityProfile Parse(IEnumerable<string> lines, PixelSize analyzedSize)
    {
        var frames = new List<(double, long)>();
        foreach (var line in lines)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double t)
                && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long size))
                frames.Add((t, size));
        }
        return new ComplexityProfile(frames, analyzedSize);
    }

    /// <summary>
    /// 範囲の映像を、指定の画質・大きさで書き出したときの映像部分のバイト数の見積もり。
    /// 解析は録画の先頭からのため、<paramref name="trim"/> は録画の時刻で指定する。
    /// </summary>
    public long EstimateVideoBytes(TrimRange trim, int crf, PixelSize outputSize)
    {
        int from = LowerBound(trim.Start.TotalSeconds), to = LowerBound(trim.End.TotalSeconds);
        double bytes = _prefixBytes[to] - _prefixBytes[from];
        bytes *= Math.Pow(CrfStepFactor, ReferenceCrf - crf);
        double pixelRatio = outputSize.Width * (double)outputSize.Height / (AnalyzedSize.Width * (double)AnalyzedSize.Height);
        bytes *= Math.Pow(pixelRatio, PixelExponent);
        return (long)(bytes * PresetFactor);
    }

    private int LowerBound(double seconds)
    {
        int i = Array.BinarySearch(_times, seconds);
        if (i < 0) return ~i;
        while (i > 0 && _times[i - 1] >= seconds) i--;
        return i;
    }
}
