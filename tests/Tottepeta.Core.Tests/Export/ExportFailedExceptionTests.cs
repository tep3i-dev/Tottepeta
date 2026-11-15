using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class ExportFailedExceptionTests
{
    [Fact]
    public void PickReason_SkipsProgressAndConversionFailed()
    {
        string[] stderr =
        [
            "Input #0, mov,mp4,m4a,3gp,3g2,mj2, from 'rec.mp4':",
            "[h264_nvenc @ 000001] OpenEncodeSessionEx failed: unsupported device (2): (no details)",
            "Error while opening encoder - maybe incorrect parameters such as bit_rate, rate, width or height",
            "frame=    0 fps=0.0 q=0.0 size=       0kB time=N/A bitrate=N/A speed=N/A",
            "",
            "Conversion failed!",
        ];
        Assert.Equal(
            "Error while opening encoder - maybe incorrect parameters such as bit_rate, rate, width or height",
            ExportFailedException.PickReason(stderr));
    }

    [Fact]
    public void PickReason_NothingUseful_IsNull()
    {
        Assert.Null(ExportFailedException.PickReason(["", "Conversion failed!"]));
    }

    [Fact]
    public void PickReason_TruncatesLongLines()
    {
        var reason = ExportFailedException.PickReason([new string('a', 500)]);
        Assert.Equal(201, reason!.Length);
    }
}
