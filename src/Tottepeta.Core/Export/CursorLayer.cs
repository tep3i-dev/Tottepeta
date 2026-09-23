using System.Globalization;
using System.Text;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;

namespace Tottepeta.Core.Export;

/// <summary>
/// 書き出し時にカーソルを合成するためのレイヤー。
/// 全画面サイズの透明レイヤーを流すと重いので、カーソル周りだけの小さなスプライトを毎フレーム描き、
/// ffmpeg の overlay フィルタの位置を sendcmd でフレームごとに動かす。
/// </summary>
public static class CursorLayer
{
    /// <summary>スプライトの一辺。リップル最大半径（44px）とカーソル本体（最大 64px 程度）が収まる大きさ。</summary>
    public const int SpriteSize = 256;

    /// <summary>スプライトのフレームレート。収録（Stage1）と同じ。書き出し fps への変換は overlay の後段で行う。</summary>
    public const int Fps = 24;

    /// <summary>overlay フィルタのインスタンス名（sendcmd の宛先）。</summary>
    public const string OverlayName = "overlay@cursor";

    private const int Center = SpriteSize / 2;

    public static int FrameCount(TrimRange trim) => (int)Math.Ceiling(trim.Duration.TotalSeconds * Fps);

    /// <summary>トリム後の k 番目のフレームに対応する録画タイムライン上の時刻。</summary>
    public static TimeSpan SourceTime(TrimRange trim, int frame) =>
        trim.Start + TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / Fps);

    /// <summary>
    /// スプライトを描き、その左上のフレーム座標を返す。カーソルのホットスポットがスプライト中央に来る。
    /// </summary>
    public static PixelPoint RenderSprite(CursorTrack track, TimeSpan sourceTime, Span<byte> sprite, CursorOverlayRenderer renderer)
    {
        sprite.Clear();
        var state = track.SnapshotAt(sourceTime);
        var origin = new PixelPoint(state.Position.X - Center, state.Position.Y - Center);
        renderer.Render(sprite, SpriteSize, SpriteSize, SpriteSize * 4, origin, state);
        return origin;
    }

    /// <summary>sendcmd 用のコマンドファイル。位置が変わるフレームだけ出力する。</summary>
    public static string SendCmdScript(CursorTrack track, TrimRange trim)
    {
        var sb = new StringBuilder();
        PixelPoint? last = null;
        int frames = FrameCount(trim);
        for (int k = 0; k < frames; k++)
        {
            var p = track.SnapshotAt(SourceTime(trim, k)).Position;
            var origin = new PixelPoint(p.X - Center, p.Y - Center);
            if (origin == last) continue;
            last = origin;
            string t = (k / (double)Fps).ToString("0.000000", CultureInfo.InvariantCulture);
            sb.Append(CultureInfo.InvariantCulture, $"{t} {OverlayName} x {origin.X}, {OverlayName} y {origin.Y};\n");
        }
        return sb.ToString();
    }
}
