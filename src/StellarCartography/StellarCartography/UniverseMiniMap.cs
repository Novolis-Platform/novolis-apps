using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Novolis.Avalonia.StarMap;

namespace StellarCartography;

/// <summary>A small copy of the chart. The chart inset shows the camera. The selection inset shows only the chosen stars.</summary>
internal sealed class UniverseMiniMap : Control
{
    const int PlotCap = 2400;

    static readonly IBrush Field = new SolidColorBrush(Color.FromArgb(230, 11, 16, 32));
    static readonly IBrush Star = new SolidColorBrush(Color.FromArgb(200, 214, 220, 232));
    static readonly IBrush Chosen = new SolidColorBrush(Color.Parse("#ffd166"));
    static readonly IPen Frame = new Pen(new SolidColorBrush(Color.Parse("#536783")), 1);
    static readonly IPen ViewportPen = new Pen(new SolidColorBrush(Color.Parse("#ffd166")), 1.5);
    static readonly Typeface CaptionFace = new("Segoe UI,sans-serif");

    IReadOnlyList<StarMapPoint> _points = [];
    HashSet<string> _chosen = new(StringComparer.OrdinalIgnoreCase);
    double _minX;
    double _maxX;
    double _minY;
    double _maxY;
    double _cameraX;
    double _cameraY;
    double _cameraScale = 1;
    Size _mainViewport;
    bool _dragging;

    public UniverseMiniMap()
    {
        MinWidth = 180;
        MinHeight = 110;
        ClipToBounds = true;
    }

    public string Caption { get; set; } = "";

    public bool ShowViewport { get; set; }

    public event Action<double, double>? CenterRequested;

    public void SetPoints(IReadOnlyList<StarMapPoint> points, IReadOnlyCollection<string> chosen)
    {
        _points = points ?? [];
        _chosen = new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase);
        Fit();
        InvalidateVisual();
    }

    public void SetViewport(double cameraX, double cameraY, double cameraScale, Size mainViewport)
    {
        _cameraX = cameraX;
        _cameraY = cameraY;
        _cameraScale = cameraScale < 0.000001 ? 0.000001 : cameraScale;
        _mainViewport = mainViewport;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Field, bounds);
        context.DrawRectangle(null, Frame, new Rect(0.5, 0.5, Math.Max(0, Bounds.Width - 1), Math.Max(0, Bounds.Height - 1)));
        if (_points.Count == 0 || Bounds.Width <= 2 || Bounds.Height <= 2)
        {
            DrawCaption(context, Caption.Length == 0 ? "Empty" : Caption);
            return;
        }

        Fit();
        DrawStars(context);
        if (ShowViewport)
            DrawViewport(context);
        DrawCaption(context, Caption);
    }

    void DrawStars(DrawingContext context)
    {
        var step = _points.Count <= PlotCap ? 1 : _points.Count / PlotCap;
        for (var i = 0; i < _points.Count; i += step)
            DrawStar(context, _points[i], emphasized: false);
        foreach (var point in _points)
        {
            if (_chosen.Contains(point.Id))
                DrawStar(context, point, emphasized: true);
        }
    }

    void DrawStar(DrawingContext context, StarMapPoint point, bool emphasized)
    {
        var screen = ToScreen(point.X, point.Y);
        var radius = emphasized ? 3.2 : 0.9;
        context.DrawEllipse(emphasized ? Chosen : Star, null, screen, radius, radius);
    }

    void DrawViewport(DrawingContext context)
    {
        var halfWidth = _mainViewport.Width / (2 * _cameraScale);
        var halfHeight = _mainViewport.Height / (2 * _cameraScale);
        var topLeft = ToScreen(_cameraX - halfWidth, _cameraY + halfHeight);
        var bottomRight = ToScreen(_cameraX + halfWidth, _cameraY - halfHeight);
        context.DrawRectangle(
            null,
            ViewportPen,
            new Rect(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y));
    }

    void DrawCaption(DrawingContext context, string caption)
    {
        var text = new FormattedText(
            caption,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            CaptionFace,
            11,
            Chosen);
        context.DrawText(text, new Point(8, 6));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _points.Count == 0)
            return;
        _dragging = true;
        e.Pointer.Capture(this);
        Publish(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_dragging || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Publish(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _dragging = false;
        e.Pointer.Capture(null);
    }

    void Publish(Point screen) => CenterRequested?.Invoke(ToWorld(screen).X, ToWorld(screen).Y);

    void Fit()
    {
        if (_points.Count == 0)
            return;
        _minX = _points[0].X;
        _maxX = _points[0].X;
        _minY = _points[0].Y;
        _maxY = _points[0].Y;
        foreach (var point in _points)
            Include(point.X, point.Y);
        var span = Math.Max(_maxX - _minX, _maxY - _minY);
        if (span < 1e-6)
            span = 1;
        var pad = span * 0.12;
        _minX -= pad;
        _maxX += pad;
        _minY -= pad;
        _maxY += pad;
    }

    void Include(double x, double y)
    {
        if (x < _minX)
            _minX = x;
        if (x > _maxX)
            _maxX = x;
        if (y < _minY)
            _minY = y;
        if (y > _maxY)
            _maxY = y;
    }

    Point ToScreen(double x, double y)
    {
        var place = Placement();
        return new Point(place.OriginX + (x * place.Scale), place.OriginY - (y * place.Scale));
    }

    Point ToWorld(Point screen)
    {
        var place = Placement();
        if (place.Scale < 1e-9)
            return new Point(_cameraX, _cameraY);
        return new Point((screen.X - place.OriginX) / place.Scale, (place.OriginY - screen.Y) / place.Scale);
    }

    (double Scale, double OriginX, double OriginY) Placement()
    {
        var width = Math.Max(_maxX - _minX, 1e-6);
        var height = Math.Max(_maxY - _minY, 1e-6);
        var scale = Math.Min(Bounds.Width / width, Bounds.Height / height);
        var originX = ((Bounds.Width - (width * scale)) / 2) - (_minX * scale);
        var originY = ((Bounds.Height - (height * scale)) / 2) + (_maxY * scale);
        return (scale, originX, originY);
    }
}
