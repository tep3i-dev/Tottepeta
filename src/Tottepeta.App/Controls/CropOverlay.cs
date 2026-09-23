using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;

namespace Tottepeta.App.Controls;

/// <summary>
/// 動画プレビューに重ねる切り抜き枠。四隅・四辺のハンドルで大きさを、枠の内側のドラッグで位置を変え、
/// 枠の外をドラッグすると新しく枠を描き直す。範囲は映像のピクセル座標で持つ。
/// 映像は Stretch=Uniform で表示されている前提で、その表示領域に合わせて描く。
/// </summary>
public sealed class CropOverlay : FrameworkElement
{
    private const double HandleSize = 9;
    private const double HitSlop = 7;
    private const double ClickSlop = 3;

    private static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)));
    private static readonly Pen Frame = Freeze(new Pen(Brushes.White, 1.5));
    private static readonly Pen HandlePen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xEB)), 1.5));
    private static readonly Brush LabelBack = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)));

    [Flags]
    private enum Edge { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16, Draw = 32 }

    private PixelSize _videoSize = new(1, 1);
    private Rect _crop = new(0, 0, 1, 1);
    private Edge _drag;
    private Point _dragStart;
    private Rect _cropAtStart;
    private bool _moved;

    public CropOverlay()
    {
        Focusable = false;
    }

    /// <summary>ユーザーの操作で範囲が変わった。</summary>
    public event EventHandler? CropChanged;

    /// <summary>ドラッグせずにクリックした（プレビューの再生・一時停止に使う）。</summary>
    public event EventHandler? Clicked;

    public PixelSize VideoSize
    {
        get => _videoSize;
        set
        {
            _videoSize = value;
            _crop = new Rect(0, 0, value.Width, value.Height);
            InvalidateVisual();
        }
    }

    /// <summary>映像のピクセル座標での範囲（整数に丸めたもの）。</summary>
    public PixelRect Crop
    {
        get => new((int)Math.Round(_crop.X), (int)Math.Round(_crop.Y), (int)Math.Round(_crop.Width), (int)Math.Round(_crop.Height));
        set
        {
            _crop = new Rect(value.X, value.Y, value.Width, value.Height);
            InvalidateVisual();
        }
    }

    /// <summary>映像が表示されている領域と、映像1ピクセルあたりの表示倍率。</summary>
    private (Rect Area, double Scale) Layout()
    {
        double scale = Math.Min(ActualWidth / _videoSize.Width, ActualHeight / _videoSize.Height);
        double w = _videoSize.Width * scale, h = _videoSize.Height * scale;
        return (new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h), scale);
    }

    private Rect ToView(Rect video)
    {
        var (area, scale) = Layout();
        return new Rect(area.X + video.X * scale, area.Y + video.Y * scale, video.Width * scale, video.Height * scale);
    }

    private Point ToVideo(Point view)
    {
        var (area, scale) = Layout();
        return new Point((view.X - area.X) / scale, (view.Y - area.Y) / scale);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        // 当たり判定を全面にするため、透明で塗っておく。
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        var (area, _) = Layout();
        var crop = ToView(_crop);
        var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(area), new RectangleGeometry(crop));
        dc.DrawGeometry(Dim, null, outside);
        dc.DrawRectangle(null, Frame, crop);

        foreach (var p in HandlePoints(crop))
            dc.DrawRectangle(Brushes.White, HandlePen, new Rect(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize));

        var size = Crop;
        var text = new FormattedText($"{size.Width} × {size.Height}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Consolas"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var label = new Rect(crop.X + 6, crop.Y + 6, text.Width + 10, text.Height + 4);
        if (label.Right < crop.Right && label.Bottom < crop.Bottom)
        {
            dc.DrawRoundedRectangle(LabelBack, null, label, 3, 3);
            dc.DrawText(text, new Point(label.X + 5, label.Y + 2));
        }
    }

    private static IEnumerable<Point> HandlePoints(Rect r)
    {
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        yield return r.TopLeft;
        yield return new Point(cx, r.Top);
        yield return r.TopRight;
        yield return new Point(r.Right, cy);
        yield return r.BottomRight;
        yield return new Point(cx, r.Bottom);
        yield return r.BottomLeft;
        yield return new Point(r.Left, cy);
    }

    private Edge HitTest(Point p)
    {
        var r = ToView(_crop);
        bool nearLeft = Math.Abs(p.X - r.Left) <= HitSlop, nearRight = Math.Abs(p.X - r.Right) <= HitSlop;
        bool nearTop = Math.Abs(p.Y - r.Top) <= HitSlop, nearBottom = Math.Abs(p.Y - r.Bottom) <= HitSlop;
        bool inX = p.X >= r.Left - HitSlop && p.X <= r.Right + HitSlop;
        bool inY = p.Y >= r.Top - HitSlop && p.Y <= r.Bottom + HitSlop;

        var edge = Edge.None;
        if (inY && nearLeft) edge |= Edge.Left;
        else if (inY && nearRight) edge |= Edge.Right;
        if (inX && nearTop) edge |= Edge.Top;
        else if (inX && nearBottom) edge |= Edge.Bottom;
        if (edge != Edge.None) return edge;
        return r.Contains(p) ? Edge.Move : Edge.Draw;
    }

    private static Cursor CursorFor(Edge e) => e switch
    {
        Edge.Left or Edge.Right => Cursors.SizeWE,
        Edge.Top or Edge.Bottom => Cursors.SizeNS,
        Edge.Left | Edge.Top or Edge.Right | Edge.Bottom => Cursors.SizeNWSE,
        Edge.Right | Edge.Top or Edge.Left | Edge.Bottom => Cursors.SizeNESW,
        Edge.Move => Cursors.SizeAll,
        _ => Cursors.Cross,
    };

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        BeginDrag(e.GetPosition(this));
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_drag == Edge.None) Cursor = CursorFor(HitTest(p));
        else DragTo(p);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag == Edge.None) return;
        ReleaseMouseCapture();
        e.Handled = true;
        EndDrag();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => _drag = Edge.None;

    /// <summary>ドラッグ開始（座標はこのコントロール内）。</summary>
    internal void BeginDrag(Point p)
    {
        _drag = HitTest(p);
        _dragStart = p;
        _cropAtStart = _crop;
        _moved = false;
    }

    internal void EndDrag()
    {
        bool clicked = _drag != Edge.None && !_moved;
        _drag = Edge.None;
        if (clicked) Clicked?.Invoke(this, EventArgs.Empty);
    }

    internal void DragTo(Point p)
    {
        if (_drag == Edge.None) return;
        if (!_moved && (p - _dragStart).Length < ClickSlop) return;
        _moved = true;

        var (_, scale) = Layout();
        var delta = (p - _dragStart) / scale;
        _crop = _drag switch
        {
            Edge.Move => MoveWithin(_cropAtStart, delta),
            Edge.Draw => Clamp(new Rect(ToVideo(_dragStart), ToVideo(p))),
            _ => Resize(_cropAtStart, _drag, delta),
        };
        InvalidateVisual();
        CropChanged?.Invoke(this, EventArgs.Empty);
    }

    private Rect MoveWithin(Rect r, Vector d)
    {
        double x = Math.Clamp(r.X + d.X, 0, _videoSize.Width - r.Width);
        double y = Math.Clamp(r.Y + d.Y, 0, _videoSize.Height - r.Height);
        return new Rect(x, y, r.Width, r.Height);
    }

    private Rect Resize(Rect r, Edge edge, Vector d)
    {
        double min = Math.Min(VideoCrop.MinSize, Math.Min(_videoSize.Width, _videoSize.Height));
        double left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;
        if (edge.HasFlag(Edge.Left)) left = Math.Clamp(left + d.X, 0, right - min);
        if (edge.HasFlag(Edge.Right)) right = Math.Clamp(right + d.X, left + min, _videoSize.Width);
        if (edge.HasFlag(Edge.Top)) top = Math.Clamp(top + d.Y, 0, bottom - min);
        if (edge.HasFlag(Edge.Bottom)) bottom = Math.Clamp(bottom + d.Y, top + min, _videoSize.Height);
        return new Rect(left, top, right - left, bottom - top);
    }

    private Rect Clamp(Rect r)
    {
        double min = Math.Min(VideoCrop.MinSize, Math.Min(_videoSize.Width, _videoSize.Height));
        double left = Math.Clamp(r.Left, 0, _videoSize.Width - min), top = Math.Clamp(r.Top, 0, _videoSize.Height - min);
        double right = Math.Clamp(r.Right, left + min, _videoSize.Width), bottom = Math.Clamp(r.Bottom, top + min, _videoSize.Height);
        return new Rect(left, top, right - left, bottom - top);
    }

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
