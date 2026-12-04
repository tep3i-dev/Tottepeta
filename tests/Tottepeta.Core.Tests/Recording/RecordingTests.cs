using Tottepeta.Core.Capture;
using Tottepeta.Core.Recording;

namespace Tottepeta.Core.Tests.Recording;

public class RecordingClockTests
{
    private TimeSpan _now;

    [Fact]
    public void Elapsed_ExcludesPausedTime()
    {
        var clock = new RecordingClock(() => _now);

        clock.Start();
        _now = TimeSpan.FromSeconds(3);
        clock.Pause();
        _now = TimeSpan.FromSeconds(10);
        Assert.Equal(TimeSpan.FromSeconds(3), clock.Elapsed);

        clock.Start();
        _now = TimeSpan.FromSeconds(12);
        Assert.Equal(TimeSpan.FromSeconds(5), clock.Elapsed);
    }

    [Fact]
    public void StartTwice_DoesNotResetOrigin()
    {
        var clock = new RecordingClock(() => _now);
        clock.Start();
        _now = TimeSpan.FromSeconds(2);
        clock.Start();
        _now = TimeSpan.FromSeconds(4);
        Assert.Equal(TimeSpan.FromSeconds(4), clock.Elapsed);
    }
}

public class TempRecordingStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "Tottepeta.Tests." + Guid.NewGuid().ToString("N"));

    [Fact]
    public void CleanupExpired_DeletesOnlyFilesOlderThan24Hours()
    {
        var store = new TempRecordingStore(_dir);
        var oldFile = store.CreateSessionPath();
        var newFile = Path.Combine(_dir, "new.mp4");
        File.WriteAllText(oldFile, "x");
        File.WriteAllText(newFile, "x");
        var now = DateTime.UtcNow;
        File.SetLastWriteTimeUtc(oldFile, now - TimeSpan.FromHours(25));
        File.SetLastWriteTimeUtc(newFile, now - TimeSpan.FromHours(23));

        Assert.Equal(1, store.CleanupExpired(now));
        Assert.False(File.Exists(oldFile));
        Assert.True(File.Exists(newFile));
    }

    [Fact]
    public void Delete_RemovesVideoAndAllItsWavs_ButNotOtherRecordings()
    {
        var store = new TempRecordingStore(_dir);
        var video = store.CreateSessionPath();
        var other = store.CreateSessionPath();
        string mic = RecordingPipeline.AudioTrackPath(video, AudioSource.Microphone);
        string system = RecordingPipeline.AudioTrackPath(video, AudioSource.SystemAudio); // 録画結果から外れた WAV
        foreach (var f in new[] { video, other, mic, system }) File.WriteAllText(f, "x");

        var result = new RecordingResult(video, TimeSpan.FromSeconds(1), new PixelSize(2, 2), [new RecordedAudioTrack(AudioSource.Microphone, mic)]);
        Assert.Equal(3, store.Delete(result));
        Assert.False(File.Exists(video));
        Assert.False(File.Exists(mic));
        Assert.False(File.Exists(system));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Delete_IgnoresFilesOutsideTheStore()
    {
        var store = new TempRecordingStore(_dir);
        string outside = Path.Combine(_dir, "sub", "rec.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        File.WriteAllText(outside, "x");

        Assert.Equal(0, store.Delete(new RecordingResult(outside, TimeSpan.Zero, new PixelSize(2, 2), [])));
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void CleanupExpired_MissingDirectory_IsNoop()
    {
        Assert.Equal(0, new TempRecordingStore(_dir).CleanupExpired(DateTime.UtcNow));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}

public class RecordingPipelineTests
{
    private sealed class FakeCapturer : IScreenCapturer
    {
        public CapturedFrameHandler? Handler;
        public PixelSize Size = new(33, 21); // 奇数サイズ → 偶数に切り下げられること
        public event EventHandler? TargetLost { add { } remove { } }
        public event EventHandler<Exception>? Failed;
        public void Fail(Exception ex) => Failed?.Invoke(this, ex);
        public PixelSize Start(CaptureTarget target, CapturedFrameHandler onFrame) { Handler = onFrame; return Size; }
        public void Stop() { }
        public void Dispose() { }

        public void Emit(byte value)
        {
            var px = new byte[Size.Width * 4 * Size.Height];
            Array.Fill(px, value);
            Handler!(new CapturedFrame(px, Size.Width, Size.Height, Size.Width * 4, default));
        }
    }

    private sealed class FakeEncoder : IRecordingEncoder
    {
        public RecordingFormat? Format;
        public readonly List<(TimeSpan Ts, TimeSpan Dur, byte First)> Frames = [];
        public bool Closed;
        public void Open(string outputPath, RecordingFormat format) => Format = format;
        public void WriteVideoFrame(ReadOnlySpan<byte> bgra, int stride, TimeSpan ts, TimeSpan dur) { lock (Frames) Frames.Add((ts, dur, bgra[0])); }
        public void Close() => Closed = true;
        public void Dispose() { }
    }

    [Fact]
    public void WritesContiguousFramesAt24Fps_AndExcludesPause()
    {
        var now = TimeSpan.Zero;
        var clock = new RecordingClock(() => now);
        var capturer = new FakeCapturer();
        var encoder = new FakeEncoder();
        using var pipeline = new RecordingPipeline(capturer, encoder, clock: clock);

        pipeline.Start(new CaptureTarget.Monitor(1, new PixelRect(0, 0, 33, 21), "m"), "out.mp4");
        Assert.Equal(32, encoder.Format!.Width);
        Assert.Equal(20, encoder.Format.Height);
        Assert.Equal(24, encoder.Format.Fps);

        // 処理が追いつかない間の飛んだフレームは直前フレームの表示時間延長にまとめられるため、枚数ではなく終端時刻で見る。
        TimeSpan End() { lock (encoder.Frames) return encoder.Frames.Count == 0 ? TimeSpan.Zero : encoder.Frames[^1].Ts + encoder.Frames[^1].Dur; }
        static TimeSpan FrameEnd(long frames) => TimeSpan.FromTicks(frames * TimeSpan.TicksPerSecond / 24);

        capturer.Emit(7);                      // 最初のフレームで t=0
        now = TimeSpan.FromSeconds(1);
        SpinUntil(() => End() >= FrameEnd(25));

        pipeline.Pause();
        now = TimeSpan.FromSeconds(30);        // 一時停止中の29秒は録画に含めない
        Thread.Sleep(50);
        var endAtPause = End();
        pipeline.Resume();
        now = TimeSpan.FromSeconds(31);
        SpinUntil(() => End() >= FrameEnd(49));

        var result = pipeline.Stop();
        Assert.True(encoder.Closed);
        Assert.Equal(FrameEnd(25), endAtPause);

        // タイムスタンプ＋表示時間が隙間なく連続し、一時停止分が含まれない。
        var expected = TimeSpan.Zero;
        foreach (var f in encoder.Frames)
        {
            Assert.Equal(expected, f.Ts);
            expected = f.Ts + f.Dur;
            Assert.Equal(7, f.First);
        }
        Assert.InRange(result.Duration.TotalSeconds, 2.0, 2.1);
    }

    private sealed class FailingEncoder(int failAt) : IRecordingEncoder
    {
        public int Written;
        public TimeSpan End;
        public bool Closed;
        public void Open(string outputPath, RecordingFormat format) { }
        public void WriteVideoFrame(ReadOnlySpan<byte> bgra, int stride, TimeSpan ts, TimeSpan dur)
        {
            if (Written == failAt) throw new IOException("disk full");
            Written++;
            End = ts + dur;
        }
        public void Close() => Closed = true;
        public void Dispose() { }
    }

    private static readonly CaptureTarget AnyMonitor = new CaptureTarget.Monitor(1, new PixelRect(0, 0, 33, 21), "m");

    [Fact]
    public void WriteFailure_OnPacerThread_IsReportedAndStopKeepsWhatWasRecorded()
    {
        var now = TimeSpan.Zero;
        var capturer = new FakeCapturer();
        var encoder = new FailingEncoder(failAt: 3);
        using var pipeline = new RecordingPipeline(capturer, encoder, clock: new RecordingClock(() => now), freeSpace: _ => null);
        using var faulted = new ManualResetEventSlim();
        pipeline.Faulted += (_, _) => faulted.Set();

        pipeline.Start(AnyMonitor, "out.mp4");
        capturer.Emit(1);
        for (int i = 1; i <= 5 && !faulted.IsSet; i++)
        {
            now = TimeSpan.FromSeconds(i / 24.0);
            Thread.Sleep(20);
        }

        Assert.True(faulted.Wait(TimeSpan.FromSeconds(5)));
        Assert.IsType<IOException>(pipeline.Fault);
        var result = pipeline.Stop();
        Assert.True(encoder.Closed);
        Assert.Equal(3, encoder.Written);
        Assert.Equal(encoder.End, result.Duration); // 書けたフレームの終端まで。失敗したフレームは含めない
    }

    [Fact]
    public void StartPaused_WritesNothingUntilResumed()
    {
        var now = TimeSpan.Zero;
        var capturer = new FakeCapturer();
        var encoder = new FakeEncoder();
        using var pipeline = new RecordingPipeline(capturer, encoder, clock: new RecordingClock(() => now), freeSpace: _ => null);

        pipeline.Start(AnyMonitor, "out.mp4", startPaused: true);
        capturer.Emit(1);
        now = TimeSpan.FromSeconds(1);
        Thread.Sleep(50);
        Assert.Equal(RecordingState.Paused, pipeline.State);
        Assert.Equal(TimeSpan.Zero, pipeline.Elapsed);
        lock (encoder.Frames) Assert.Empty(encoder.Frames);

        pipeline.Resume();
        now = TimeSpan.FromSeconds(1.5);
        for (int i = 0; i < 100; i++)
        {
            lock (encoder.Frames) if (encoder.Frames.Count > 0) break;
            Thread.Sleep(10);
        }
        var result = pipeline.Stop();
        lock (encoder.Frames) Assert.Equal(TimeSpan.Zero, encoder.Frames[0].Ts); // 待機した 1 秒は含めない
        Assert.True(result.Duration > TimeSpan.Zero && result.Duration <= TimeSpan.FromSeconds(0.55));
    }

    private sealed class NoSamplesEncoder : IRecordingEncoder
    {
        public void Open(string outputPath, RecordingFormat format) { }
        public void WriteVideoFrame(ReadOnlySpan<byte> bgra, int stride, TimeSpan ts, TimeSpan dur) { }
        public void Close() => throw new InvalidOperationException("no samples processed");
        public void Dispose() { }
    }

    [Fact]
    public void StopBeforeAnyFrame_DoesNotFail_WhenEncoderCannotFinalizeAnEmptyFile()
    {
        using var pipeline = new RecordingPipeline(new FakeCapturer(), new NoSamplesEncoder(), clock: new RecordingClock(() => TimeSpan.Zero), freeSpace: _ => null);
        pipeline.Start(AnyMonitor, "out.mp4", startPaused: true);
        var result = pipeline.Stop();
        Assert.Equal(TimeSpan.Zero, result.Duration);
    }

    [Fact]
    public void CaptureFailure_IsReportedAsFault_AndStopKeepsTheRecording()
    {
        var now = TimeSpan.Zero;
        var capturer = new FakeCapturer();
        var encoder = new FakeEncoder();
        using var pipeline = new RecordingPipeline(capturer, encoder, clock: new RecordingClock(() => now), freeSpace: _ => null);
        Exception? reported = null;
        pipeline.Faulted += (_, ex) => reported = ex;

        pipeline.Start(AnyMonitor, "out.mp4");
        capturer.Emit(1);
        var error = new InvalidOperationException("device removed");
        capturer.Fail(error);

        Assert.Same(error, reported);
        Assert.Same(error, pipeline.Fault);
        pipeline.Stop();
        Assert.True(encoder.Closed);
    }

    [Fact]
    public void Start_RefusesWhenDiskIsAlmostFull()
    {
        var capturer = new FakeCapturer();
        using var pipeline = new RecordingPipeline(capturer, new FakeEncoder(), freeSpace: _ => RecordingPipeline.MinimumFreeBytesToStart - 1);

        Assert.Throws<LowDiskSpaceException>(() => pipeline.Start(AnyMonitor, "out.mp4"));
        Assert.Null(capturer.Handler); // キャプチャを起動しない
        Assert.Equal(RecordingState.Idle, pipeline.State);
    }

    [Fact]
    public void RunningOutOfDiskSpace_StopsRecording()
    {
        long free = long.MaxValue;
        var capturer = new FakeCapturer();
        using var pipeline = new RecordingPipeline(capturer, new FakeEncoder(), freeSpace: _ => Interlocked.Read(ref free));
        using var faulted = new ManualResetEventSlim();
        pipeline.Faulted += (_, _) => faulted.Set();

        pipeline.Start(AnyMonitor, "out.mp4");
        capturer.Emit(1);
        Interlocked.Exchange(ref free, RecordingPipeline.MinimumFreeBytesWhileRecording - 1);

        Assert.True(faulted.Wait(TimeSpan.FromSeconds(5)));
        Assert.IsType<LowDiskSpaceException>(pipeline.Fault);
        pipeline.Stop();
    }

    private sealed class FakeAudio : IAudioCapturer
    {
        public AudioDataHandler? Handler;
        public AudioFormat Format { get; } = new(48_000, 1);
        public void Start(AudioDataHandler onData) => Handler = onData;
        public void Stop() { }
        public void Dispose() { }
    }

    [Fact]
    public void LateMicrophone_IsPaddedWithSilence_SoAudioStaysOnVideoClock()
    {
        string dir = Path.Combine(Path.GetTempPath(), "Tottepeta.Tests." + Guid.NewGuid().ToString("N"));
        try
        {
            var now = TimeSpan.Zero;
            var capturer = new FakeCapturer();
            var mic = new FakeAudio();
            var encoder = new FakeEncoder();
            var result = RecordWith(capturer, encoder, mic, Path.Combine(dir, "rec.mp4"), () => now, handler =>
            {
                capturer.Emit(1);

                // マイクの最初のデータが録画開始 1.1 秒後に 0.1 秒分届く → 1.0 秒分の無音の後に置かれる。
                now = TimeSpan.FromSeconds(1.1);
                var chunk = new byte[mic.Format.BytesPerSecond / 10];
                Array.Fill(chunk, (byte)5);
                handler(chunk);

                // 間隔どおりに届いた次のデータには無音を挟まない。
                now = TimeSpan.FromSeconds(1.2);
                handler(chunk);

                // 映像はここまで進んだが、音声は途切れた → 末尾は映像の長さまで無音で埋める。
                now = TimeSpan.FromSeconds(2);
                SpinUntil(() => encoder.Frames.Count > 0 && encoder.Frames[^1].Ts + encoder.Frames[^1].Dur >= TimeSpan.FromSeconds(2));
            });

            var track = Assert.Single(result.AudioTracks);
            Assert.Equal(AudioSource.Microphone, track.Source);
            Assert.Equal(Path.Combine(dir, "rec.mic.wav"), track.Path);

            var pcm = File.ReadAllBytes(track.Path).AsSpan(44);
            int bps = mic.Format.BytesPerSecond;
            Assert.False(pcm[..bps].ContainsAnyExcept((byte)0));                // 0.0〜1.0 秒：無音
            Assert.False(pcm.Slice(bps, bps / 5).ContainsAnyExcept((byte)5));   // 1.0〜1.2 秒：実データ
            var tail = pcm[(bps + bps / 5)..];
            Assert.False(tail.ContainsAnyExcept((byte)0));                       // 残りは無音
            Assert.Equal(result.Duration.TotalSeconds, pcm.Length / (double)bps, precision: 3);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static RecordingResult RecordWith(
        FakeCapturer capturer, FakeEncoder encoder, FakeAudio mic, string output, Func<TimeSpan> now, Action<AudioDataHandler> during)
    {
        using var pipeline = new RecordingPipeline(capturer, encoder, audio: [new AudioInput(AudioSource.Microphone, mic)], clock: new RecordingClock(now));
        pipeline.Start(new CaptureTarget.Monitor(1, new PixelRect(0, 0, 33, 21), "m"), output);
        during(mic.Handler!);
        return pipeline.Stop();
    }

    private static void SpinUntil(Func<bool> condition)
    {
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), "timed out");
    }
}
