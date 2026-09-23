namespace Tottepeta.Core.Recording;

/// <summary>Stage1 収録用の音声フォーマット（PCM 16bit インターリーブ）。</summary>
public sealed record AudioFormat(int SampleRate, int Channels)
{
    public int BitsPerSample => 16;
    public int BlockAlign => Channels * BitsPerSample / 8;
    public int BytesPerSecond => SampleRate * BlockAlign;
}

/// <summary>Stage1 収録フォーマット。解像度は等倍、fps は固定。音声は映像とは別ファイルに録る。</summary>
public sealed record RecordingFormat(int Width, int Height, int Fps);

/// <summary>
/// Stage1 の録画ファイルの RGB → YUV 変換式（リミテッドレンジ）。Windows の SinkWriter は指定に関わらず
/// 高さ 576 以下で BT.601、それより大きいと BT.709 を使う（実測）ため、録画側・書き出し側ともこの規則に合わせる。
/// </summary>
public static class RecordingColor
{
    public static bool UsesBt601(int height) => height <= 576;

    /// <summary>ffmpeg の scale フィルタの in_color_matrix に渡す名前。</summary>
    public static string FfmpegMatrix(int height) => UsesBt601(height) ? "bt601" : "bt709";
}

/// <summary>
/// Stage1：速度優先のリアルタイム収録エンコーダ（映像のみ）。容量は気にしない。
/// </summary>
public interface IRecordingEncoder : IDisposable
{
    void Open(string outputPath, RecordingFormat format);

    /// <summary>BGRA トップダウンのフレームを書き込む。</summary>
    void WriteVideoFrame(ReadOnlySpan<byte> bgra, int stride, TimeSpan timestamp, TimeSpan duration);

    /// <summary>ファイルを確定して閉じる。</summary>
    void Close();
}

/// <summary>音声入力（マイク・PC の音）。PCM 16bit を <see cref="Format"/> で通知する。</summary>
public interface IAudioCapturer : IDisposable
{
    AudioFormat Format { get; }

    void Start(AudioDataHandler onData);

    void Stop();
}

public delegate void AudioDataHandler(ReadOnlySpan<byte> pcm);

/// <summary>録音する入力1つ。</summary>
public sealed record AudioInput(AudioSource Source, IAudioCapturer Capturer);
