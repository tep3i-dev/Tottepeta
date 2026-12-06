using Tottepeta.Core.Export;

namespace Tottepeta.Core.Tests.Export;

public class ConstantFrameRateScheduleTests
{
    private static TimeSpan Frame(long i) => TimeSpan.FromTicks(i * TimeSpan.TicksPerSecond / 24);

    /// <summary>録画のフレームの時刻を順に与え、出力の各コマがどのフレーム（番号）になったかを返す。</summary>
    private static List<int> Run(TrimRange range, IReadOnlyList<TimeSpan> frames)
    {
        var schedule = new ConstantFrameRateSchedule(range, 24);
        var output = new List<int>();
        for (int i = 1; i < frames.Count && !schedule.IsComplete; i++)
            output.AddRange(Enumerable.Repeat(i - 1, schedule.Advance(frames[i])));
        if (!schedule.IsComplete) output.AddRange(Enumerable.Repeat(frames.Count - 1, schedule.Finish()));
        Assert.Equal(schedule.FrameCount, output.Count);
        return output;
    }

    [Fact]
    public void ConstantRecording_PassesEveryFrameOnce()
    {
        var frames = Enumerable.Range(0, 48).Select(i => Frame(i)).ToList();
        Assert.Equal(Enumerable.Range(0, 48), Run(TrimRange.Full(TimeSpan.FromSeconds(2)), frames));
    }

    [Fact]
    public void Gap_RepeatsThePreviousFrame()
    {
        // 処理落ちで 3〜5 番が無い（2 番の表示が伸びた）録画。
        var frames = new[] { 0, 1, 2, 6, 7 }.Select(i => Frame(i)).ToList();
        Assert.Equal([0, 1, 2, 2, 2, 2, 3, 4], Run(TrimRange.Full(Frame(8)), frames));
    }

    [Fact]
    public void Trim_StartsAtTheFrameShownAtTheStart_AndStopsAtTheEnd()
    {
        // シークはキーフレーム（0 番）から読み直すので、開始より前のフレームも来る。
        var frames = Enumerable.Range(0, 240).Select(i => Frame(i)).ToList();
        var range = new TrimRange(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2.5));   // 36 番〜59 番

        var output = Run(range, frames);

        Assert.Equal(Enumerable.Range(36, 24), output);
    }

    [Fact]
    public void TrimBetweenFrames_UsesTheNearestFrame()
    {
        var frames = Enumerable.Range(0, 100).Select(i => Frame(i)).ToList();
        // 1.52 秒は 36 番（1.500）と 37 番（1.5417）の間で、36 番に近い。1.535 秒は 37 番に近い。
        Assert.Equal(36, Run(new TrimRange(TimeSpan.FromSeconds(1.52), TimeSpan.FromSeconds(2)), frames)[0]);
        Assert.Equal(37, Run(new TrimRange(TimeSpan.FromSeconds(1.535), TimeSpan.FromSeconds(2)), frames)[0]);
    }

    [Fact]
    public void DriftingTimestamps_StillMapOneToOne()
    {
        // Media Foundation は時刻を 100ns に丸めて積み上げるので、長い録画では少しずつ早まる（1 時間で約 6ms）。
        var frames = Enumerable.Range(0, 86_400).Select(i => TimeSpan.FromTicks(i * 416_666L)).ToList();
        var output = Run(new TrimRange(TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(60)), frames);
        Assert.Equal(Enumerable.Range(59 * 60 * 24, 60 * 24), output);
    }

    [Fact]
    public void RecordingEndsEarly_RepeatsTheLastFrame()
    {
        // 落ちた録画で、最後の断片が読めずに範囲より先に終わった。
        var frames = Enumerable.Range(0, 10).Select(i => Frame(i)).ToList();
        var output = Run(TrimRange.Full(Frame(12)), frames);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 9, 9], output);
    }

    [Fact]
    public void FirstFrameAfterTheStart_FillsTheBeginning()
    {
        var frames = new[] { 2, 3, 4 }.Select(i => Frame(i)).ToList();
        Assert.Equal([0, 0, 0, 1, 2], Run(TrimRange.Full(Frame(5)), frames));
    }

    [Fact]
    public void FrameCount_MatchesTheCursorLayer()
    {
        var range = new TrimRange(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(7.77));
        Assert.Equal(CursorLayer.FrameCount(range), new ConstantFrameRateSchedule(range, CursorLayer.Fps).FrameCount);
    }
}
