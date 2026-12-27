using System.IO.Pipes;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;

namespace Tottepeta.Windows.Export;

/// <summary>
/// 録画の映像を Media Foundation でデコードし、名前付きパイプから ffmpeg へ rawvideo（NV12）で流す。
/// 標準入力はカーソルのスプライトに使っているため、映像は別のパイプにする。
/// フレームは書き出す範囲の先頭から一定間隔に並べ直して流す（<see cref="ConstantFrameRateSchedule"/>）。
/// </summary>
internal sealed class RawVideoFeed
{
    private readonly string _sourcePath;
    private readonly PixelSize _sourceSize;
    private readonly TrimRange _range;

    /// <param name="sourcePath">録画ファイル。</param>
    /// <param name="sourceSize">ffmpeg に伝えた映像の大きさ。録画と違えば流さずに失敗にする。</param>
    /// <param name="range">流す範囲（録画上の時刻）。</param>
    public RawVideoFeed(string sourcePath, PixelSize sourceSize, TrimRange range)
    {
        _sourcePath = sourcePath;
        _sourceSize = sourceSize;
        _range = range;
        PipePath = @"\\.\pipe\tottepeta-" + Guid.NewGuid().ToString("N");
    }

    /// <summary>ffmpeg の入力に渡すパイプの名前（<c>\\.\pipe\…</c>）。2 パスでも同じ名前を使い、パスごとに作り直す。</summary>
    public string PipePath { get; }

    /// <summary>パイプを作る（ffmpeg を起動する前に呼ぶ。ffmpeg が開く時点で待ち受けている必要がある）。</summary>
    public NamedPipeServerStream CreatePipe() =>
        new(PipePath[@"\\.\pipe\".Length..], PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, inBufferSize: 0, outBufferSize: PipeBufferBytes);

    /// <summary>パイプの送りのバッファ。1080p の NV12 で 1 フレーム強。</summary>
    private const int PipeBufferBytes = 4 << 20;

    /// <summary>ffmpeg が開くのを待って流し、終えたらパイプを閉じて入力の終わりを知らせる。</summary>
    /// <exception cref="IOException">ffmpeg が先に閉じた（失敗・中断）。ffmpeg の終了コードの側で扱う。</exception>
    /// <exception cref="InvalidDataException">録画を読めなかった。</exception>
    public async Task RunAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        try
        {
            await pipe.WaitForConnectionAsync(ct);
            await Task.Run(() => Feed(pipe, ct), CancellationToken.None);
        }
        finally
        {
            await pipe.DisposeAsync();
        }
    }

    private void Feed(Stream output, CancellationToken ct)
    {
        using var reader = MfVideoReader.Open(_sourcePath);
        if (reader.Size != _sourceSize)
            throw new InvalidDataException(Strings.Format(Strings.Export_SizeMismatch, reader.Size, _sourceSize));
        if (_range.Start > TimeSpan.Zero) reader.Seek(_range.Start);

        var schedule = new ConstantFrameRateSchedule(_range, FfmpegArguments.SourceFps);
        var scratch = new byte[reader.FrameBytes];
        MfVideoFrame? held = null;
        try
        {
            while (!schedule.IsComplete)
            {
                ct.ThrowIfCancellationRequested();
                var next = reader.Read();
                if (next is null) break;
                if (held is not null)
                {
                    held.WriteTo(output, schedule.Advance(next.Time), scratch);
                    held.Dispose();
                }
                held = next;
            }
            if (held is null) throw new InvalidDataException(Strings.Export_NoFrames);
            // 録画の終わりまで来た（範囲の終わりが録画の長さちょうど）。残りのコマは最後のフレームで埋める。
            if (!schedule.IsComplete) held.WriteTo(output, schedule.Finish(), scratch);
        }
        finally
        {
            held?.Dispose();
        }
    }
}
