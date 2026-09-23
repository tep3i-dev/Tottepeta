using System.Diagnostics;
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

        var passes = FfmpegArguments.Build(request.SourcePath, partial, request.Trim, request.Plan, passLog, "NUL");
        try
        {
            for (int i = 0; i < passes.Count; i++)
            {
                int passIndex = i;
                await RunAsync(passes[i], t => progress?.Report(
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

    private async Task RunAsync(IReadOnlyList<string> args, Action<TimeSpan> onOutTime, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(_ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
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

        try
        {
            await process.WaitForExitAsync(ct);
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

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
