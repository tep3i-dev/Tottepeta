using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Export;

/// <summary>書き出す映像の縦横サイズ。</summary>
public static class ExportGeometry
{
    /// <summary>これ未満の拡大率は 100% とみなす（縮めても容量がほとんど変わらず、文字が滲むだけのため）。</summary>
    private const double MinScaleToShrink = 1.2;

    /// <summary>
    /// 切り抜き後の大きさに、プリセットの縮小を掛けた大きさ（縦横とも偶数）。
    /// 縮小は高 DPI の画面を 100% 相当に戻すところまでで、それより小さくはしない（原則4：文字の可読性）。
    /// 実測では 4K・200% の画面を 1080p に縮めても文字の鮮明さは変わらず、容量は半分以下になる。
    /// </summary>
    /// <param name="displayScale">録画した画面の拡大率（100% = 1.0）。</param>
    public static PixelSize OutputSize(PixelSize video, PixelRect? crop, double displayScale, ExportPreset preset)
    {
        var source = VideoCrop.OutputSize(crop, video.ToEven());
        if (preset.KeepNativeResolution || displayScale < MinScaleToShrink) return source;
        int w = Math.Max(2, (int)(source.Width / displayScale) & ~1);
        int h = Math.Max(2, (int)(source.Height / displayScale) & ~1);
        return new PixelSize(w, h);
    }
}
