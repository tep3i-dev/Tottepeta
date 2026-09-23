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
