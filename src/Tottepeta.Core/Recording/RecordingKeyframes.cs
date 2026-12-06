namespace Tottepeta.Core.Recording;

/// <summary>
/// Stage1 の録画のキーフレーム間隔。書き出しはトリム開始の直前のキーフレームからデコードし直すため（MfVideoReader.Seek）、
/// 間隔が長いほど後ろの方のトリムが遅くなる。エンコーダ任せだと AMD のハードウェアエンコーダは先頭の 1 つしか作らず、
/// 60 秒の録画の末尾のトリムで先頭からデコードし直していた。2 秒なら読み直しは最大 2 秒ぶんで済み、
/// 静止の多い画面録画ではキーフレームが増えても容量の増え方は小さい（収録は容量を気にしない方針でもある）。
/// </summary>
public static class RecordingKeyframes
{
    public const int IntervalSeconds = 2;

    /// <summary>エンコーダに渡す GOP の長さ（フレーム数）。fps が 0 以下でも 1 以上を返す。</summary>
    public static uint GopSize(int fps) => (uint)Math.Max(1, fps) * IntervalSeconds;
}
