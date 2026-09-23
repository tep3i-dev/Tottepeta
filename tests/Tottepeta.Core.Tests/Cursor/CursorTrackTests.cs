using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;
using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Cursor;

public class CursorTrackTests
{
    private static readonly PixelPoint Origin = new(1000, 500);

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Record_StoresFrameRelativePositions_AndSnapshotReturnsLatestSampleAtTime()
    {
        var track = new CursorTrack();
        var shape = CursorOverlayRendererTests.BlackSquare();
        track.Record(S(0), new CursorSnapshot(new PixelPoint(1010, 520), true, [], S(100), shape), Origin);
        track.Record(S(1), new CursorSnapshot(new PixelPoint(1050, 560), false, [], S(101)), Origin);

        var early = track.SnapshotAt(S(0.5));
        Assert.Equal(new PixelPoint(10, 20), early.Position);
        Assert.True(early.Visible);
        Assert.Same(shape, early.Shape);

        var late = track.SnapshotAt(S(5));
        Assert.Equal(new PixelPoint(50, 60), late.Position);
        Assert.False(late.Visible);
    }

    [Fact]
    public void Clicks_AreMappedFromSourceClockToRecordingTimeline_OnlyOnce()
    {
        var track = new CursorTrack();
        // 取得元の時計で 100.2 秒のクリックを、録画時刻 3.0 秒（取得元 100.3 秒）のフレームで初めて観測。
        var click = new ClickEvent(new PixelPoint(1020, 530), S(100.2));
        track.Record(S(3.0), new CursorSnapshot(new PixelPoint(1020, 530), true, [click], S(100.3)), Origin);
        track.Record(S(3.1), new CursorSnapshot(new PixelPoint(1020, 530), true, [click], S(100.4)), Origin);

        var c = Assert.Single(track.Clicks);
        Assert.Equal(S(2.9), c.At);
        Assert.Equal(new PixelPoint(20, 30), c.Position);

        Assert.Single(track.SnapshotAt(S(3.0)).RecentClicks);
        Assert.Empty(track.SnapshotAt(S(3.5)).RecentClicks); // リップル表示時間を過ぎた
    }

    [Fact]
    public void EmptyTrack_IsInvisible()
    {
        Assert.False(new CursorTrack().SnapshotAt(S(1)).Visible);
    }
}

public class CursorLayerTests
{
    [Fact]
    public void SendCmdScript_EmitsOnlyWhenPositionChanges_RelativeToTrimStart()
    {
        var track = new CursorTrack();
        track.Record(TimeSpan.Zero, new CursorSnapshot(new PixelPoint(300, 200), true, [], TimeSpan.Zero), default);
        track.Record(TimeSpan.FromSeconds(2), new CursorSnapshot(new PixelPoint(310, 200), true, [], TimeSpan.FromSeconds(2)), default);

        var script = CursorLayer.SendCmdScript(track, new TrimRange(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)));
        var lines = script.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.Equal("0.000000 overlay@cursor x 172, overlay@cursor y 72;", lines[0]); // 300 - 128, 200 - 128
        Assert.Equal("1.000000 overlay@cursor x 182, overlay@cursor y 72;", lines[1]); // 録画 2.0 秒 = トリム後 1.0 秒
    }

    [Fact]
    public void RenderSprite_PutsHotspotAtCenter()
    {
        var track = new CursorTrack();
        track.Record(TimeSpan.Zero, new CursorSnapshot(new PixelPoint(300, 200), true, [], TimeSpan.Zero, CursorOverlayRendererTests.BlackSquare()), default);
        var sprite = new byte[CursorLayer.SpriteSize * CursorLayer.SpriteSize * 4];

        var origin = CursorLayer.RenderSprite(track, TimeSpan.Zero, sprite, new CursorOverlayRenderer());

        Assert.Equal(new PixelPoint(172, 72), origin);
        int center = (128 * CursorLayer.SpriteSize + 129) * 4;
        Assert.Equal(255, sprite[center + 3]);
        Assert.Equal(0, sprite[3]); // 隅は透明
    }

    [Fact]
    public void FrameCount_CoversTrimmedDurationAt24Fps()
    {
        Assert.Equal(48, CursorLayer.FrameCount(new TrimRange(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3))));
    }
}
