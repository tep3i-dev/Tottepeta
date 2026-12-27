using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;

namespace Tottepeta.App.Controls;

/// <summary>
/// 前後トリム専用のタイムライン（仕様§5.3：左右のハンドルで前後トリムのみ。中抜き不可）。
/// トラックのクリックは再生位置の移動になる。
/// </summary>
public sealed class TrimTimeline : Canvas
{
    private const double TrackHeight = 36;
    private const double HandleWidth = 14;

    private readonly Rectangle _track = new() { RadiusX = 6, RadiusY = 6 };
    private readonly Rectangle _kept = new() { IsHitTestVisible = false };
    private readonly Rectangle _playhead = new() { Width = 2, Fill = Brushes.White, IsHitTestVisible = false };
    private readonly Thumb _startHandle = CreateHandle(isStart: true);
    private readonly Thumb _endHandle = CreateHandle(isStart: false);

    private TimeSpan _duration = TimeSpan.FromSeconds(1);
    private TrimRange _range = TrimRange.Full(TimeSpan.FromSeconds(1));
    private TimeSpan _position;

    public TrimTimeline()
    {
        Height = TrackHeight;
        ClipToBounds = false;
        _track.Fill = (Brush)Application.Current.FindResource("Stroke");
        _kept.Fill = (Brush)Application.Current.FindResource("Accent");
        _kept.Opacity = 0.35;

        Children.Add(_track);
        Children.Add(_kept);
        Children.Add(_playhead);
        Children.Add(_startHandle);
        Children.Add(_endHandle);

        _startHandle.DragDelta += (_, e) => MoveHandle(isStart: true, e.HorizontalChange);
        _endHandle.DragDelta += (_, e) => MoveHandle(isStart: false, e.HorizontalChange);
        _track.MouseLeftButtonDown += (_, e) => SeekRequested?.Invoke(this, ToTime(e.GetPosition(this).X));
        _track.Cursor = Cursors.Hand;
        SizeChanged += (_, _) => Layout();
    }

    /// <summary>ハンドル操作で範囲が変わった。引数はどちらのハンドルを動かしたか（true = 開始）。</summary>
    public event EventHandler<bool>? RangeChanged;

    public event EventHandler<TimeSpan>? SeekRequested;

    public TimeSpan Duration
    {
        get => _duration;
        set
        {
            _duration = value > TimeSpan.Zero ? value : TimeSpan.FromSeconds(1);
            _range = TrimRange.Full(_duration);
            Layout();
        }
    }

    public TrimRange Range => _range;

    public TimeSpan Position
    {
        get => _position;
        set { _position = value; Layout(); }
    }

    private static Thumb CreateHandle(bool isStart)
    {
        var template = new ControlTemplate(typeof(Thumb));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Application.Current.FindResource("Accent"));
        border.SetValue(Border.CornerRadiusProperty, isStart ? new CornerRadius(6, 0, 0, 6) : new CornerRadius(0, 6, 6, 0));
        var grip = new FrameworkElementFactory(typeof(Rectangle));
        grip.SetValue(Rectangle.WidthProperty, 2.0);
        grip.SetValue(Rectangle.HeightProperty, 14.0);
        grip.SetValue(Rectangle.FillProperty, Brushes.White);
        grip.SetValue(Rectangle.RadiusXProperty, 1.0);
        grip.SetValue(Rectangle.RadiusYProperty, 1.0);
        border.AppendChild(grip);
        template.VisualTree = border;
        return new Thumb
        {
            Template = template,
            Width = HandleWidth,
            Height = TrackHeight,
            Cursor = Cursors.SizeWE,
            ToolTip = isStart ? Strings.Preview_TrimStart : Strings.Preview_TrimEnd,
        };
    }

    private double Usable => Math.Max(1, ActualWidth - HandleWidth * 2);

    private double ToX(TimeSpan t) => HandleWidth + Usable * (t / _duration);

    private TimeSpan ToTime(double x) => _duration * Math.Clamp((x - HandleWidth) / Usable, 0, 1);

    private void MoveHandle(bool isStart, double dx)
    {
        var delta = _duration * (dx / Usable);
        _range = isStart
            ? TrimRange.Clamp(_range.Start + delta, _range.End, _duration)
            : TrimRange.Clamp(_range.Start, _range.End + delta, _duration);
        Layout();
        RangeChanged?.Invoke(this, isStart);
    }

    private void Layout()
    {
        if (ActualWidth <= 0) return;
        _track.Width = ActualWidth;
        _track.Height = TrackHeight;

        double start = ToX(_range.Start), end = ToX(_range.End);
        SetLeft(_kept, start);
        _kept.Width = Math.Max(0, end - start);
        _kept.Height = TrackHeight;

        SetLeft(_startHandle, start - HandleWidth);
        SetLeft(_endHandle, end);

        SetLeft(_playhead, ToX(_position) - 1);
        _playhead.Height = TrackHeight;
    }
}
