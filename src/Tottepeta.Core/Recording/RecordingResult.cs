using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Recording;

public enum RecordingState { Idle, Recording, Paused, Stopped }

/// <summary>Stage1 の出力。書き出し（Stage2）の入力になる。</summary>
public sealed record RecordingResult(string TempFilePath, TimeSpan Duration, PixelSize VideoSize, bool HasAudio);
