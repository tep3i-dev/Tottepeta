using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Export;

/// <param name="SourcePath">映像のみの録画ファイル。</param>
/// <param name="SourceSize">録画ファイルの映像の大きさ（色の変換式の判定に使う）。</param>
/// <param name="AudioPaths">含める音声（入力ごとの WAV）。空なら音声なし。</param>
/// <param name="Cursor">カーソルを合成する場合の軌跡。null なら合成しない。</param>
/// <param name="Crop">映像の切り抜き範囲（<see cref="VideoCrop.Normalize"/> 済み）。null なら切り抜かない。</param>
public sealed record ExportRequest(
    string SourcePath, PixelSize SourceSize, IReadOnlyList<string> AudioPaths, string OutputPath, TrimRange Trim, ExportPlan Plan,
    CursorTrack? Cursor = null, PixelRect? Crop = null);

/// <summary>Stage2：トリム確定後の本エンコード。</summary>
public interface IExportTranscoder
{
    /// <param name="progress">全体進捗（0〜1）。</param>
    Task ExportAsync(ExportRequest request, IProgress<double>? progress, CancellationToken cancellationToken);
}

/// <summary>予想サイズ用の解析（<see cref="ComplexityProfile"/> を作る）。</summary>
public interface IExportAnalyzer
{
    /// <param name="sourcePath">映像のみの録画ファイル（録画全体を解析する）。</param>
    /// <param name="crop">切り抜き範囲。null なら全体。</param>
    /// <param name="outputSize">書き出す大きさ（切り抜き・縮小後）。</param>
    /// <param name="progress">進捗（0〜1）。</param>
    Task<ComplexityProfile> AnalyzeAsync(string sourcePath, PixelSize sourceSize, PixelRect? crop, PixelSize outputSize, TimeSpan duration,
        IProgress<double>? progress, CancellationToken cancellationToken);
}

public sealed class ExportFailedException(string message, string? diagnostics = null) : Exception(message)
{
    /// <summary>ffmpeg の標準エラー末尾など、調査用の情報。UI には出さない。</summary>
    public string? Diagnostics { get; } = diagnostics;
}
