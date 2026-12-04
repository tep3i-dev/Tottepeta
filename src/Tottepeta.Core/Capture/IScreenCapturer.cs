namespace Tottepeta.Core.Capture;

/// <summary>キャプチャした1フレーム（BGRA 8bit, トップダウン）。コールバック中のみ有効。</summary>
public readonly ref struct CapturedFrame
{
    public CapturedFrame(ReadOnlySpan<byte> pixels, int width, int height, int stride, PixelPoint screenOrigin)
    {
        Pixels = pixels;
        Width = width;
        Height = height;
        Stride = stride;
        ScreenOrigin = screenOrigin;
    }

    public ReadOnlySpan<byte> Pixels { get; }
    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }

    /// <summary>フレーム左上の仮想デスクトップ座標。カーソル合成の位置合わせに使う。</summary>
    public PixelPoint ScreenOrigin { get; }
}

public delegate void CapturedFrameHandler(in CapturedFrame frame);

/// <summary>画面キャプチャ。画面に変化があったときだけフレームを通知する（一定fps化は呼び出し側の責務）。</summary>
public interface IScreenCapturer : IDisposable
{
    /// <summary>キャプチャを開始し、出力フレームの初期サイズを返す。</summary>
    PixelSize Start(CaptureTarget target, CapturedFrameHandler onFrame);

    void Stop();

    /// <summary>対象ウィンドウが閉じられた等、キャプチャが継続できなくなったとき。</summary>
    event EventHandler? TargetLost;

    /// <summary>
    /// フレームの受け取り中のエラー（GPU のリセット等）でキャプチャを続けられなくなったとき。別スレッドから呼ばれる。
    /// 受け取りのスレッドで例外を投げるとプロセスごと落ちるため、例外はこれで知らせる。
    /// </summary>
    event EventHandler<Exception>? Failed;
}
