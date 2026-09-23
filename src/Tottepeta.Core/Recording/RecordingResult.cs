using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Recording;

public enum RecordingState { Idle, Recording, Paused, Stopped }

/// <summary>Stage1 の出力。書き出し（Stage2）の入力になる。</summary>
/// <param name="Cursor">カーソルの軌跡。映像には焼き込まれていない。取得元が無い場合は null。</param>
public sealed record RecordingResult(string TempFilePath, TimeSpan Duration, PixelSize VideoSize, bool HasAudio, CursorTrack? Cursor = null);
