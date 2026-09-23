using System.Runtime.InteropServices;

namespace Tottepeta.Core.Recording;

/// <summary>
/// 音量メーター用のピーク値。音声スレッドで <see cref="Measure"/> し、UI スレッドが一定間隔で <see cref="TakePeak"/> する。
/// 前回読み出してからの最大値を返すので、UI の更新間隔が音声バッファより長くても瞬間的なピークを取りこぼさない。
/// </summary>
public sealed class AudioLevelMeter
{
    /// <summary>メーターの左端に当たる音量。これより小さい音は振れない。</summary>
    public const double FloorDb = -60;

    private int _peak;

    /// <summary>PCM 16bit（チャンネル数は問わない）のピークを記録する。</summary>
    public void Measure(ReadOnlySpan<byte> pcm)
    {
        int max = 0;
        foreach (short s in MemoryMarshal.Cast<byte, short>(pcm))
        {
            int abs = Math.Abs((int)s);
            if (abs > max) max = abs;
        }

        int current = Volatile.Read(ref _peak);
        while (max > current)
        {
            int seen = Interlocked.CompareExchange(ref _peak, max, current);
            if (seen == current) break;
            current = seen;
        }
    }

    /// <summary>前回呼び出し以降のピーク（0〜1 のリニア値）を返し、リセットする。</summary>
    public double TakePeak() => Interlocked.Exchange(ref _peak, 0) / 32768.0;

    /// <summary>リニアなピークを、耳の感覚に近い dB 目盛りの 0〜1 に変換する。</summary>
    public static double ToMeterScale(double peak)
    {
        if (peak <= 0) return 0;
        double db = 20 * Math.Log10(peak);
        return Math.Clamp((db - FloorDb) / -FloorDb, 0, 1);
    }
}

/// <summary>入力をそのまま流しつつ、<see cref="AudioLevelMeter"/> に音量を記録する。</summary>
public sealed class MeteredAudioCapturer : IAudioCapturer
{
    private readonly IAudioCapturer _inner;
    private readonly AudioLevelMeter _meter;

    public MeteredAudioCapturer(IAudioCapturer inner, AudioLevelMeter meter)
    {
        _inner = inner;
        _meter = meter;
    }

    public AudioFormat Format => _inner.Format;

    public void Start(AudioDataHandler onData) => _inner.Start(pcm =>
    {
        _meter.Measure(pcm);
        onData(pcm);
    });

    public void Stop() => _inner.Stop();

    public void Dispose() => _inner.Dispose();
}
