namespace Tottepeta.Core.Export;

/// <summary>
/// 録画から読んだフレーム（時刻つき。間隔が一定とは限らない）を、書き出す範囲の一定フレームレートのコマに割り当てる（純粋なロジック）。
/// ffmpeg へは映像を時刻のない rawvideo で渡すため、コマの複製・間引きはこちらで決める。
/// 出力の k 番目のコマには、録画上の時刻 <see cref="OutputTime"/>(k) に最も近いフレーム（その時刻から半コマ先までに始まる最後のフレーム）を使う。
/// ffmpeg の fps フィルタ（round=near）と同じ選び方で、カーソルのスプライト（<see cref="CursorLayer.SourceTime"/>）とも時刻が揃う。
/// 半コマの幅は、Media Foundation が時刻を 100ns 単位に丸めて積み上げることによる、長い録画でのわずかなずれも吸収する。
/// </summary>
/// <remarks>
/// 使い方：最初のフレームを読んだら保持し、次のフレームを読むたびに <see cref="Advance"/> の数だけ保持中のフレームを出力して入れ替える。
/// 読み終えたら <see cref="Finish"/> の数だけ最後のフレームを出力する。<see cref="IsComplete"/> になったら読むのをやめてよい。
/// </remarks>
public sealed class ConstantFrameRateSchedule
{
    private readonly TimeSpan _start;
    private readonly int _fps;
    private readonly TimeSpan _halfFrame;

    public ConstantFrameRateSchedule(TrimRange range, int fps)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        _start = range.Start;
        _fps = fps;
        _halfFrame = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / fps / 2);
        FrameCount = (int)Math.Ceiling(range.Duration.TotalSeconds * fps);
    }

    /// <summary>出力するコマの数（範囲の長さを切り上げ。<see cref="CursorLayer.FrameCount"/> と同じ数え方）。</summary>
    public int FrameCount { get; }

    /// <summary>出力を決めたコマの数。</summary>
    public int Emitted { get; private set; }

    public bool IsComplete => Emitted >= FrameCount;

    /// <summary>出力の k 番目のコマの、録画上の時刻。</summary>
    public TimeSpan OutputTime(int frame) => _start + TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / _fps);

    /// <summary>次のフレーム（録画上の時刻 <paramref name="nextFrameTime"/>）が来た。保持中のフレームで埋めるコマの数を返す。</summary>
    public int Advance(TimeSpan nextFrameTime)
    {
        int count = 0;
        while (Emitted < FrameCount && nextFrameTime > OutputTime(Emitted) + _halfFrame)
        {
            Emitted++;
            count++;
        }
        return count;
    }

    /// <summary>録画の終わりに来た。最後のフレームで埋める残りのコマの数を返す。</summary>
    public int Finish()
    {
        int count = FrameCount - Emitted;
        Emitted = FrameCount;
        return count;
    }
}
