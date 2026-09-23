using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Cursor;

/// <summary>クリック（押下）の発生記録。</summary>
public readonly record struct ClickEvent(PixelPoint Position, TimeSpan At);

/// <summary>カーソルの見た目（BGRA 8bit・ストレートアルファ・トップダウン）。</summary>
public sealed record CursorShape(int Id, int Width, int Height, PixelPoint Hotspot, byte[] Bgra);

/// <summary>ある瞬間のカーソル状態。<see cref="RecentClicks"/> はリップル表示中のクリックのみを含む。</summary>
public sealed record CursorSnapshot(PixelPoint Position, bool Visible, IReadOnlyList<ClickEvent> RecentClicks, TimeSpan Now, CursorShape? Shape = null);

/// <summary>
/// カーソル位置・クリック・形状の取得元。
/// Windows 実装ではローレベルフックを使わず、ポーリングで取得すること（仕様§6）。
/// </summary>
public interface ICursorStateSource
{
    void Start();

    void Stop();

    CursorSnapshot Snapshot();
}
