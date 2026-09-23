using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Recording;

public enum RecordingState { Idle, Recording, Paused, Stopped }

public enum AudioSource { Microphone, SystemAudio }

/// <summary>録音した入力1つ分。書き出し時に入力ごとに含めるか選べるよう、映像とは別の WAV に置く。</summary>
public sealed record RecordedAudioTrack(AudioSource Source, string Path);

/// <summary>Stage1 の出力。書き出し（Stage2）の入力になる。</summary>
/// <param name="TempFilePath">映像のみの MP4。</param>
/// <param name="AudioTracks">録音した入力ごとの WAV。映像と同じく t=0 始まりで、一時停止分は含まない。</param>
/// <param name="Cursor">カーソルの軌跡。映像には焼き込まれていない。取得元が無い場合は null。</param>
/// <param name="DisplayScale">録画した画面の拡大率（100% = 1.0）。書き出し時の縮小の上限に使う。</param>
public sealed record RecordingResult(
    string TempFilePath,
    TimeSpan Duration,
    PixelSize VideoSize,
    IReadOnlyList<RecordedAudioTrack> AudioTracks,
    CursorTrack? Cursor = null,
    double DisplayScale = 1.0)
{
    public RecordedAudioTrack? Track(AudioSource source) => AudioTracks.FirstOrDefault(t => t.Source == source);
}
