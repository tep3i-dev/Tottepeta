using Tottepeta.Core.Capture;

namespace Tottepeta.Core.Cursor;

/// <summary>クリック（押下）の発生記録。</summary>
public readonly record struct ClickEvent(PixelPoint Position, TimeSpan At);

/// <summary>ある瞬間のカーソル状態。<see cref="RecentClicks"/> はリップル表示中のクリックのみを含む。</summary>
public sealed record CursorSnapshot(PixelPoint Position, bool Visible, IReadOnlyList<ClickEvent> RecentClicks, TimeSpan Now);

/// <summary>
/// カーソル位置とクリックの取得元。
/// Windows 実装ではローレベルフックを使わず、ポーリングで取得すること（仕様§6）。
/// </summary>
public interface ICursorStateSource
{
    void Start();

    void Stop();

    CursorSnapshot Snapshot();
}
