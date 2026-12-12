using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Novolis.Avalonia.StarMap;

namespace BooksWriterStudio.Ui;

/// <summary>
/// Small navigation overview for the cartography viewport. It deliberately
/// receives already-projected map points, so it remains independent of books
/// and of the catalog's astronomy types.
/// </summary>
internal sealed class CartographyMiniMap : Control
{
    const string InternalPointPrefix = "__";

    static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.FromArgb(235, 11, 16, 32));
    static readonly IBrush StarBrush = new SolidColorBrush(Color.FromArgb(210, 232, 232, 232));
    static readonly IBrush AnchorBrush = new SolidColorBrush(Color.Parse("#ff6b35"));
    static readonly IBrush GalaxyBrush = new SolidColorBrush(Color.FromArgb(45, 91, 141, 190));
    static readonly IBrush GalaxyCoreBrush = new SolidColorBrush(Color.FromArgb(150, 255, 209, 102));
    static readonly IBrush SectorBrush = new SolidColorBrush(Color.FromArgb(72, 91, 141, 239));
    static readonly IBrush ActiveSectorBrush = new SolidColorBrush(Color.FromArgb(155, 255, 209, 102));
    static readonly IPen BorderPen = new Pen(new SolidColorBrush(Color.Parse("#536783")), 1);
    static readonly IPen ViewportPen = new Pen(new SolidColorBrush(Color.Parse("#ffd166")), 1.5);
    static readonly IPen SectorPen = new Pen(new SolidColorBrush(Color.Parse("#5b8def")), 1.2);
    static readonly IPen GalaxyPen = new Pen(new SolidColorBrush(Color.FromArgb(180, 91, 141, 190)), 1);
    static readonly IPen ActiveSectorPen = new Pen(new SolidColorBrush(Color.Parse("#ffd166")), 1.8);

    IReadOnlyList<StarMapPoint> _points = [];
    IReadOnlyList<StarMapEdge> _edges = [];
    string? _anchorId;
    double _anchorX;
    double _anchorY;
    double _cameraX;
    double _cameraY;
    double _cameraScale = 1;
    Size _mainViewport;
    Bounds2D _sceneBounds;
    MapTransform _transform;
    bool _hasScene;
    bool _dragging;
    bool _hasGalaxyOverview;
    double _galaxyRadiusLy;
    double _solGlobalX;
    double _solGlobalY;
    double _sectorInnerRadiusLy;
    double _sectorOuterRadiusLy;
    double _sectorStartDegrees;
    double _sectorEndDegrees;
    double _orientationAngleDegrees;
    string _sectorCode = "sector";
    bool _sliceActive;
    MapTransform _galaxyTransform;

    public CartographyMiniMap()
    {
        MinWidth = 180;
        MinHeight = 120;
        ClipToBounds = true;
    }

    /// <summary>Raised when the overview is clicked or dragged to a new center.</summary>
    public event Action<double, double>? CenterRequested;

    /// <summary>Sets the galaxy-scale context shown behind the current map view.</summary>
    public void SetGalaxyOverview(
        double galaxyRadiusLy,
        double solGlobalX,
        double solGlobalY,
        double sectorInnerRadiusLy,
        double sectorOuterRadiusLy,
        double sectorStartDegrees,
        double sectorEndDegrees,
        double orientationAngleDegrees,
        string sectorCode,
        bool sliceActive)
    {
        _galaxyRadiusLy = Math.Max(1, galaxyRadiusLy);
        _solGlobalX = solGlobalX;
        _solGlobalY = solGlobalY;
        _sectorInnerRadiusLy = Math.Clamp(sectorInnerRadiusLy, 0, _galaxyRadiusLy);
        _sectorOuterRadiusLy = Math.Clamp(sectorOuterRadiusLy, _sectorInnerRadiusLy, _galaxyRadiusLy);
        _sectorStartDegrees = sectorStartDegrees;
        _sectorEndDegrees = sectorEndDegrees;
        _orientationAngleDegrees = orientationAngleDegrees;
        _sectorCode = string.IsNullOrWhiteSpace(sectorCode) ? "sector" : sectorCode;
        _sliceActive = sliceActive;
        _hasGalaxyOverview = true;
        RebuildGalaxyTransform();
        InvalidateVisual();
    }

    public void SetScene(
        IReadOnlyList<StarMapPoint> points,
        IReadOnlyList<StarMapEdge> edges,
        string anchorId,
        double anchorX,
        double anchorY,
        double cameraX,
        double cameraY,
        double cameraScale,
        Size mainViewport)
    {
        _points = points ?? [];
        _edges = edges ?? [];
        _anchorId = anchorId;
        _anchorX = anchorX;
        _anchorY = anchorY;
        _cameraX = cameraX;
        _cameraY = cameraY;
        _cameraScale = Math.Max(0.000001, cameraScale);
        _mainViewport = mainViewport;
        _hasScene = _points.Count > 0;
        RebuildTransform();
        InvalidateVisual();
    }

    public void SetCamera(double cameraX, double cameraY, double cameraScale, Size mainViewport)
    {
        _cameraX = cameraX;
        _cameraY = cameraY;
        _cameraScale = Math.Max(0.000001, cameraScale);
        _mainViewport = mainViewport;
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        RebuildTransform();
        RebuildGalaxyTransform();
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !_hasScene)
            return;

        _dragging = true;
        e.Pointer.Capture(this);
        RequestCenter(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_dragging || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        RequestCenter(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        context.DrawRectangle(null, BorderPen, new Rect(0.5, 0.5, Math.Max(0, Bounds.Width - 1), Math.Max(0, Bounds.Height - 1)));

        if (Bounds.Width <= 2 || Bounds.Height <= 2)
            return;

        if (_hasGalaxyOverview)
        {
            RebuildGalaxyTransform();
            DrawGalaxyOverview(context);
            return;
        }

        if (!_hasScene)
            return;

        RebuildTransform();
        var pointsById = _points.ToDictionary(point => point.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var edge in _edges)
        {
            if (!pointsById.TryGetValue(edge.FromId, out var from)
                || !pointsById.TryGetValue(edge.ToId, out var to))
                continue;

            var pen = string.Equals(edge.BandTag, "primary", StringComparison.OrdinalIgnoreCase)
                ? SectorPen
                : new Pen(new SolidColorBrush(Color.FromArgb(150, 106, 122, 148)), 1);
            context.DrawLine(pen, _transform.ToScreen(from.X, from.Y), _transform.ToScreen(to.X, to.Y));
        }

        foreach (var point in _points)
        {
            if (point.Id.StartsWith(InternalPointPrefix, StringComparison.Ordinal))
                continue;

            var screen = _transform.ToScreen(point.X, point.Y);
            var isAnchor = string.Equals(point.Id, _anchorId, StringComparison.OrdinalIgnoreCase);
            context.DrawEllipse(
                isAnchor ? AnchorBrush : StarBrush,
                null,
                screen,
                isAnchor ? 2.8 : 0.8,
                isAnchor ? 2.8 : 0.8);
        }

        var viewportHalfWidth = _mainViewport.Width / (2 * _cameraScale);
        var viewportHalfHeight = _mainViewport.Height / (2 * _cameraScale);
        var topLeft = _transform.ToScreen(_cameraX - viewportHalfWidth, _cameraY + viewportHalfHeight);
        var bottomRight = _transform.ToScreen(_cameraX + viewportHalfWidth, _cameraY - viewportHalfHeight);
        var viewport = new Rect(
            topLeft.X,
            topLeft.Y,
            bottomRight.X - topLeft.X,
            bottomRight.Y - topLeft.Y);
        context.DrawRectangle(null, ViewportPen, viewport);

        var labelTypeface = new Typeface("Segoe UI,sans-serif");
        var label = new FormattedText(
            "overview · click to center",
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            labelTypeface,
            10,
            new SolidColorBrush(Color.Parse("#c8d0dc")));
        context.DrawText(label, new Point(8, 6));
    }

    void DrawGalaxyOverview(DrawingContext context)
    {
        var core = _galaxyTransform.ToScreen(0, 0);
        var rim = _galaxyTransform.ToScreen(_galaxyRadiusLy, 0);
        var galaxyRadius = Math.Abs(rim.X - core.X);

        context.DrawEllipse(GalaxyBrush, GalaxyPen, core, galaxyRadius, galaxyRadius);
        foreach (var fraction in new[] { 0.25, 0.5, 0.75 })
        {
            var radius = galaxyRadius * fraction;
            context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(75, 91, 141, 190)), 1), core, radius, radius);
        }

        var sectorGeometry = BuildSectorGeometry();
        var sectorFill = _sliceActive ? ActiveSectorBrush : SectorBrush;
        var sectorPen = _sliceActive ? ActiveSectorPen : SectorPen;
        context.DrawGeometry(sectorFill, sectorPen, sectorGeometry);

        var start = PolarToScreen(_galaxyRadiusLy, _sectorStartDegrees);
        var end = PolarToScreen(_galaxyRadiusLy, _sectorEndDegrees);
        context.DrawLine(sectorPen, core, start);
        context.DrawLine(sectorPen, core, end);

        var solOverview = GlobalToOverview(_solGlobalX, _solGlobalY);
        var sol = _galaxyTransform.ToScreen(solOverview.X, solOverview.Y);
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(180, 255, 176, 136)), 1), sol, 5, 5);
        context.DrawEllipse(AnchorBrush, null, sol, 2.8, 2.8);
        context.DrawEllipse(GalaxyCoreBrush, null, core, 2.8, 2.8);

        var typeface = new Typeface("Segoe UI,sans-serif");
        DrawText(context, "GALAXY · ↑ coreward · → spinward", new Point(8, 6), typeface, 10, "#c8d0dc");
        DrawText(context, "Core", new Point(core.X + 5, core.Y - 12), typeface, 9, "#ffd166");
        DrawText(context, "Sol", new Point(sol.X + 6, sol.Y - 4), typeface, 9, "#ffb088");
        DrawText(
            context,
            _sliceActive ? _sectorCode : $"{_sectorCode} reference",
            new Point(8, Bounds.Height - 17),
            typeface,
            10,
            _sliceActive ? "#ffd166" : "#8091aa");
    }

    StreamGeometry BuildSectorGeometry()
    {
        var geometry = new StreamGeometry();
        using var builder = geometry.Open();
        var segmentCount = 18;
        var innerStart = PolarToScreen(_sectorInnerRadiusLy, _sectorStartDegrees);
        builder.BeginFigure(innerStart, true);
        for (var index = 1; index <= segmentCount; index++)
        {
            var angle = _sectorStartDegrees
                + ((_sectorEndDegrees - _sectorStartDegrees) * index / segmentCount);
            var point = PolarToScreen(_sectorInnerRadiusLy, angle);
            builder.LineTo(point);
        }

        builder.LineTo(PolarToScreen(_sectorOuterRadiusLy, _sectorEndDegrees));
        for (var index = segmentCount - 1; index >= 0; index--)
        {
            var angle = _sectorStartDegrees
                + ((_sectorEndDegrees - _sectorStartDegrees) * index / segmentCount);
            builder.LineTo(PolarToScreen(_sectorOuterRadiusLy, angle));
        }

        builder.EndFigure(true);
        return geometry;
    }

    Point PolarToScreen(double radius, double degrees)
    {
        var globalX = radius * Math.Cos(degrees * Math.PI / 180);
        var globalY = radius * Math.Sin(degrees * Math.PI / 180);
        var overview = GlobalToOverview(globalX, globalY);
        return _galaxyTransform.ToScreen(overview.X, overview.Y);
    }

    (double X, double Y) GlobalToOverview(double globalX, double globalY)
    {
        var angle = _orientationAngleDegrees * Math.PI / 180;
        var outwardX = Math.Cos(angle);
        var outwardY = Math.Sin(angle);
        var spinwardX = -outwardY;
        var spinwardY = outwardX;
        return (
            (globalX * spinwardX) + (globalY * spinwardY),
            -((globalX * outwardX) + (globalY * outwardY)));
    }

    (double X, double Y) OverviewToGlobal((double X, double Y) overview)
    {
        var angle = _orientationAngleDegrees * Math.PI / 180;
        var outwardX = Math.Cos(angle);
        var outwardY = Math.Sin(angle);
        var spinwardX = -outwardY;
        var spinwardY = outwardX;
        return (
            (overview.Y * -outwardX) + (overview.X * spinwardX),
            (overview.Y * -outwardY) + (overview.X * spinwardY));
    }

    static void DrawText(
        DrawingContext context,
        string value,
        Point position,
        Typeface typeface,
        double size,
        string color)
    {
        var text = new FormattedText(
            value,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            typeface,
            size,
            new SolidColorBrush(Color.Parse(color)));
        context.DrawText(text, position);
    }

    void RequestCenter(Point screen)
    {
        var world = _hasGalaxyOverview
            ? OverviewToGlobal(_galaxyTransform.ToWorld(screen))
            : _transform.ToWorld(screen);
        CenterRequested?.Invoke(world.X, world.Y);
    }

    void RebuildTransform()
    {
        if (!_hasScene || Bounds.Width <= 2 || Bounds.Height <= 2)
            return;

        var minX = _points.Min(point => point.X);
        var maxX = _points.Max(point => point.X);
        var minY = _points.Min(point => point.Y);
        var maxY = _points.Max(point => point.Y);
        var span = Math.Max(maxX - minX, maxY - minY);
        if (span < 1e-6)
            span = 1;

        var pad = span * 0.08;
        _sceneBounds = new Bounds2D(minX - pad, maxX + pad, minY - pad, maxY + pad);
        _transform = MapTransform.Create(_sceneBounds, Bounds.Width, Bounds.Height);
    }

    void RebuildGalaxyTransform()
    {
        if (!_hasGalaxyOverview || Bounds.Width <= 2 || Bounds.Height <= 2)
            return;

        _galaxyTransform = MapTransform.Create(
            new Bounds2D(-_galaxyRadiusLy, _galaxyRadiusLy, -_galaxyRadiusLy, _galaxyRadiusLy),
            Bounds.Width,
            Bounds.Height);
    }

    readonly record struct Bounds2D(double MinX, double MaxX, double MinY, double MaxY);

    readonly record struct MapTransform(
        double Left,
        double Top,
        double Right,
        double Bottom,
        Bounds2D Bounds)
    {
        public Point ToScreen(double x, double y) => new(
            Left + ((x - Bounds.MinX) / (Bounds.MaxX - Bounds.MinX) * (Right - Left)),
            Bottom - ((y - Bounds.MinY) / (Bounds.MaxY - Bounds.MinY) * (Bottom - Top)));

        public (double X, double Y) ToWorld(Point point) => (
            Bounds.MinX + ((point.X - Left) / (Right - Left) * (Bounds.MaxX - Bounds.MinX)),
            Bounds.MaxY - ((point.Y - Top) / (Bottom - Top) * (Bounds.MaxY - Bounds.MinY)));

        public static MapTransform Create(Bounds2D bounds, double width, double height)
        {
            const double left = 6;
            const double top = 24;
            const double right = 6;
            const double bottom = 6;
            var availableWidth = Math.Max(1, width - left - right);
            var availableHeight = Math.Max(1, height - top - bottom);
            var dataWidth = Math.Max(1, bounds.MaxX - bounds.MinX);
            var dataHeight = Math.Max(1, bounds.MaxY - bounds.MinY);
            var scale = Math.Min(availableWidth / dataWidth, availableHeight / dataHeight);
            var mapWidth = dataWidth * scale;
            var mapHeight = dataHeight * scale;
            var mapLeft = left + ((availableWidth - mapWidth) / 2);
            var mapTop = top + ((availableHeight - mapHeight) / 2);
            return new MapTransform(
                mapLeft,
                mapTop,
                mapLeft + mapWidth,
                mapTop + mapHeight,
                bounds);
        }
    }
}
