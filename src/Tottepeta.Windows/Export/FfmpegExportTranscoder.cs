using System.Diagnostics;
using Tottepeta.Core.Cursor;
using Tottepeta.Core.Export;

namespace Tottepeta.Windows.Export;

/// <summary>Stage2：同梱の ffmpeg を子プロセスとして起動して書き出す。</summary>
public sealed class FfmpegExportTranscoder : IExportTranscoder
{
    private const int StderrTailLines = 40;

    private readonly string _ffmpegPath;
    private readonly string _workDirectory;

    public FfmpegExportTranscoder(string ffmpegPath, string workDirectory)
    {
        _ffmpegPath = ffmpegPath;
        _workDirectory = workDirectory;
    }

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

        var passes = FfmpegArguments.Build(request.SourcePath, request.AudioPaths, partial, request.Trim, request.Plan, passLog, "NUL", cursorFile);
        try
        {
            for (int i = 0; i < passes.Count; i++)
            {
                int passIndex = i;
                await RunAsync(passes[i], request, t => progress?.Report(
                    FfmpegProgressParser.OverallProgress(passIndex, passes.Count, t, request.Trim.Duration)), cancellationToken);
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

    private async Task RunAsync(IReadOnlyList<string> args, ExportRequest request, Action<TimeSpan> onOutTime, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(_ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = request.Cursor is not null,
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

        if (!process.Start()) throw new ExportFailedException("書き出しを開始できませんでした。");
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

        Task feeding = request.Cursor is { } track
            ? Task.Run(() => FeedCursorSprites(process.StandardInput.BaseStream, track, request.Trim, ct), CancellationToken.None)
            : Task.CompletedTask;

        try
        {
            await process.WaitForExitAsync(ct);
            await feeding;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw;
        }

        if (process.ExitCode != 0)
        {
            string diag;
            lock (stderrTail) diag = string.Join(Environment.NewLine, stderrTail);
            throw new ExportFailedException("書き出しに失敗しました。", diag);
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

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
