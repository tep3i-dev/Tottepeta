using System.Buffers.Binary;

namespace Tottepeta.Core.Recording;

/// <summary>PCM 16bit の WAV を書く。長さはヘッダに後から書き戻すので、閉じるまでは不完全なファイルになる。</summary>
public sealed class WavFileWriter : IDisposable
{
    private const int HeaderSize = 44;

    private readonly FileStream _stream;
    private readonly AudioFormat _format;
    private long _dataBytes;

    public WavFileWriter(string path, AudioFormat format)
    {
        _format = format;
        _stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 64 * 1024);
        WriteHeader();
    }

    public long DataBytes => _dataBytes;

    public bool IsOpen => _stream.CanWrite;

    public void Write(ReadOnlySpan<byte> pcm)
    {
        _stream.Write(pcm);
        _dataBytes += pcm.Length;
    }

    public void Dispose()
    {
        if (!_stream.CanWrite) return;
        try
        {
            _stream.Position = 0;
            WriteHeader();
        }
        finally
        {
            // ヘッダを書き戻せなくて（ディスク満杯など）もファイルは閉じる。
            _stream.Dispose();
        }
    }

    /// <summary>
    /// 閉じる前に落ちた WAV のヘッダを、ファイルの実際の長さに合わせて書き直す（長さ 0 のままだと再生も書き出しもできない）。
    /// このクラスが書いた 44 バイトのヘッダの WAV だけを扱う。直したら true。
    /// </summary>
    public static bool Repair(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        if (stream.Length < HeaderSize) return false;
        Span<byte> h = stackalloc byte[HeaderSize];
        stream.ReadExactly(h);
        if (!h[..4].SequenceEqual("RIFF"u8) || !h[36..40].SequenceEqual("data"u8)) return false;

        int blockAlign = Math.Max(1, (int)BinaryPrimitives.ReadUInt16LittleEndian(h[32..]));
        long data = Math.Min((stream.Length - HeaderSize) / blockAlign * blockAlign, uint.MaxValue - HeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(h[4..], (uint)(data + HeaderSize - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(h[40..], (uint)data);
        stream.Position = 0;
        stream.Write(h);
        return true;
    }

    private void WriteHeader()
    {
        Span<byte> h = stackalloc byte[HeaderSize];
        uint data = (uint)Math.Min(_dataBytes, uint.MaxValue - HeaderSize);
        "RIFF"u8.CopyTo(h);
        BinaryPrimitives.WriteUInt32LittleEndian(h[4..], data + HeaderSize - 8);
        "WAVEfmt "u8.CopyTo(h[8..]);
        BinaryPrimitives.WriteUInt32LittleEndian(h[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(h[20..], 1); // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(h[22..], (ushort)_format.Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(h[24..], (uint)_format.SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(h[28..], (uint)_format.BytesPerSecond);
        BinaryPrimitives.WriteUInt16LittleEndian(h[32..], (ushort)_format.BlockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(h[34..], (ushort)_format.BitsPerSample);
        "data"u8.CopyTo(h[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(h[40..], data);
        _stream.Write(h);
    }
}
