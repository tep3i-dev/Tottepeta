using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Export;

/// <param name="SourcePath">映像のみの録画ファイル。</param>
/// <param name="AudioPaths">含める音声（入力ごとの WAV）。空なら音声なし。</param>
/// <param name="Cursor">カーソルを合成する場合の軌跡。null なら合成しない。</param>
public sealed record ExportRequest(
    string SourcePath, IReadOnlyList<string> AudioPaths, string OutputPath, TrimRange Trim, ExportPlan Plan, CursorTrack? Cursor = null);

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
