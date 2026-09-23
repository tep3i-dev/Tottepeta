namespace Tottepeta.Core.Recording;

/// <summary>Stage1 収録用の音声フォーマット（PCM 16bit インターリーブ）。</summary>
public sealed record AudioFormat(int SampleRate, int Channels)
{
    public int BitsPerSample => 16;
    public int BlockAlign => Channels * BitsPerSample / 8;
    public int BytesPerSecond => SampleRate * BlockAlign;
}

/// <summary>Stage1 収録フォーマット。解像度は等倍、fps は固定。</summary>
public sealed record RecordingFormat(int Width, int Height, int Fps, AudioFormat? Audio);

/// <summary>
/// Stage1：速度優先のリアルタイム収録エンコーダ。容量は気にしない。
/// 呼び出しはすべて単一スレッドから行われる前提ではない（音声と映像は別スレッド）。実装はスレッドセーフであること。
/// </summary>
public interface IRecordingEncoder : IDisposable
{
    void Open(string outputPath, RecordingFormat format);

    /// <summary>BGRA トップダウンのフレームを書き込む。</summary>
    void WriteVideoFrame(ReadOnlySpan<byte> bgra, int stride, TimeSpan timestamp, TimeSpan duration);

    /// <summary>PCM を書き込む。<see cref="RecordingFormat.Audio"/> が null のときは呼ばれない。</summary>
    void WriteAudio(ReadOnlySpan<byte> pcm, TimeSpan timestamp);

    /// <summary>ファイルを確定して閉じる。</summary>
    void Close();
}

/// <summary>マイク入力（既定デバイスのみ）。</summary>
public interface IAudioCapturer : IDisposable
{
    AudioFormat Format { get; }

    void Start(AudioDataHandler onData);

    void Stop();
}

public delegate void AudioDataHandler(ReadOnlySpan<byte> pcm);
