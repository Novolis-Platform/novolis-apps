using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Cinema-style ruler, camera-cut lanes, and key tracks for 4D Studio.</summary>
internal sealed class FourDTimelineCanvas : Control
{
    public const double Gutter = 176;
    public const double RulerHeight = 28;
    public const double TimeSegmentHeight = 36;
    public const double LaneHeight = 22;
    public const double Pad = 8;

    private SceneDocument? _document;
    private float _time;
    private float _duration = 6;
    private bool _dragging;

    public event Action<float>? SeekRequested;
    public event Action<Guid>? CameraSelected;

    public FourDTimelineCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        MinHeight = 196;
    }

    public void Bind(SceneDocument document, float time)
    {
        _document = document;
        _duration = FourDTimelineModel.Duration(document);
        _time = Math.Clamp(time, 0, _duration);
        Height = DesiredCanvasHeight(document);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.Surface), bounds);
        if (_document is null)
            return;

        var timeWidth = Math.Max(1, bounds.Width - Gutter - Pad);
        DrawGutter(context, bounds);
        DrawRuler(context, timeWidth);
        DrawTimeSegments(context, timeWidth);
        DrawCameraLanes(context, timeWidth);
        DrawAnimLanes(context, timeWidth);
        DrawCuts(context, timeWidth, bounds.Height);
        DrawPlayhead(context, timeWidth, bounds.Height);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_document is null)
            return;
        var point = e.GetPosition(this);
        if (TrySelectCamera(point))
        {
            e.Handled = true;
            return;
        }

        _dragging = true;
        e.Pointer.Capture(this);
        SeekFromX(point.X, snap: true);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
            return;
        SeekFromX(e.GetPosition(this).X, snap: false);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging)
            return;
        _dragging = false;
        e.Pointer.Capture(null);
        SeekFromX(e.GetPosition(this).X, snap: true);
        e.Handled = true;
    }

    private void SeekFromX(double x, bool snap)
    {
        var time = TimeAt(x);
        if (snap && _document is not null)
        {
            var marks = FourDTimelineModel.Cuts(_document, _duration).Select(cut => cut.Time)
                .Concat(FourDTimelineModel.AnimLanes(_document).SelectMany(lane => lane.Keys));
            time = FourDTimelineModel.Snap(time, marks, SnapWindow());
        }

        SeekRequested?.Invoke(time);
    }

    private bool TrySelectCamera(Point point)
    {
        if (_document is null || point.X < Gutter)
            return false;
        var lanes = FourDTimelineModel.CameraLanes(_document, _duration);
        var y = RulerHeight + TimeSegmentHeight;
        foreach (var lane in lanes)
        {
            if (point.Y >= y && point.Y < y + LaneHeight)
            {
                CameraSelected?.Invoke(lane.Id);
                SeekFromX(point.X, snap: true);
                return true;
            }

            y += LaneHeight;
        }

        return false;
    }

    private void DrawGutter(DrawingContext context, Rect bounds)
    {
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.Raised), new Rect(0, 0, Gutter, bounds.Height));
        context.DrawLine(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), new Point(Gutter, 0), new Point(Gutter, bounds.Height));
        DrawLabel(context, "Time", 8, 7, GraphicalProfile.Muted, 11);
        DrawLabel(context, "Time Segment", 8, RulerHeight + 10, GraphicalProfile.Text, 12);
        var y = RulerHeight + TimeSegmentHeight;
        if (_document is null)
            return;
        foreach (var lane in FourDTimelineModel.CameraLanes(_document, _duration))
        {
            DrawSwatch(context, 8, y + 6, Color.Parse(FourDTimelineModel.CameraPalette[lane.ColorIndex]));
            var live = lane.Live.Any(clip => _time + 0.0001f >= clip.Start && _time < clip.End - 0.0001f)
                || lane.Live.Any(clip => Math.Abs(_time - _duration) < 0.0001f && Math.Abs(clip.End - _duration) < 0.0001f);
            var name = lane.Rail ? lane.Name + " · rail" : lane.Name;
            if (live)
                name += "  live";
            DrawLabel(context, name, 24, y + 4, live ? GraphicalProfile.Text : GraphicalProfile.Muted, 11);
            y += LaneHeight;
        }

        foreach (var lane in FourDTimelineModel.AnimLanes(_document))
        {
            DrawLabel(context, lane.Name, 8, y + 4, GraphicalProfile.Muted, 11);
            y += LaneHeight;
        }
    }

    private void DrawRuler(DrawingContext context, double timeWidth)
    {
        var pen = new Pen(new SolidColorBrush(GraphicalProfile.Border), 1);
        context.DrawLine(pen, new Point(Gutter, RulerHeight), new Point(Gutter + timeWidth, RulerHeight));
        var step = TickStep(timeWidth);
        for (var t = 0f; t <= _duration + 0.0001f; t += step)
        {
            var x = XAt(t, timeWidth);
            var major = Math.Abs(t % (step * 2)) < 0.0001f || t < 0.0001f || Math.Abs(t - _duration) < 0.0001f;
            context.DrawLine(pen, new Point(x, major ? 8 : 16), new Point(x, RulerHeight));
            if (major)
                DrawLabel(context, t.ToString("0.##", CultureInfo.InvariantCulture), x + 3, 2, GraphicalProfile.Muted, 10);
        }
    }

    private void DrawTimeSegments(DrawingContext context, double timeWidth)
    {
        if (_document is null)
            return;
        var y = RulerHeight + 5;
        var height = TimeSegmentHeight - 10;
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.Background), new Rect(Gutter, RulerHeight, timeWidth, TimeSegmentHeight));
        foreach (var clip in FourDTimelineModel.Clips(_document, _duration))
        {
            var x = XAt(clip.Start, timeWidth);
            var w = Math.Max(2, XAt(clip.End, timeWidth) - x);
            if (clip.CameraIds.Count <= 1)
            {
                var color = clip.CameraIds.Count == 0
                    ? GraphicalProfile.Muted
                    : Color.Parse(FourDTimelineModel.CameraPalette[FourDTimelineModel.ColorIndex(_document, clip.CameraIds[0])]);
                context.FillRectangle(new SolidColorBrush(color), new Rect(x, y, w, height));
            }
            else
            {
                var band = height / clip.CameraIds.Count;
                for (var i = 0; i < clip.CameraIds.Count; i++)
                {
                    var color = Color.Parse(FourDTimelineModel.CameraPalette[FourDTimelineModel.ColorIndex(_document, clip.CameraIds[i])]);
                    context.FillRectangle(new SolidColorBrush(color), new Rect(x, y + i * band, w, band));
                }
            }

            var label = ClipLabel(clip);
            if (w > 42)
                DrawLabel(context, label, x + 6, y + 5, GraphicalProfile.OnAccentFill, 11);
        }
    }

    private void DrawCameraLanes(DrawingContext context, double timeWidth)
    {
        if (_document is null)
            return;
        var y = RulerHeight + TimeSegmentHeight;
        var alt = false;
        foreach (var lane in FourDTimelineModel.CameraLanes(_document, _duration))
        {
            if (alt)
                context.FillRectangle(new SolidColorBrush(GraphicalProfile.Background), new Rect(Gutter, y, timeWidth, LaneHeight));
            alt = !alt;
            var color = Color.Parse(FourDTimelineModel.CameraPalette[lane.ColorIndex]);
            var mid = y + LaneHeight / 2;
            if (lane.Rail)
            {
                var railPen = new Pen(new SolidColorBrush(color), 1.5);
                context.DrawLine(railPen, new Point(XAt(0, timeWidth), mid), new Point(XAt(_duration, timeWidth), mid));
                for (var t = 0f; t <= _duration + 0.0001f; t += Math.Max(1f, _duration / 15f))
                {
                    var x = XAt(t, timeWidth);
                    context.DrawLine(railPen, new Point(x, mid - 4), new Point(x + 5, mid));
                    context.DrawLine(railPen, new Point(x, mid + 4), new Point(x + 5, mid));
                }
            }

            foreach (var clip in lane.Live)
            {
                var x = XAt(clip.Start, timeWidth);
                var w = Math.Max(3, XAt(clip.End, timeWidth) - x);
                context.FillRectangle(new SolidColorBrush(color), new Rect(x, y + 5, w, LaneHeight - 10));
            }

            y += LaneHeight;
        }
    }

    private void DrawAnimLanes(DrawingContext context, double timeWidth)
    {
        if (_document is null)
            return;
        var y = RulerHeight + TimeSegmentHeight + FourDTimelineModel.CameraLanes(_document, _duration).Count * LaneHeight;
        foreach (var lane in FourDTimelineModel.AnimLanes(_document))
        {
            var mid = y + LaneHeight / 2;
            context.DrawLine(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), new Point(Gutter, mid), new Point(Gutter + timeWidth, mid));
            foreach (var key in lane.Keys)
                DrawKey(context, XAt(key, timeWidth), mid, GraphicalProfile.Accent);
            y += LaneHeight;
        }
    }

    private void DrawCuts(DrawingContext context, double timeWidth, double height)
    {
        if (_document is null)
            return;
        foreach (var cut in FourDTimelineModel.Cuts(_document, _duration))
        {
            var incoming = cut.CameraIds.Count > 0
                ? Color.Parse(FourDTimelineModel.CameraPalette[FourDTimelineModel.ColorIndex(_document, cut.CameraIds[0])])
                : GraphicalProfile.Action;
            var pen = new Pen(new SolidColorBrush(incoming), 2);
            var x = XAt(cut.Time, timeWidth);
            context.DrawLine(pen, new Point(x, 0), new Point(x, height));
            var flag = new StreamGeometry();
            using (var geo = flag.Open())
            {
                geo.BeginFigure(new Point(x, 0), true);
                geo.LineTo(new Point(x + 10, 0));
                geo.LineTo(new Point(x, 10));
                geo.EndFigure(true);
            }

            context.DrawGeometry(new SolidColorBrush(incoming), null, flag);
        }

        foreach (var jump in FourDTimelineModel.Jumps(_document, _duration))
        {
            var x = XAt(jump.Time, timeWidth);
            var lanes = FourDTimelineModel.CameraLanes(_document, _duration);
            var y = RulerHeight + TimeSegmentHeight;
            foreach (var lane in lanes)
            {
                if (jump.ToCameraIds.Contains(lane.Id))
                    DrawJumpMark(context, x, y + LaneHeight / 2, Color.Parse(FourDTimelineModel.CameraPalette[lane.ColorIndex]), incoming: true);
                else if (jump.FromCameraIds.Contains(lane.Id))
                    DrawJumpMark(context, x, y + LaneHeight / 2, Color.Parse(FourDTimelineModel.CameraPalette[lane.ColorIndex]), incoming: false);
                y += LaneHeight;
            }
        }
    }

    private void DrawPlayhead(DrawingContext context, double timeWidth, double height)
    {
        var x = XAt(_time, timeWidth);
        var pen = new Pen(new SolidColorBrush(GraphicalProfile.Accent), 1.5);
        context.DrawLine(pen, new Point(x, 0), new Point(x, height));
        var head = new StreamGeometry();
        using (var geo = head.Open())
        {
            geo.BeginFigure(new Point(x - 7, 0), true);
            geo.LineTo(new Point(x + 7, 0));
            geo.LineTo(new Point(x, 10));
            geo.EndFigure(true);
        }

        context.DrawGeometry(new SolidColorBrush(GraphicalProfile.Accent), null, head);
        DrawLabel(context, _time.ToString("0.00", CultureInfo.InvariantCulture), Math.Min(x + 8, Gutter + timeWidth - 36), 12, GraphicalProfile.Accent, 10);
    }

    private string ClipLabel(FourDTimelineModel.ShotClip clip)
    {
        if (_document is null || clip.CameraIds.Count == 0)
            return "Cut";
        if (clip.CameraIds.Count == 1)
            return _document.Find(clip.CameraIds[0])?.Name ?? "Camera";
        return clip.Layout == StageProgramResolver.Grid ? "2×2" : "Multicam";
    }

    private double DesiredCanvasHeight(SceneDocument document)
    {
        var rows = FourDTimelineModel.CameraLanes(document, FourDTimelineModel.Duration(document)).Count
            + FourDTimelineModel.AnimLanes(document).Count;
        return Math.Max(196, RulerHeight + TimeSegmentHeight + rows * LaneHeight + Pad);
    }

    private float TimeAt(double x)
    {
        var timeWidth = Math.Max(1, Bounds.Width - Gutter - Pad);
        var t = (float)((x - Gutter) / timeWidth * _duration);
        return Math.Clamp(t, 0, _duration);
    }

    private double XAt(float time, double timeWidth) =>
        Gutter + time / Math.Max(_duration, 0.01f) * timeWidth;

    private float SnapWindow()
    {
        var timeWidth = Math.Max(1, Bounds.Width - Gutter - Pad);
        return (float)(8 / timeWidth * _duration);
    }

    private float TickStep(double timeWidth)
    {
        var target = _duration / Math.Max(1, timeWidth / 72);
        if (target <= 0.25f) return 0.25f;
        if (target <= 0.5f) return 0.5f;
        if (target <= 1f) return 1f;
        if (target <= 2f) return 2f;
        if (target <= 5f) return 5f;
        return 10f;
    }

    private static void DrawJumpMark(DrawingContext context, double x, double y, Color color, bool incoming)
    {
        var mark = new StreamGeometry();
        using (var geo = mark.Open())
        {
            if (incoming)
            {
                geo.BeginFigure(new Point(x, y - 6), true);
                geo.LineTo(new Point(x + 7, y));
                geo.LineTo(new Point(x, y + 6));
            }
            else
            {
                geo.BeginFigure(new Point(x, y - 6), true);
                geo.LineTo(new Point(x - 7, y));
                geo.LineTo(new Point(x, y + 6));
            }

            geo.EndFigure(true);
        }

        context.DrawGeometry(new SolidColorBrush(color), null, mark);
    }

    private static void DrawKey(DrawingContext context, double x, double y, Color color)
    {
        var diamond = new StreamGeometry();
        using (var geo = diamond.Open())
        {
            geo.BeginFigure(new Point(x, y - 5), true);
            geo.LineTo(new Point(x + 4, y));
            geo.LineTo(new Point(x, y + 5));
            geo.LineTo(new Point(x - 4, y));
            geo.EndFigure(true);
        }

        context.DrawGeometry(new SolidColorBrush(color), null, diamond);
    }

    private static void DrawSwatch(DrawingContext context, double x, double y, Color color) =>
        context.FillRectangle(new SolidColorBrush(color), new Rect(x, y, 10, 10));

    private static void DrawLabel(DrawingContext context, string text, double x, double y, Color color, double size)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(GraphicalProfile.BodyFont),
            size,
            new SolidColorBrush(color));
        context.DrawText(formatted, new Point(x, y));
    }
}
