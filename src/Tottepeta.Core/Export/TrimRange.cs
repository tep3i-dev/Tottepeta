namespace Tottepeta.Core.Export;

/// <summary>前後トリムの範囲（中抜きは扱わない）。</summary>
public readonly record struct TrimRange
{
    /// <summary>トリム後に残す最短の長さ。</summary>
    public static readonly TimeSpan MinimumLength = TimeSpan.FromSeconds(0.5);

    public TrimRange(TimeSpan start, TimeSpan end)
    {
        if (start < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(start));
        if (end <= start) throw new ArgumentOutOfRangeException(nameof(end), "end must be after start.");
        Start = start;
        End = end;
    }

    public TimeSpan Start { get; }
    public TimeSpan End { get; }
    public TimeSpan Duration => End - Start;

    public static TrimRange Full(TimeSpan duration) => new(TimeSpan.Zero, duration);

    /// <summary>ハンドル操作の値を、動画長と最短長の制約内に丸めて範囲を作る。</summary>
    public static TrimRange Clamp(TimeSpan start, TimeSpan end, TimeSpan sourceDuration)
    {
        var min = sourceDuration < MinimumLength ? sourceDuration : MinimumLength;
        start = Max(TimeSpan.Zero, Min(start, sourceDuration - min));
        end = Min(sourceDuration, Max(end, start + min));
        return new TrimRange(start, end);
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
