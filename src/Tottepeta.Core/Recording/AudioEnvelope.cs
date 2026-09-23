using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Tottepeta.Core.Recording;

/// <summary>
/// 録音した WAV の、一定間隔ごとのピーク（0〜1）。録画後のプレビューで再生位置の音量を表示するために使う。
/// 1時間でも数十万要素なので、先に全体を読んでおく。
/// </summary>
public sealed class AudioEnvelope
{
    public static readonly TimeSpan Resolution = TimeSpan.FromMilliseconds(10);

    private readonly float[] _peaks;

    private AudioEnvelope(float[] peaks) => _peaks = peaks;

    /// <summary>PCM 16bit の WAV（<see cref="WavFileWriter"/> の出力）を読む。</summary>
    public static AudioEnvelope Read(Stream wav, CancellationToken cancellationToken = default)
    {
        Span<byte> header = stackalloc byte[44];
        wav.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WAVE"u8) || !header[36..40].SequenceEqual("data"u8))
            throw new InvalidDataException("Unsupported WAV layout.");
        int channels = BinaryPrimitives.ReadUInt16LittleEndian(header[22..]);
        int sampleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
        int blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
        if (blockAlign != channels * 2) throw new InvalidDataException("Only 16-bit PCM is supported.");

        int windowBytes = (int)(sampleRate * Resolution.TotalSeconds) * blockAlign;
        var peaks = new List<float>();
        var buffer = new byte[windowBytes];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = wav.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            read -= read % 2;
            if (read == 0) break;
            int max = 0;
            foreach (short s in MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, read)))
            {
                int abs = Math.Abs((int)s);
                if (abs > max) max = abs;
            }
            peaks.Add(max / 32768f);
            if (read < buffer.Length) break;
        }
        return new AudioEnvelope([.. peaks]);
    }

    public static AudioEnvelope Read(string path, CancellationToken cancellationToken = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024);
        return Read(stream, cancellationToken);
    }

    public TimeSpan Duration => Resolution * _peaks.Length;

    /// <summary>[from, to) の区間のピーク。範囲外は 0。</summary>
    public double PeakBetween(TimeSpan from, TimeSpan to)
    {
        int start = Math.Max(0, (int)(from / Resolution));
        int end = Math.Min(_peaks.Length, (int)Math.Ceiling(to / Resolution));
        float max = 0;
        for (int i = start; i < end; i++) max = Math.Max(max, _peaks[i]);
        return max;
    }
}
