using System.Diagnostics;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;

namespace Tottepeta.Windows.Export;

/// <summary>
/// Stage2：同梱の ffmpeg を子プロセスとして起動して書き出す。録画の映像は Media Foundation でデコードしてパイプで渡す（<see cref="RawVideoFeed"/>）。
/// 上限のあるプリセットは、書き出した実際の容量を確かめ、超えていれば作り直す（見積もりが外れても上限は必ず守る）。
/// libx264 は上限から逆算した2パスで、2パスの無いエンコーダは実測に合わせて画質の段階を下げて作り直す。
/// </summary>
public sealed class FfmpegExportTranscoder : IExportTranscoder, IExportAnalyzer
{
    /// <summary>2パスでも上限を超えたときの作り直しで、ビットレートに掛ける余裕。</summary>
    private const double RetryMargin = 0.97;

    /// <summary>画質の段階を下げての作り直しの回数の上限（2パスの無いエンコーダ）。</summary>
    private const int MaxLevelRetries = 3;

    private const int StderrTailLines = 40;

    private readonly string _ffmpegPath;
    private readonly string _workDirectory;
    private readonly VideoEncoder _encoder;
    private readonly string _aacEncoder;

    /// <param name="encoder">この ffmpeg で使うエンコーダ（<see cref="FfmpegProbe"/> で確かめたもの）。解析に使う。</param>
    /// <param name="aacEncoder">この ffmpeg で使う AAC エンコーダ（<see cref="FfmpegProbe"/> で確かめたもの）。</param>
    public FfmpegExportTranscoder(string ffmpegPath, string workDirectory, VideoEncoder encoder = VideoEncoder.X264,
        string aacEncoder = FfmpegArguments.DefaultAacEncoder)
    {
        _ffmpegPath = ffmpegPath;
        _workDirectory = workDirectory;
        _encoder = encoder;
        _aacEncoder = aacEncoder;
    }

    public VideoEncoder Encoder => _encoder;

    public async Task ExportAsync(ExportRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_workDirectory);
        string passLog = Path.Combine(_workDirectory, "pass-" + Guid.NewGuid().ToString("N")[..8]);
        // 書き出し途中のファイルを保存先に残さないよう、一時名で書いてから置き換える。
        string partial = request.OutputPath + ".part";

        // カーソルを含める場合は、位置のコマンドファイルを作業ディレクトリに置く（ffmpeg からは相対名で参照）。
        string? cursorFile = null;
        if (request.Cursor is not null)
        {
            cursorFile = Path.GetFileName(passLog) + "-cursor.txt";
            await File.WriteAllTextAsync(Path.Combine(_workDirectory, cursorFile), CursorLayer.SendCmdScript(request.Cursor, request.Trim), cancellationToken);
        }

        var video = new RawVideoFeed(request.SourcePath, request.SourceSize, request.Trim);
        try
        {
            var plan = request.Plan;
            bool retriedTwoPass = false;
            int levelRetries = 0;
            while (true)
            {
                var passes = FfmpegArguments.Build(video.PipePath, request.SourceSize, request.AudioPaths, partial, request.Trim, plan, passLog, "NUL", cursorFile, request.Crop, _aacEncoder);
                for (int i = 0; i < passes.Count; i++)
                {
                    int passIndex = i;
                    await RunAsync(passes[i], video, request, t => progress?.Report(
                        FfmpegProgressParser.OverallProgress(passIndex, passes.Count, t, request.Trim.Duration)), cancellationToken);
                }

                long size = new FileInfo(partial).Length;
                if (plan.MaxBytes is not { } max || size <= max) break;

                // 上限を超えた：画質基準なら2パスへ、2パスでも超えたら実測に合わせて1度だけ絞り直す。
                // 2パスの無いエンコーダは、実測との比から必要な段数だけ画質を下げる。
                if (plan.Fallback is { } fallback) plan = fallback;
                else if (plan.Mode == ExportEncodeMode.TwoPassVbr && !retriedTwoPass)
                {
                    plan = plan with { VideoBitrateBps = (long)(plan.VideoBitrateBps * (max / (double)size) * RetryMargin) };
                    retriedTwoPass = true;
                }
                else if (!EncoderSettings.SupportsTwoPass(plan.Encoder) && levelRetries < MaxLevelRetries)
                {
                    int steps = Math.Max(1, (int)Math.Ceiling(Math.Log(size / (max * RetryMargin)) / Math.Log(EncoderSettings.LevelStepFactor(plan.Encoder))));
                    if (plan.Crf + steps > EncoderSettings.MaxLevel) throw new ExportFailedException(ExportPlanner.TooLongMessage) { IsTooLong = true };
                    plan = plan with { Crf = plan.Crf + steps };
                    levelRetries++;
                }
                else throw new ExportFailedException(ExportPlanner.TooLongMessage) { IsTooLong = true };
            }

            File.Move(partial, request.OutputPath, overwrite: true);
            progress?.Report(1.0);
        }
        finally
        {
            TryDelete(partial);
            foreach (var f in Directory.EnumerateFiles(_workDirectory, Path.GetFileName(passLog) + "*"))
                TryDelete(f);
        }
    }

    private Task RunAsync(IReadOnlyList<string> args, RawVideoFeed video, ExportRequest request, Action<TimeSpan> onOutTime, CancellationToken ct) =>
        RunAsync(args, video, request.Cursor is { } track ? stdin => FeedCursorSprites(stdin, track, request.Trim, ct) : null, onOutTime, ct);

    /// <summary>ffmpeg を 1 回起動し、録画の映像（と、あればカーソルのスプライト）を流しながら終わるのを待つ。</summary>
    private async Task RunAsync(IReadOnlyList<string> args, RawVideoFeed video, Action<Stream>? stdinFeed, Action<TimeSpan> onOutTime, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(_ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = stdinFeed is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _workDirectory,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        var stderrTail = new Queue<string>();
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderrTail)
            {
                stderrTail.Enqueue(e.Data);
                if (stderrTail.Count > StderrTailLines) stderrTail.Dequeue();
            }
        };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null && FfmpegProgressParser.TryParseOutTime(e.Data, out var t)) onOutTime(t);
        };

        // ffmpeg が映像の入力を開く時点で待ち受けている必要があるので、起動の前にパイプを作る。
        var pipe = video.CreatePipe();
        try
        {
            if (!process.Start()) throw new ExportFailedException(Strings.Export_StartFailed);
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

        using var videoCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task videoFeeding = video.RunAsync(pipe, videoCts.Token);
        Task feeding = stdinFeed is not null
            ? Task.Run(() => stdinFeed(process.StandardInput.BaseStream), CancellationToken.None)
            : Task.CompletedTask;

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            await SettleAsync(videoFeeding);
            throw;
        }
        // ffmpeg が映像のパイプを開かずに終わった（引数の誤りなど）ときに、待ち受けを止める。
        videoCts.Cancel();
        await feeding;
        var videoError = await SettleAsync(videoFeeding);

        string Diagnostics(string[] lines) =>
            $"ffmpeg {string.Join(' ', args)}{Environment.NewLine}終了コード {process.ExitCode}{Environment.NewLine}{string.Join(Environment.NewLine, lines)}";
        string[] tail;
        lock (stderrTail) tail = [.. stderrTail];

        // 録画を読めずに途中でパイプを閉じると、ffmpeg はそこまでの映像で正常に終わってしまう。終了コードより先に確かめる。
        if (videoError is not null)
            throw new ExportFailedException(Strings.Export_ReadFailed, $"{videoError}{Environment.NewLine}{Diagnostics(tail)}")
            {
                Reason = videoError is InvalidDataException ? videoError.Message : Strings.Format(Strings.Export_MediaFoundationError, videoError.HResult),
            };

        if (process.ExitCode != 0)
            throw new ExportFailedException(Strings.Export_Failed, Diagnostics(tail)) { Reason = ExportFailedException.PickReason(tail) };
    }

    /// <summary>
    /// 映像を流し終えるのを待ち、録画を読めなかったときの例外を返す。ffmpeg が先に閉じた・中断した・開かなかった
    /// （IOException・OperationCanceledException）は ffmpeg の終了コードの側で扱うので null にする。
    /// </summary>
    private static async Task<Exception?> SettleAsync(Task feeding)
    {
        try
        {
            await feeding;
            return null;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }

    /// <summary>カーソルのスプライトを rawvideo（BGRA）で標準入力へ流す。書き終えたら閉じて入力の終わりを知らせる。</summary>
    private static void FeedCursorSprites(Stream stdin, CursorTrack track, TrimRange trim, CancellationToken ct)
    {
        var renderer = new CursorOverlayRenderer();
        var sprite = new byte[CursorLayer.SpriteSize * CursorLayer.SpriteSize * 4];
        try
        {
            int frames = CursorLayer.FrameCount(trim);
            for (int k = 0; k < frames && !ct.IsCancellationRequested; k++)
            {
                CursorLayer.RenderSprite(track, CursorLayer.SourceTime(trim, k), sprite, renderer);
                stdin.Write(sprite);
            }
        }
        catch (IOException)
        {
            // ffmpeg が先に終了した（失敗・中断）。終了コードの側で扱う。
        }
        finally
        {
            try { stdin.Dispose(); } catch (IOException) { }
        }
    }

    public async Task<ComplexityProfile> AnalyzeAsync(string sourcePath, PixelSize sourceSize, PixelRect? crop, PixelSize outputSize, TimeSpan duration,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_workDirectory);
        string stats = Path.Combine(_workDirectory, "analysis-" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        try
        {
            var video = new RawVideoFeed(sourcePath, sourceSize, TrimRange.Full(duration));
            var args = FfmpegArguments.BuildAnalysis(video.PipePath, sourceSize, crop, outputSize, stats, "NUL", _encoder);
            await RunAsync(args, video, stdinFeed: null, t => progress?.Report(Math.Clamp(t / duration, 0, 1)), cancellationToken);
            return ComplexityProfile.Parse(await File.ReadAllLinesAsync(stats, cancellationToken), outputSize);
        }
        finally
        {
            TryDelete(stats);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
