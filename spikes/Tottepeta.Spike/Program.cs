// M0 技術検証スパイク。UI に組み込む前に、各 Windows 実装を単体で動かして確認する。
//
//   probe                                   環境情報（WGC / HW エンコーダ / モニタ / ウィンドウ / ffmpeg）
//   record-monitor <秒> [--mic] [--out f]   プライマリモニタを録画
//   record-window <タイトル一部> <秒>        ウィンドウを録画
//   record-region <x> <y> <w> <h> <秒>       範囲を録画
//   export <入力> <mail|standard|hq> <出力> [--audio <wav>]   Stage2 書き出し
//   cursor-test <出力フォルダ>               合成素材でカーソル合成を確認
//   clipboard <ファイル>                     CF_HDROP でクリップボードへコピー
//   ※ record-* に --export-cursor <出力> を付けると、録画直後にカーソル付きで書き出す

using System.Diagnostics;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;
using Tottepeta.Core.Recording;
using Tottepeta.Windows.Audio;
using Tottepeta.Windows.Capture;
using Tottepeta.Windows.Cursor;
using Tottepeta.Windows.Encoding;
using Tottepeta.Windows.Export;
using Tottepeta.Windows.Shell;

CaptureTargetEnumerator.EnablePerMonitorDpiAwareness();

var tempRoot = Path.Combine(Path.GetTempPath(), "Tottepeta");
string Opt(string name, string fallback)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

switch (args.FirstOrDefault())
{
    case "probe":
        Console.WriteLine($"WGC supported     : {WgcScreenCapturer.IsSupported}");
        var hw = new MfHardwareEncoderProbe().Probe();
        Console.WriteLine($"HW H.264 encoder  : {hw.IsAvailable} ({hw.Name})");
        Console.WriteLine($"Microphone        : {MfMicrophoneCapturer.IsDeviceAvailable()}");
        Console.WriteLine($"ffmpeg            : {FfmpegLocator.Find() ?? "(not found)"}");
        foreach (var m in CaptureTargetEnumerator.Monitors()) Console.WriteLine($"Monitor           : {m.Name} {m.Bounds}");
        foreach (var w in CaptureTargetEnumerator.Windows().Take(15)) Console.WriteLine($"Window            : 0x{w.Handle:X} {w.Title}");
        return 0;

    case "record-monitor":
        return Record(CaptureTargetEnumerator.Monitors()[0], double.Parse(args[1]), args.Contains("--mic"));

    case "record-window":
        var win = CaptureTargetEnumerator.Windows().FirstOrDefault(w => w.Title.Contains(args[1], StringComparison.OrdinalIgnoreCase));
        if (win is null) { Console.Error.WriteLine("window not found"); return 1; }
        Console.WriteLine($"target: {win.Title}");
        return Record(win, double.Parse(args[2]), args.Contains("--mic"));

    case "record-region":
        var rect = new PixelRect(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]));
        var mon = CaptureTargetEnumerator.MonitorAt(rect.Origin);
        return Record(new CaptureTarget.Region(mon.Handle, mon.Bounds, rect.Intersect(mon.Bounds)), double.Parse(args[5]), args.Contains("--mic"));

    case "export":
        return await Export(args[1], args[2], args[3], Opt("--audio", "") is { Length: > 0 } wav ? [wav] : []);

    case "mic-test":
        foreach (var d in Vortice.MediaFoundation.MediaFactory.MFEnumAudioDeviceSources()) Console.WriteLine($"device: {d.FriendlyName}");
        using (var mic = new MfMicrophoneCapturer())
        {
            long bytes = 0; int peak = 0; var first = TimeSpan.Zero; var clock = Stopwatch.StartNew();
            mic.Start(pcm =>
            {
                if (bytes == 0) first = clock.Elapsed;
                bytes += pcm.Length;
                var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(pcm);
                foreach (var s in samples) peak = Math.Max(peak, Math.Abs((int)s));
            });
            Thread.Sleep(TimeSpan.FromSeconds(double.Parse(args[1])));
            mic.Stop();
            Console.WriteLine($"first data after {first.TotalMilliseconds:0}ms, {bytes / (double)mic.Format.BytesPerSecond:0.00}s of audio, peak={peak} ({20 * Math.Log10(Math.Max(peak, 1) / 32768.0):0.0} dBFS)");
        }
        return 0;

    case "cursor-test":
        return await CursorTest(args[1]);

    case "clipboard":
        new ClipboardFileWriter().CopyFile(args[1]);
        Console.WriteLine("copied (CF_HDROP)");
        return 0;

    default:
        Console.WriteLine("usage: probe | record-monitor | record-window | record-region | export | clipboard");
        return 1;
}

int Record(CaptureTarget target, double seconds, bool mic)
{
    var store = new TempRecordingStore(tempRoot);
    string output = Opt("--out", store.CreateSessionPath());
    List<AudioInput> audio = mic && MfMicrophoneCapturer.IsDeviceAvailable() ? [new AudioInput(AudioSource.Microphone, new MfMicrophoneCapturer())] : [];
    var cursor = new PollingCursorStateSource();

    using var pipeline = new RecordingPipeline(new WgcScreenCapturer(), new MfRecordingEncoder(), cursor, audio);
    var sw = Stopwatch.StartNew();
    pipeline.Start(target, output);
    Console.WriteLine($"recording {target.GetType().Name} for {seconds}s (audio={audio.Count}) ...");

    var cpuStart = Process.GetCurrentProcess().TotalProcessorTime;
    Thread.Sleep(TimeSpan.FromSeconds(seconds / 2));
    pipeline.Pause();
    Thread.Sleep(500); // 一時停止分は録画に含まれないこと
    pipeline.Resume();
    Thread.Sleep(TimeSpan.FromSeconds(seconds / 2));
    var cpu = Process.GetCurrentProcess().TotalProcessorTime - cpuStart;

    var result = pipeline.Stop();
    double cpuPercent = cpu.TotalSeconds / (seconds + 0.5) / Environment.ProcessorCount * 100;
    Console.WriteLine($"done: {result.TempFilePath}");
    Console.WriteLine($"  size={result.VideoSize} duration={result.Duration.TotalSeconds:0.00}s file={FileSizeText.Format(new FileInfo(result.TempFilePath).Length)} wall={sw.Elapsed.TotalSeconds:0.0}s cpu={cpuPercent:0.0}%");
    if (result.Cursor is { } track)
    {
        var vis = track.Samples.Where(x => x.Visible).ToList();
        Console.WriteLine($"  cursor: samples={track.Samples.Count} visible={vis.Count} clicks={track.Clicks.Count} shapeIds={string.Join(",", track.Samples.Select(x => x.ShapeId).Distinct())}");
        if (track.Samples.Count > 0)
            Console.WriteLine($"  cursor x=[{track.Samples.Min(x => x.Position.X)}..{track.Samples.Max(x => x.Position.X)}] y=[{track.Samples.Min(x => x.Position.Y)}..{track.Samples.Max(x => x.Position.Y)}]");
    }
    cursor.Dispose();

    if (Opt("--export-cursor", "") is { Length: > 0 } exportPath && result.Cursor is not null)
    {
        var ffmpeg = FfmpegLocator.Find()!;
        var trim = TrimRange.Full(result.Duration);
        var audioPaths = result.AudioTracks.Select(t => t.Path).ToList();
        var plan = new ExportPlanner().Plan(ExportPreset.Mail, trim.Duration, audioPaths.Count > 0 ? 1 : 0, result.VideoSize, null).Plan!;
        new FfmpegExportTranscoder(ffmpeg, Path.Combine(tempRoot, "work"))
            .ExportAsync(new ExportRequest(result.TempFilePath, result.VideoSize, audioPaths, exportPath, trim, plan, result.Cursor), null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine($"  exported with cursor: {exportPath}");
    }
    return 0;
}

async Task<int> Export(string input, string presetName, string output, IReadOnlyList<string> audioPaths)
{
    var ffmpeg = FfmpegLocator.Find() ?? throw new InvalidOperationException("ffmpeg not found");
    var preset = presetName switch { "mail" => ExportPreset.Mail, "standard" => ExportPreset.Standard, _ => ExportPreset.HighQuality };

    var probe = await ProbeDuration(ffmpeg, input);
    var trim = TrimRange.Full(probe.Duration);
    var result = new ExportPlanner().Plan(preset, trim.Duration, audioPaths.Count > 0 ? 2 : 0, probe.Size, null);
    if (!result.Fits) { Console.Error.WriteLine(result.ErrorMessage); return 2; }

    var plan = result.Plan!;
    Console.WriteLine($"plan: {plan.Mode} crf={plan.Crf} fps={plan.Fps} fallback={plan.Fallback?.VideoBitrateBps / 1000}kbps a={plan.AudioBitrateBps / 1000}kbps");
    var sw = Stopwatch.StartNew();
    var transcoder = new FfmpegExportTranscoder(ffmpeg, Path.Combine(tempRoot, "work"));
    int lastPct = -1;
    await transcoder.ExportAsync(new ExportRequest(input, probe.Size, audioPaths, Path.GetFullPath(output), trim, plan),
        new Progress<double>(p => { int pct = (int)(p * 100); if (pct / 10 != lastPct / 10) { lastPct = pct; Console.WriteLine($"  {pct}%"); } }),
        CancellationToken.None);
    Console.WriteLine($"exported: {output} {FileSizeText.Format(new FileInfo(output).Length)} ({new FileInfo(output).Length} bytes) in {sw.Elapsed.TotalSeconds:0.0}s");
    return 0;
}

// 合成素材（白い 640×360）＋合成した軌跡＋実際の矢印カーソルの形で、書き出し時のカーソル合成を確かめる。
async Task<int> CursorTest(string outDir)
{
    var ffmpeg = FfmpegLocator.Find() ?? throw new InvalidOperationException("ffmpeg not found");
    Directory.CreateDirectory(outDir);
    string src = Path.Combine(outDir, "cursor-src.mp4");
    var gen = Process.Start(new ProcessStartInfo(ffmpeg, $"-v error -y -f lavfi -i color=c=white:s=640x360:r=24:d=3 -pix_fmt yuv420p \"{src}\"") { UseShellExecute = false })!;
    await gen.WaitForExitAsync();

    var arrow = Tottepeta.Windows.Cursor.CursorShapeCapture.CaptureStandardArrow() ?? throw new InvalidOperationException("arrow capture failed");
    Console.WriteLine($"arrow: {arrow.Width}x{arrow.Height} hotspot={arrow.Hotspot}");
    var track = new Tottepeta.Core.Cursor.CursorTrack();
    for (int k = 0; k < 72; k++)
    {
        var t = TimeSpan.FromTicks(k * TimeSpan.TicksPerSecond / 24);
        var pos = new PixelPoint(100 + k * 5, 100 + k * 2);
        var clicks = k == 24 ? new[] { new Tottepeta.Core.Cursor.ClickEvent(pos, t) } : [];
        track.Record(t, new Tottepeta.Core.Cursor.CursorSnapshot(pos, true, clicks, t, arrow), default);
    }

    var trim = new TrimRange(TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2.5));
    var transcoder = new FfmpegExportTranscoder(ffmpeg, Path.Combine(tempRoot, "work"));
    foreach (var preset in new[] { ExportPreset.Mail, ExportPreset.HighQuality })
    {
        var plan = new ExportPlanner().Plan(preset, trim.Duration, 0, new PixelSize(640, 360), null).Plan!;
        string output = Path.Combine(outDir, $"cursor-{preset.Kind}.mp4");
        await transcoder.ExportAsync(new ExportRequest(src, new PixelSize(640, 360), [], output, trim, plan, track), null, CancellationToken.None);
        Console.WriteLine($"exported {output} {FileSizeText.Format(new FileInfo(output).Length)}");
    }
    return 0;
}

static async Task<(TimeSpan Duration, PixelSize Size)> ProbeDuration(string ffmpeg, string input)
{
    // スパイク用：ffprobe で長さとサイズを得る（アプリでは RecordingResult が持っている）。
    var ffprobe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, "ffprobe.exe");
    var psi = new ProcessStartInfo(ffprobe, $"-v error -select_streams v:0 -show_entries stream=width,height:format=duration -of csv=p=0 \"{input}\"")
    { RedirectStandardOutput = true, UseShellExecute = false };
    using var p = Process.Start(psi)!;
    var lines = (await p.StandardOutput.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var wh = lines[0].Split(',');
    return (TimeSpan.FromSeconds(double.Parse(lines[1], System.Globalization.CultureInfo.InvariantCulture)), new PixelSize(int.Parse(wh[0]), int.Parse(wh[1])));
}
