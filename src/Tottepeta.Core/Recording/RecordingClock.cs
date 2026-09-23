using System.Diagnostics;

namespace Tottepeta.Core.Recording;

/// <summary>一時停止中の時間を含まない録画経過時間。</summary>
public sealed class RecordingClock
{
    private readonly Func<TimeSpan> _now;
    private readonly object _gate = new();
    private TimeSpan _accumulated;
    private TimeSpan? _runningSince;

    public RecordingClock(Func<TimeSpan>? now = null)
    {
        if (now is null)
        {
            var sw = Stopwatch.StartNew();
            now = () => sw.Elapsed;
        }
        _now = now;
    }

    public bool IsRunning { get { lock (_gate) return _runningSince is not null; } }

    public TimeSpan Elapsed
    {
        get
        {
            lock (_gate)
                return _runningSince is { } since ? _accumulated + (_now() - since) : _accumulated;
        }
    }

    public void Start()
    {
        lock (_gate)
            _runningSince ??= _now();
    }

    public void Pause()
    {
        lock (_gate)
        {
            if (_runningSince is not { } since) return;
            _accumulated += _now() - since;
            _runningSince = null;
        }
    }
}
