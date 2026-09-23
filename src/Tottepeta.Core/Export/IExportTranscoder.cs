namespace Tottepeta.Core.Export;

public sealed record ExportRequest(string SourcePath, string OutputPath, TrimRange Trim, ExportPlan Plan);

/// <summary>Stage2：トリム確定後の本エンコード。</summary>
public interface IExportTranscoder
{
    /// <param name="progress">全体進捗（0〜1）。</param>
    Task ExportAsync(ExportRequest request, IProgress<double>? progress, CancellationToken cancellationToken);
}

public sealed class ExportFailedException(string message, string? diagnostics = null) : Exception(message)
{
    /// <summary>ffmpeg の標準エラー末尾など、調査用の情報。UI には出さない。</summary>
    public string? Diagnostics { get; } = diagnostics;
}
