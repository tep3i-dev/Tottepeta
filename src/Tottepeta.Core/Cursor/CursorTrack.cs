using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Cursor;

/// <summary>
/// 録画中のカーソルの軌跡（位置・表示・形状・クリック）。
/// 収録映像にはカーソルを焼き込まず、書き出し時に「含める」を選んだ場合だけこの軌跡から合成する。
/// 座標はすべてフレーム左上を原点とするピクセル座標、時刻は録画タイムライン（一時停止を除く）。
/// </summary>
public sealed class CursorTrack
{
    public readonly record struct Sample(TimeSpan At, PixelPoint Position, bool Visible, int ShapeId);

    private readonly List<Sample> _samples = [];
    private readonly List<ClickEvent> _clicks = [];
    private readonly Dictionary<int, CursorShape> _shapes = [];
    private readonly HashSet<TimeSpan> _seenClickSourceTimes = [];

    public IReadOnlyList<Sample> Samples => _samples;
    public IReadOnlyList<ClickEvent> Clicks => _clicks;

    /// <summary>
    /// 書き込んだフレーム1枚ごとに呼ぶ。
    /// <paramref name="source"/> の時刻はカーソル取得元の時計なので、録画タイムラインへ換算して記録する。
    /// </summary>
    public void Record(TimeSpan recordingTime, CursorSnapshot source, PixelPoint frameOrigin)
    {
        var shape = source.Shape;
        if (shape is not null) _shapes.TryAdd(shape.Id, shape);

        var pos = new PixelPoint(source.Position.X - frameOrigin.X, source.Position.Y - frameOrigin.Y);
        _samples.Add(new Sample(recordingTime, pos, source.Visible, shape?.Id ?? -1));

        foreach (var click in source.RecentClicks)
        {
            if (!_seenClickSourceTimes.Add(click.At)) continue;
            var at = recordingTime - (source.Now - click.At);
            if (at < TimeSpan.Zero) at = TimeSpan.Zero;
            _clicks.Add(new ClickEvent(new PixelPoint(click.Position.X - frameOrigin.X, click.Position.Y - frameOrigin.Y), at));
        }
    }

    /// <summary>録画タイムライン上の時刻 <paramref name="t"/> におけるカーソル状態（フレーム座標）。</summary>
    public CursorSnapshot SnapshotAt(TimeSpan t)
    {
        if (_samples.Count == 0) return new CursorSnapshot(default, false, [], t);

        // t 以前で最後のサンプル。
        int lo = 0, hi = _samples.Count - 1, found = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_samples[mid].At <= t) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        var s = _samples[found];

        var clicks = _clicks.Where(c => c.At <= t && t - c.At < CursorOverlayRenderer.RippleDuration).ToArray();
        _shapes.TryGetValue(s.ShapeId, out var shape);
        return new CursorSnapshot(s.Position, s.Visible, clicks, t, shape);
    }
}
