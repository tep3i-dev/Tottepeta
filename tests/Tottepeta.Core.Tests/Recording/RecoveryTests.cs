using System.Buffers.Binary;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;
using Tottepeta.Core.Recording;

namespace Tottepeta.Core.Tests.Recording;

public class RecoveryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "tottepeta-recovery-" + Guid.NewGuid().ToString("N"));

    public RecoveryTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string Video(string name, int bytes = 10)
    {
        string path = Path.Combine(_dir, name + ".mp4");
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    private static RecordingManifest Manifest(DateTime started, int pid = 1234, IReadOnlyList<RecordedAudioTrack>? audio = null) =>
        new(1280, 720, 1.5, audio ?? [], started, pid, started.AddMinutes(-1), TimeSpan.FromSeconds(4));

    [Fact]
    public void Manifest_RoundTrips()
    {
        string video = Video("a");
        var audio = new[] { new RecordedAudioTrack(AudioSource.SystemAudio, Path.ChangeExtension(video, ".system.wav")) };
        var m = Manifest(new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc), audio: audio) with { Completed = true };
        m.Save(video);

        var loaded = RecordingManifest.TryLoad(video);
        Assert.NotNull(loaded);
        Assert.Equal(m.Width, loaded.Width);
        Assert.Equal(m.Elapsed, loaded.Elapsed);
        Assert.True(loaded.Completed);
        Assert.Equal(audio, loaded.AudioTracks);
        Assert.False(File.Exists(RecordingManifest.PathFor(video) + ".tmp"));
    }

    [Fact]
    public void TryLoad_BrokenOrMissing_IsNull()
    {
        string video = Video("b");
        Assert.Null(RecordingManifest.TryLoad(video));
        File.WriteAllText(RecordingManifest.PathFor(video), "{ broken");
        Assert.Null(RecordingManifest.TryLoad(video));
    }

    [Fact]
    public void FindRecoverable_SkipsRunningEmptyAndOrphans_NewestFirst()
    {
        var t0 = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);
        string older = Video("older");
        Manifest(t0).Save(older);
        string newer = Video("newer");
        Manifest(t0.AddMinutes(5)).Save(newer);
        string running = Video("running");
        Manifest(t0.AddMinutes(9), pid: 42).Save(running);
        string empty = Video("empty", bytes: 0);
        Manifest(t0.AddMinutes(7)).Save(empty);
        Manifest(t0).Save(Path.Combine(_dir, "no-video.mp4")); // 映像が無い記録

        var store = new TempRecordingStore(_dir);
        var found = store.FindRecoverable((pid, _) => pid == 42);

        Assert.Equal([newer, older], found.Select(f => f.VideoPath));
    }

    [Fact]
    public void Delete_AlsoRemovesTheManifest()
    {
        string video = Video("c");
        Manifest(DateTime.UtcNow).Save(video);
        var store = new TempRecordingStore(_dir);
        store.Delete(new RecordingResult(video, TimeSpan.FromSeconds(1), new PixelSize(2, 2), []));
        Assert.Empty(Directory.EnumerateFiles(_dir));
    }

    [Fact]
    public void ToResult_DropsMissingAudioAndCursor()
    {
        string video = Video("d");
        string wav = Path.ChangeExtension(video, ".mic.wav");
        File.WriteAllBytes(wav, new byte[44]);
        var m = Manifest(DateTime.UtcNow, audio: [new(AudioSource.Microphone, wav), new(AudioSource.SystemAudio, Path.ChangeExtension(video, ".system.wav"))]);

        var result = m.ToResult(video, TimeSpan.FromSeconds(3));

        Assert.Equal(TimeSpan.FromSeconds(3), result.Duration);
        Assert.Equal(new PixelSize(1280, 720), result.VideoSize);
        Assert.Equal(1.5, result.DisplayScale);
        Assert.Null(result.Cursor);
        Assert.Single(result.AudioTracks);
    }

    [Fact]
    public void WavRepair_FixesSizesOfAnUnclosedFile()
    {
        string path = Path.Combine(_dir, "x.system.wav");
        var format = new AudioFormat(48_000, 2);
        // 閉じずに落ちた状態：ヘッダの長さは 0 のまま、データだけ書かれている。
        new WavFileWriter(path, format).Dispose();
        using (var stream = new FileStream(path, FileMode.Append)) stream.Write(new byte[4 * 1000 + 3]); // 端数は切り捨てられること

        Assert.True(WavFileWriter.Repair(path));

        var bytes = File.ReadAllBytes(path);
        Assert.Equal(4000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)));
        Assert.Equal(4000u + 36, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
    }

    [Fact]
    public void WavRepair_IgnoresOtherFiles()
    {
        string path = Path.Combine(_dir, "y.wav");
        File.WriteAllBytes(path, new byte[100]);
        Assert.False(WavFileWriter.Repair(path));
    }

    [Theory]
    [InlineData("  Duration: 00:00:04.00, start: 0.000000, bitrate: 3511 kb/s", 4.0)]
    [InlineData("Input #0\n  Duration: 01:02:03.50, start: 0", 3723.5)]
    public void FfmpegDuration_Parses(string output, double seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), FfmpegDuration.Parse(output));

    [Fact]
    public void FfmpegDuration_NotAvailable_IsNull() =>
        Assert.Null(FfmpegDuration.Parse("  Duration: N/A, bitrate: N/A"));
}
