using System.Windows;
using System.Windows.Media;
using Tottepeta.Core.Recording;

namespace Tottepeta.App.Controls;

/// <summary>
/// 横棒の音量メーター。上がるときは即座に追従し、下がるときはゆっくり戻す（瞬間的な音も目で追えるように）。
/// 録画中オーバーレイと録画後の確認画面で共通に使う。
/// </summary>
public sealed class AudioLevelBar : FrameworkElement
{
    /// <summary>振り切れから0まで戻るのにかかる時間の目安。</summary>
    private static readonly TimeSpan FallTime = TimeSpan.FromMilliseconds(700);

    /// <summary>この目盛り（約 -3dB）を超えたら、音割れしそうなことを色で知らせる。</summary>
    private const double HotLevel = 0.95;

    private static readonly Brush Normal = Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0xCF, 0x6E)));
    private static readonly Brush Hot = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x20)));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(AudioLevelBar),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    private double _level;

    public AudioLevelBar()
    {
        Height = 5;
        SnapsToDevicePixels = true;
    }

    /// <summary>メーターの溝の色（背景に合わせて変える）。</summary>
    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    /// <summary>表示中の目盛り（0〜1）。</summary>
    public double Level => _level;

    /// <summary>リニアなピーク（0〜1）を与えて表示を進める。<paramref name="elapsed"/> は前回呼び出しからの時間。</summary>
    public void Update(double peak, TimeSpan elapsed)
    {
        double target = AudioLevelMeter.ToMeterScale(peak);
        double next = Math.Max(target, _level - elapsed / FallTime);
        if (Math.Abs(next - _level) < 0.001) return;
        _level = next;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = h / 2;
        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, w, h), r, r);
        if (_level > 0)
            dc.DrawRoundedRectangle(_level >= HotLevel ? Hot : Normal, null, new Rect(0, 0, Math.Max(h, w * _level), h), r, r);
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
