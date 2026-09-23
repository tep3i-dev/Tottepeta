using System.Runtime.InteropServices;
using Tottepeta.Core.Recording;

namespace Tottepeta.Core.Tests.Recording;

public class AudioLevelMeterTests
{
    [Fact]
    public void TakePeak_ReturnsMaxSinceLastRead_ThenResets()
    {
        var meter = new AudioLevelMeter();
        meter.Measure(MemoryMarshal.AsBytes(new short[] { 100, -16384, 200 }.AsSpan()));
        meter.Measure(MemoryMarshal.AsBytes(new short[] { 50 }.AsSpan()));

        Assert.Equal(0.5, meter.TakePeak());
        Assert.Equal(0, meter.TakePeak());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0.001, 0)]      // -60dB
    [InlineData(0.0316228, 0.5)] // -30dB
    public void ToMeterScale_MapsDbLinearly(double peak, double expected)
    {
        Assert.Equal(expected, AudioLevelMeter.ToMeterScale(peak), precision: 3);
    }
}

public class AudioEnvelopeTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "Tottepeta.Tests." + Guid.NewGuid().ToString("N") + ".wav");

    [Fact]
    public void PeaksFollowPlaybackPosition()
    {
        var format = new AudioFormat(48_000, 2);
        using (var wav = new WavFileWriter(_path, format))
        {
            // 0.0〜0.5 秒は無音、0.5〜1.0 秒は半分の音量
            wav.Write(new byte[format.BytesPerSecond / 2]);
            var loud = new short[48_000 / 2 * 2];
            Array.Fill(loud, (short)16384);
            wav.Write(MemoryMarshal.AsBytes(loud.AsSpan()));
        }

        var env = AudioEnvelope.Read(_path);
        Assert.Equal(TimeSpan.FromSeconds(1), env.Duration);
        Assert.Equal(0, env.PeakBetween(TimeSpan.FromSeconds(0.1), TimeSpan.FromSeconds(0.4)));
        Assert.Equal(0.5, env.PeakBetween(TimeSpan.FromSeconds(0.45), TimeSpan.FromSeconds(0.55)), precision: 3);
        Assert.Equal(0, env.PeakBetween(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3)));  // 範囲外
    }

    public void Dispose() => File.Delete(_path);
}
