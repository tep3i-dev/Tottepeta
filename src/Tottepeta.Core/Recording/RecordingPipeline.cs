using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;
using Tottepeta.Core.Diagnostics;
using Tottepeta.Core.Localization;

namespace Tottepeta.Core.Recording;

/// <summary>
/// Stage1 収録のオーケストレーション。
/// キャプチャは画面変化時にしかフレームを出さないため、最新フレームを保持し 24fps の一定間隔でエンコーダへ書き込む。
/// 一時停止中はフレームも音声も捨て、タイムスタンプは一時停止時間を含まない。
/// カーソルは映像に焼き込まず、フレームごとの位置を <see cref="CursorTrack"/> に記録する（含めるかは書き出し時に選ぶ）。
/// 音声も入力ごとに別の WAV に録り、書き出し時に含める入力を選ぶ。
/// </summary>
public sealed class RecordingPipeline : IDisposable
{
    public const int Fps = 24;

    /// <summary>録画を始めるのに要る空き容量。4K の収録でも数分は続けられる量。</summary>
    public const long MinimumFreeBytesToStart = 1L << 30;

    /// <summary>録画中にこれを下回ったら止める。収録ファイルの確定と、書き出し前の作業に残す分。</summary>
    public const long MinimumFreeBytesWhileRecording = 300L << 20;

    private static readonly TimeSpan FreeSpaceCheckInterval = TimeSpan.FromSeconds(2);

    private readonly IScreenCapturer _capturer;
    private readonly IRecordingEncoder _encoder;
    private readonly ICursorStateSource? _cursor;
    private readonly IReadOnlyList<AudioInput> _audioInputs;
    private readonly RecordingClock _clock;
    private readonly CursorTrack _cursorTrack = new();
    private readonly Func<string, long?> _freeSpace;
    private Exception? _fault;

    private readonly object _frameGate = new();
    private byte[] _latest = [];
    private PixelPoint _latestOrigin;
    private bool _hasFrame;

    private readonly List<AudioTrackRecorder> _audioTracks = [];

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
        IReadOnlyList<AudioInput>? audio = null,
        RecordingClock? clock = null,
        Func<string, long?>? freeSpace = null)
    {
        _capturer = capturer;
        _encoder = encoder;
        _cursor = cursor;
        _audioInputs = audio ?? [];
        _clock = clock ?? new RecordingClock();
        _freeSpace = freeSpace ?? DriveFreeSpace;
        _capturer.TargetLost += (_, _) =>
        {
            Log.Info("録画対象が閉じられました");
            TargetLost?.Invoke(this, EventArgs.Empty);
        };
        _capturer.Failed += (_, ex) => Fail(ex);
    }

    public RecordingState State => _state;

    /// <summary>収録している映像の大きさ（<see cref="Start"/> 後）。</summary>
    public PixelSize VideoSize => _size;

    /// <summary>録音している入力ごとの WAV（<see cref="Start"/> 後）。落ちたときの復元に使う。</summary>
    public IReadOnlyList<RecordedAudioTrack> AudioTracks => [.. _audioTracks.Select(t => new RecordedAudioTrack(t.Input.Source, t.Path))];

    /// <summary>一時停止を除いた経過時間。</summary>
    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>録画対象が失われた（ウィンドウが閉じられた等）。呼び出し側で <see cref="Stop"/> すること。</summary>
    public event EventHandler? TargetLost;

    /// <summary>
    /// 録画を続けられなくなった（書き込みの失敗・空き容量の不足）。別スレッドから呼ばれる。
    /// 呼び出し側で <see cref="Stop"/> すること。それまでの分は Stop で確定する。
    /// </summary>
    public event EventHandler<Exception>? Faulted;

    /// <summary>録画を止める原因になった例外。無ければ null。</summary>
    public Exception? Fault => Volatile.Read(ref _fault);

    /// <param name="startPaused">
    /// 一時停止の状態で始める（キャプチャ・エンコーダ・音声は開いておき、<see cref="Resume"/> で録り始める）。
    /// 「自動で録画を開始する」を切ったときの待機に使う。開いておくので、押してから映り始めるまでの遅れが無い。
    /// </param>
    public void Start(CaptureTarget target, string outputPath, bool startPaused = false)
    {
        if (_state != RecordingState.Idle) throw new InvalidOperationException($"Cannot start from {_state}.");

        _outputPath = outputPath;
        if (_freeSpace(outputPath) is { } free && free < MinimumFreeBytesToStart)
            throw new LowDiskSpaceException(
                Strings.Format(Strings.Recording_LowDiskToStart, free >> 20, MinimumFreeBytesToStart >> 30));

        var initial = _capturer.Start(target, OnFrame);
        _size = initial.ToEven();
        if (_size.IsEmpty)
        {
            _capturer.Stop();
            throw new InvalidOperationException(Strings.Recording_AreaTooSmall);
        }
        _stride = _size.Width * 4;
        lock (_frameGate) _latest = new byte[_stride * _size.Height];

        _encoder.Open(outputPath, new RecordingFormat(_size.Width, _size.Height, Fps));
        if (_audioInputs.Count > 0) Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        foreach (var input in _audioInputs)
            _audioTracks.Add(new AudioTrackRecorder(input, AudioTrackPath(outputPath, input.Source)));
        _cursor?.Start();

        _running = true;
        _state = startPaused ? RecordingState.Paused : RecordingState.Recording;
        lock (_frameGate) if (_hasFrame && _state == RecordingState.Recording) _clock.Start();
        _pacer = new Thread(PacerLoop) { IsBackground = true, Name = "Tottepeta.Pacer", Priority = ThreadPriority.AboveNormal };
        _pacer.Start();
        foreach (var track in _audioTracks) track.Input.Capturer.Start(pcm => OnAudio(track, pcm));
    }

    /// <summary>映像ファイルの隣に置く、入力ごとの WAV の名前。</summary>
    public static string AudioTrackPath(string videoPath, AudioSource source) =>
        Path.ChangeExtension(videoPath, source == AudioSource.Microphone ? ".mic.wav" : ".system.wav");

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
        foreach (var track in _audioTracks) track.Input.Capturer.Stop();
        _capturer.Stop();
        _running = false;
        _pacer?.Join();
        _cursor?.Stop();
        try
        {
            _encoder.Close();
        }
        catch (Exception) when (_lastFrameIndex < 0)
        {
            // 1 コマも書いていない（録画開始を待つ間に取りやめた等）。確定するものが無いだけなので失敗にしない。
        }

        var duration = FrameTime(_lastFrameIndex + 1);
        var recorded = new List<RecordedAudioTrack>();
        foreach (var track in _audioTracks)
        {
            lock (track)
            {
                if (track.Failed) continue;
                try
                {
                    // 末尾で入力が途切れていた分（PC の音が鳴っていない等）も映像の長さまで無音で埋める。
                    WriteSilence(track, duration - BytesToTime(track.Writer.DataBytes, track.Format));
                    track.Writer.Dispose();
                }
                catch (Exception)
                {
                    // 音声を確定できなくても映像は残す（この入力は書き出しの選択肢に出さない）。
                    track.Failed = true;
                    continue;
                }
            }
            recorded.Add(new RecordedAudioTrack(track.Input.Source, track.Path));
        }
        return new RecordingResult(_outputPath, duration, _size, recorded, _cursor is null ? null : _cursorTrack);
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

    private void OnAudio(AudioTrackRecorder track, ReadOnlySpan<byte> pcm)
    {
        if (_state != RecordingState.Recording || !_clock.IsRunning || Fault is not null) return;
        lock (track)
        {
            if (track.Closed || track.Failed) return;
            try
            {
                WriteAudio(track, pcm);
            }
            catch (Exception ex)
            {
                // 収録スレッドへ例外を返すとプロセスごと落ちる。この入力は止め、録画も止めてもらう。
                track.Failed = true;
                try { track.Writer.Dispose(); } catch { }
                Fail(ex);
            }
        }
    }

    private void WriteAudio(AudioTrackRecorder track, ReadOnlySpan<byte> pcm)
    {
        // マイクは起動に1秒前後かかることがあり、PC の音は何も鳴っていない間データが来ない。
        // 音声トラックは常に t=0 から隙間なく並べ、映像クロックより遅れた分は無音で埋めて同期を保つ。
        var chunk = BytesToTime(pcm.Length, track.Format);
        var gap = _clock.Elapsed - chunk - BytesToTime(track.Writer.DataBytes, track.Format);
        if (gap > AudioGapTolerance) WriteSilence(track, gap);
        track.Writer.Write(pcm);
    }

    private static void WriteSilence(AudioTrackRecorder track, TimeSpan length)
    {
        var format = track.Format;
        long silence = (long)(length.TotalSeconds * format.BytesPerSecond) / format.BlockAlign * format.BlockAlign;
        if (silence <= 0) return;
        var zeros = new byte[Math.Min(silence, format.BytesPerSecond)];
        while (silence > 0)
        {
            int n = (int)Math.Min(silence, zeros.Length);
            track.Writer.Write(zeros.AsSpan(0, n));
            silence -= n;
        }
    }

    /// <summary>この程度までの遅れはバッファリングの揺らぎとして無視する。</summary>
    private static readonly TimeSpan AudioGapTolerance = TimeSpan.FromMilliseconds(60);

    private static TimeSpan BytesToTime(long bytes, AudioFormat format) =>
        TimeSpan.FromTicks(bytes * TimeSpan.TicksPerSecond / format.BytesPerSecond);

    private void PacerLoop()
    {
        try
        {
            RunPacer();
        }
        catch (Exception ex)
        {
            // GPU ドライバのエラー・ディスク満杯など。別スレッドの例外はプロセスごと落とすため、ここで受け止めて止めてもらう。
            Fail(ex);
        }
    }

    private void RunPacer()
    {
        var work = new byte[_stride * _size.Height];
        var frameDuration = TimeSpan.FromSeconds(1.0 / Fps);
        long nextSpaceCheck = 0;

        while (_running)
        {
            if (Environment.TickCount64 >= nextSpaceCheck)
            {
                nextSpaceCheck = Environment.TickCount64 + (long)FreeSpaceCheckInterval.TotalMilliseconds;
                if (_freeSpace(_outputPath) is { } free && free < MinimumFreeBytesWhileRecording)
                {
                    Fail(new LowDiskSpaceException(Strings.Recording_LowDiskStopped));
                    return;
                }
            }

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

    private void Fail(Exception ex)
    {
        if (Interlocked.CompareExchange(ref _fault, ex, null) is not null) return;
        Log.Error("録画を続けられなくなりました", ex);
        Faulted?.Invoke(this, ex);
    }

    /// <summary>出力先のドライブの空き容量。ネットワークパスなどで分からなければ null。</summary>
    private static long? DriveFreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception)
        {
            return null;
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
        foreach (var track in _audioTracks)
            lock (track)
            {
                try { track.Writer.Dispose(); } catch { /* 破棄時は握りつぶす */ }
            }
        foreach (var input in _audioInputs) input.Capturer.Dispose();
    }

    private sealed class AudioTrackRecorder(AudioInput input, string path)
    {
        public AudioInput Input { get; } = input;
        public string Path { get; } = path;
        public AudioFormat Format => Input.Capturer.Format;
        public WavFileWriter Writer { get; } = new(path, input.Capturer.Format);
        public bool Closed => !Writer.IsOpen;
        /// <summary>書き込みに失敗した。以後は書かず、録画結果にも含めない。</summary>
        public bool Failed { get; set; }
    }
}

/// <summary>ディスクの空き容量が足りず、録画を始められない・続けられない。<see cref="Exception.Message"/> はそのまま画面に出せる。</summary>
public sealed class LowDiskSpaceException(string message) : IOException(message);
