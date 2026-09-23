using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Recording;

/// <summary>
/// Stage1 収録のオーケストレーション。
/// キャプチャは画面変化時にしかフレームを出さないため、最新フレームを保持し 24fps の一定間隔でエンコーダへ書き込む。
/// 一時停止中はフレームも音声も捨て、タイムスタンプは一時停止時間を含まない。
/// カーソルは映像に焼き込まず、フレームごとの位置を <see cref="CursorTrack"/> に記録する（含めるかは書き出し時に選ぶ）。
/// </summary>
public sealed class RecordingPipeline : IDisposable
{
    public const int Fps = 24;

    private readonly IScreenCapturer _capturer;
    private readonly IRecordingEncoder _encoder;
    private readonly ICursorStateSource? _cursor;
    private readonly IAudioCapturer? _audio;
    private readonly RecordingClock _clock;
    private readonly CursorTrack _cursorTrack = new();

    private readonly object _frameGate = new();
    private byte[] _latest = [];
    private PixelPoint _latestOrigin;
    private bool _hasFrame;

    private readonly object _audioGate = new();
    private long _audioBytes;

    private PixelSize _size;
    private int _stride;
    private string _outputPath = "";
    private Thread? _pacer;
    private volatile bool _running;
    private volatile RecordingState _state = RecordingState.Idle;
    private long _lastFrameIndex = -1;

    public RecordingPipeline(
        IScreenCapturer capturer,
        IRecordingEncoder encoder,
        ICursorStateSource? cursor = null,
        IAudioCapturer? audio = null,
        RecordingClock? clock = null)
    {
        _capturer = capturer;
        _encoder = encoder;
        _cursor = cursor;
        _audio = audio;
        _clock = clock ?? new RecordingClock();
        _capturer.TargetLost += (_, _) => TargetLost?.Invoke(this, EventArgs.Empty);
    }

    public RecordingState State => _state;

    /// <summary>一時停止を除いた経過時間。</summary>
    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>録画対象が失われた（ウィンドウが閉じられた等）。呼び出し側で <see cref="Stop"/> すること。</summary>
    public event EventHandler? TargetLost;

    public void Start(CaptureTarget target, string outputPath)
    {
        if (_state != RecordingState.Idle) throw new InvalidOperationException($"Cannot start from {_state}.");

        _outputPath = outputPath;
        var initial = _capturer.Start(target, OnFrame);
        _size = initial.ToEven();
        if (_size.IsEmpty)
        {
            _capturer.Stop();
            throw new InvalidOperationException("録画範囲が小さすぎます。");
        }
        _stride = _size.Width * 4;
        lock (_frameGate) _latest = new byte[_stride * _size.Height];

        _encoder.Open(outputPath, new RecordingFormat(_size.Width, _size.Height, Fps, _audio?.Format));
        _cursor?.Start();

        _running = true;
        _state = RecordingState.Recording;
        lock (_frameGate) if (_hasFrame) _clock.Start();
        _pacer = new Thread(PacerLoop) { IsBackground = true, Name = "Tottepeta.Pacer", Priority = ThreadPriority.AboveNormal };
        _pacer.Start();
        _audio?.Start(OnAudio);
    }

    public void Pause()
    {
        if (_state != RecordingState.Recording) return;
        _state = RecordingState.Paused;
        _clock.Pause();
    }

    public void Resume()
    {
        if (_state != RecordingState.Paused) return;
        _state = RecordingState.Recording;
        lock (_frameGate) if (_hasFrame) _clock.Start();
    }

    public void TogglePause()
    {
        if (_state == RecordingState.Recording) Pause();
        else if (_state == RecordingState.Paused) Resume();
    }

    public RecordingResult Stop()
    {
        if (_state is RecordingState.Idle or RecordingState.Stopped)
            throw new InvalidOperationException($"Cannot stop from {_state}.");

        _state = RecordingState.Stopped;
        _clock.Pause();
        _audio?.Stop();
        _capturer.Stop();
        _running = false;
        _pacer?.Join();
        _cursor?.Stop();
        _encoder.Close();

        var duration = FrameTime(_lastFrameIndex + 1);
        return new RecordingResult(_outputPath, duration, _size, _audio is not null, _cursor is null ? null : _cursorTrack);
    }

    private void OnFrame(in CapturedFrame frame)
    {
        lock (_frameGate)
        {
            if (_latest.Length == 0) return;

            int copyW = Math.Min(frame.Width, _size.Width);
            int copyH = Math.Min(frame.Height, _size.Height);
            // ウィンドウ縮小時など、はみ出さない部分は黒で埋める。
            if (copyW < _size.Width || copyH < _size.Height) Array.Clear(_latest);

            var dst = _latest.AsSpan();
            int rowBytes = copyW * 4;
            for (int y = 0; y < copyH; y++)
                frame.Pixels.Slice(y * frame.Stride, rowBytes).CopyTo(dst.Slice(y * _stride, rowBytes));

            _latestOrigin = frame.ScreenOrigin;
            if (!_hasFrame)
            {
                _hasFrame = true;
                // 最初のフレームが届いた時点を t=0 とする（キャプチャ起動待ちの黒フレームを作らない）。
                if (_state == RecordingState.Recording) _clock.Start();
            }
        }
    }

    private void OnAudio(ReadOnlySpan<byte> pcm)
    {
        if (_state != RecordingState.Recording || !_clock.IsRunning || _audio is null) return;
        var format = _audio.Format;
        lock (_audioGate)
        {
            // マイクは起動に1秒前後かかることがあり、途中で取りこぼすこともある。
            // 音声トラックは常に t=0 から隙間なく並べ、映像クロックより遅れた分は無音で埋めて同期を保つ。
            var chunk = BytesToTime(pcm.Length, format);
            var gap = _clock.Elapsed - chunk - BytesToTime(_audioBytes, format);
            if (gap > AudioGapTolerance)
            {
                long silence = (long)(gap.TotalSeconds * format.BytesPerSecond) / format.BlockAlign * format.BlockAlign;
                var zeros = new byte[Math.Min(silence, format.BytesPerSecond)];
                while (silence > 0)
                {
                    int n = (int)Math.Min(silence, zeros.Length);
                    _encoder.WriteAudio(zeros.AsSpan(0, n), BytesToTime(_audioBytes, format));
                    _audioBytes += n;
                    silence -= n;
                }
            }

            _encoder.WriteAudio(pcm, BytesToTime(_audioBytes, format));
            _audioBytes += pcm.Length;
        }
    }

    /// <summary>この程度までの遅れはバッファリングの揺らぎとして無視する。</summary>
    private static readonly TimeSpan AudioGapTolerance = TimeSpan.FromMilliseconds(60);

    private static TimeSpan BytesToTime(long bytes, AudioFormat format) =>
        TimeSpan.FromTicks(bytes * TimeSpan.TicksPerSecond / format.BytesPerSecond);

    private void PacerLoop()
    {
        var work = new byte[_stride * _size.Height];
        var frameDuration = TimeSpan.FromSeconds(1.0 / Fps);

        while (_running)
        {
            if (_state != RecordingState.Recording || !_clock.IsRunning)
            {
                Thread.Sleep(5);
                continue;
            }

            long index = (long)Math.Floor(_clock.Elapsed.TotalSeconds * Fps);
            if (index > _lastFrameIndex)
            {
                PixelPoint origin;
                lock (_frameGate)
                {
                    _latest.AsSpan().CopyTo(work);
                    origin = _latestOrigin;
                }

                // 処理落ちで index が飛んだ場合は直前フレームの表示時間を延ばし、尺を実時間に合わせる。
                var ts = FrameTime(_lastFrameIndex + 1);
                if (_cursor is not null) _cursorTrack.Record(ts, _cursor.Snapshot(), origin);
                _encoder.WriteVideoFrame(work, _stride, ts, FrameTime(index + 1) - ts);
                _lastFrameIndex = index;
            }

            var wait = FrameTime(_lastFrameIndex + 1) - _clock.Elapsed;
            if (wait > TimeSpan.Zero) Thread.Sleep(wait < frameDuration ? wait : frameDuration);
        }
    }

    /// <summary>フレーム境界の時刻。整数ティックで計算し、隣接フレームの端点を厳密に一致させる。</summary>
    private static TimeSpan FrameTime(long frameIndex) => TimeSpan.FromTicks(frameIndex * TimeSpan.TicksPerSecond / Fps);

    public void Dispose()
    {
        if (_state is RecordingState.Recording or RecordingState.Paused)
        {
            try { Stop(); } catch { /* 破棄時は握りつぶす */ }
        }
        _encoder.Dispose();
        _capturer.Dispose();
        _audio?.Dispose();
    }
}
