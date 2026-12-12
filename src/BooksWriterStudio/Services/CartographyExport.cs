using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Novolis.Astro.Abstractions;

namespace BooksWriterStudio.Services;

internal enum CartographyExportKind
{
    Png,
    Svg,
}

internal static class CartographyPngExporter
{
    public static bool TryWrite(Control control, string path)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            control.UpdateLayout();
            var width = Math.Max(2, (int)Math.Ceiling(control.Bounds.Width));
            var height = Math.Max(2, (int)Math.Ceiling(control.Bounds.Height));
            if (control.Bounds.Width < 2 || control.Bounds.Height < 2)
                return false;

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(control);
            using var stream = File.Create(path);
            bitmap.Save(stream, PngBitmapEncoderOptions.Default);
            return stream.Length > 32;
        }
        catch
        {
            return false;
        }
    }
}

internal static class CartographySvgExporter
{
    const string Background = "#0b1020";
    const string Grid = "#263750";
    const string Axis = "#8091aa";
    const string Text = "#e8edf5";
    const string Muted = "#9ba9bc";

    public static bool TryWrite(
        CartographyProject project,
        CartographyProjection projection,
        IReadOnlyList<CartographyRouteEdge> network,
        IReadOnlyList<CartographyRouteEdge> route,
        string path,
        bool showLabels = true,
        bool solSectorView = false,
        int width = 1600,
        int height = 1000)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (width < 200 || height < 200)
            return false;

        var svg = Compose(project, projection, network, route, width, height, showLabels, solSectorView);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, svg, new UTF8Encoding(false));
        return new FileInfo(path).Length > 100;
    }

    internal static string Compose(
        CartographyProject project,
        CartographyProjection projection,
        IReadOnlyList<CartographyRouteEdge> network,
        IReadOnlyList<CartographyRouteEdge> route,
        int width,
        int height,
        bool showLabels = true,
        bool solSectorView = false)
    {
        var anchor = project.Anchor ?? project.Stars.FirstOrDefault()
            ?? throw new InvalidOperationException("A cartography map needs at least one point.");
        var stars = solSectorView
            ? project.Stars.Where(star => CartographySectors.IsSolSector(star, project)).ToArray()
            : project.Stars.ToArray();
        var points = stars
            .Select(star => new Projected(star, CartographyProjectionMath.Project(star, anchor, projection)))
            .ToList();
        var frame = solSectorView
            ? BuildSolSectorFrame(project, anchor)
            : new SectorFrame([], []);
        var allPoints = points.Concat(frame.Points).ToArray();
        var pointMap = allPoints
            .ToDictionary(point => point.Star.Id, StringComparer.OrdinalIgnoreCase);
        var bounds = Bounds(allPoints.Select(point => point.Position));
        if (projection == CartographyProjection.GalacticPlane)
            bounds = CenterOnZeroX(bounds);
        var transform = MapTransform.Create(bounds, width, height);
        var builder = new StringBuilder(width * 3);
        builder.AppendLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} {height}\" role=\"img\" aria-label=\"{Escape(project.Title)}\">");
        builder.AppendLine($"  <rect width=\"{width}\" height=\"{height}\" fill=\"{Background}\"/>");
        builder.AppendLine($"  <text x=\"48\" y=\"42\" fill=\"{Text}\" font-family=\"Segoe UI, sans-serif\" font-size=\"24\" font-weight=\"600\">{Escape(project.Title)} · {Escape(CartographyProjectionMath.Title(projection))}</text>");
        builder.AppendLine($"  <text x=\"48\" y=\"68\" fill=\"{Muted}\" font-family=\"Segoe UI, sans-serif\" font-size=\"13\">+X rimward · +Y spinward · +Z galactic north · prime reference: {Escape(project.PrimeReferenceLabel)}</text>");
        if (projection == CartographyProjection.GalacticPlane)
        {
            var radialStart = CartographySectors.SolRadialBand * project.SectorBandLy;
            var radialEnd = (CartographySectors.SolRadialBand + 1) * project.SectorBandLy;
            var directionLabel = solSectorView
                ? $"↑ Galactic coreward · {CartographySectors.SolSectorCode} · Sol-containing 3.6° slice · {radialStart:0}–{radialEnd:0} ly"
                : "↑ Galactic coreward · Galactic core off-scale at local view";
            builder.AppendLine($"  <text x=\"{F((transform.Left + transform.Right) / 2)}\" y=\"{F(transform.Top - 14)}\" fill=\"{Axis}\" text-anchor=\"middle\" font-family=\"Segoe UI, sans-serif\" font-size=\"12\">{Escape(directionLabel)}</text>");
        }

        for (var i = 0; i <= 10; i++)
        {
            var fraction = i / 10d;
            var x = transform.Left + (transform.Width * fraction);
            var y = transform.Bottom - (transform.Height * fraction);
            builder.AppendLine($"  <line x1=\"{F(x)}\" y1=\"{F(transform.Top)}\" x2=\"{F(x)}\" y2=\"{F(transform.Bottom)}\" stroke=\"{Grid}\" stroke-width=\"1\"/>");
            builder.AppendLine($"  <line x1=\"{F(transform.Left)}\" y1=\"{F(y)}\" x2=\"{F(transform.Right)}\" y2=\"{F(y)}\" stroke=\"{Grid}\" stroke-width=\"1\"/>");
            builder.AppendLine($"  <text x=\"{F(x)}\" y=\"{F(transform.Bottom + 22)}\" fill=\"{Muted}\" text-anchor=\"middle\" font-family=\"Segoe UI, sans-serif\" font-size=\"11\">{F(bounds.MinX + (bounds.MaxX - bounds.MinX) * fraction)} ly</text>");
            builder.AppendLine($"  <text x=\"{F(transform.Left - 10)}\" y=\"{F(y + 4)}\" fill=\"{Muted}\" text-anchor=\"end\" font-family=\"Segoe UI, sans-serif\" font-size=\"11\">{F(bounds.MinY + (bounds.MaxY - bounds.MinY) * fraction)} ly</text>");
        }

        DrawEdges(builder, frame.Edges, pointMap, transform, "#5b8def", 1.5, 0.9);
        DrawEdges(builder, network, pointMap, transform, "#38506f", 1.2, 0.72);
        DrawEdges(builder, route, pointMap, transform, "#ffd166", 3.2, 1);

        foreach (var point in points)
        {
            var screen = transform.ToScreen(point.Position);
            var radius = CartographyVisuals.Radius(point.Star);
            var isAnchor = string.Equals(point.Star.Id, anchor.Id, StringComparison.OrdinalIgnoreCase);
            if (isAnchor)
            {
                builder.AppendLine($"  <circle cx=\"{F(screen.X)}\" cy=\"{F(screen.Y)}\" r=\"9\" fill=\"none\" stroke=\"#ffb088\" stroke-width=\"1.5\"/>");
                builder.AppendLine($"  <circle cx=\"{F(screen.X)}\" cy=\"{F(screen.Y)}\" r=\"4.5\" fill=\"#ff6b35\"/>");
            }
            builder.AppendLine($"  <circle cx=\"{F(screen.X)}\" cy=\"{F(screen.Y)}\" r=\"{radius}\" fill=\"{Color(point.Star.Kind, point.Star.SpectralClass)}\"/>");
            if (showLabels || isAnchor)
            {
                var sector = CartographySectors.Describe(point.Star, project).Code;
                builder.AppendLine($"  <text x=\"{F(screen.X + radius + 4)}\" y=\"{F(screen.Y + 4)}\" fill=\"{Text}\" font-family=\"Segoe UI, sans-serif\" font-size=\"12\">{Escape(point.Star.Name)} <tspan fill=\"{Muted}\">[{sector}]</tspan></text>");
            }
        }

        builder.AppendLine($"  <text x=\"{F((transform.Left + transform.Right) / 2)}\" y=\"{F(height - 24)}\" fill=\"{Axis}\" text-anchor=\"middle\" font-family=\"Segoe UI, sans-serif\" font-size=\"12\">{Escape(CartographyProjectionMath.HorizontalAxis(projection))}</text>");
        builder.AppendLine($"  <text x=\"18\" y=\"{F((transform.Top + transform.Bottom) / 2)}\" fill=\"{Axis}\" text-anchor=\"middle\" transform=\"rotate(-90 18 {(transform.Top + transform.Bottom) / 2:0.###})\" font-family=\"Segoe UI, sans-serif\" font-size=\"12\">{Escape(CartographyProjectionMath.VerticalAxis(projection))}</text>");
        builder.AppendLine("</svg>");
        return builder.ToString();
    }

    static SectorFrame BuildSolSectorFrame(CartographyProject project, CartographyStar anchor)
    {
        var corners = CartographySectors.SectorCorners(
            project,
            CartographySectors.SolAngularSlice,
            CartographySectors.SolRadialBand);
        var ids = Enumerable.Range(0, corners.Count)
            .Select(index => $"__sol-sector-frame-{index}")
            .ToArray();
        var points = corners.Select((corner, index) =>
        {
            var global = CartographySectors.PolarToCartesian(corner.RadiusLy, corner.AngleDegrees);
            var frameStar = new CartographyStar(ids[index], string.Empty, global.X, global.Y, 0);
            return new Projected(
                frameStar,
                CartographyProjectionMath.Project(frameStar, anchor, CartographyProjection.GalacticPlane));
        }).ToList();
        var (startAngle, endAngle) = CartographySectors.GlobalAngularBounds(
            project,
            CartographySectors.SolAngularSlice);
        var centerAngle = (startAngle + endAngle) / 2;
        var centerIds = new[]
        {
            "__sol-sector-frame-inner-center",
            "__sol-sector-frame-outer-center",
        };
        foreach (var (id, radius) in centerIds.Zip(
                     new[]
                     {
                         CartographySectors.SolRadialBand * project.SectorBandLy,
                         (CartographySectors.SolRadialBand + 1) * project.SectorBandLy,
                     }))
        {
            var global = CartographySectors.PolarToCartesian(radius, centerAngle);
            var frameStar = new CartographyStar(id, string.Empty, global.X, global.Y, 0);
            points.Add(new Projected(
                frameStar,
                CartographyProjectionMath.Project(frameStar, anchor, CartographyProjection.GalacticPlane)));
        }

        var edges = new List<CartographyRouteEdge>();
        for (var index = 0; index < ids.Length; index++)
        {
            edges.Add(new CartographyRouteEdge(
                $"__sol-sector-edge-{index}",
                ids[index],
                ids[(index + 1) % ids.Length],
                0,
                "primary"));
        }
        edges.Add(new CartographyRouteEdge(
            "__sol-sector-centerline",
            centerIds[0],
            centerIds[1],
            0,
            "secondary"));
        return new SectorFrame(points, edges);
    }

    static void DrawEdges(
        StringBuilder builder,
        IReadOnlyList<CartographyRouteEdge> edges,
        IReadOnlyDictionary<string, Projected> points,
        MapTransform transform,
        string color,
        double width,
        double opacity)
    {
        foreach (var edge in edges)
        {
            if (!points.TryGetValue(edge.FromId, out var from) || !points.TryGetValue(edge.ToId, out var to))
                continue;
            var a = transform.ToScreen(from.Position);
            var b = transform.ToScreen(to.Position);
            builder.AppendLine($"  <line x1=\"{F(a.X)}\" y1=\"{F(a.Y)}\" x2=\"{F(b.X)}\" y2=\"{F(b.Y)}\" stroke=\"{color}\" stroke-width=\"{F(width)}\" stroke-opacity=\"{F(opacity)}\" stroke-linecap=\"round\"/>");
        }
    }

    static Bounds2D Bounds(IEnumerable<(double X, double Y)> positions)
    {
        var values = positions.ToArray();
        if (values.Length == 0)
            return new Bounds2D(-1, 1, -1, 1);
        var minX = values.Min(point => point.X);
        var maxX = values.Max(point => point.X);
        var minY = values.Min(point => point.Y);
        var maxY = values.Max(point => point.Y);
        var span = Math.Max(maxX - minX, maxY - minY);
        if (span < 1e-6)
            span = 1;
        var pad = span * 0.08;
        return new Bounds2D(minX - pad, maxX + pad, minY - pad, maxY + pad);
    }

    static Bounds2D CenterOnZeroX(Bounds2D bounds)
    {
        var halfWidth = Math.Max(Math.Abs(bounds.MinX), Math.Abs(bounds.MaxX));
        return new Bounds2D(-halfWidth, halfWidth, bounds.MinY, bounds.MaxY);
    }

    static string Color(CartographyStarKind kind, SpectralClass spectralClass) => kind switch
    {
        CartographyStarKind.Capital => "#ffd166",
        CartographyStarKind.Hub => "#6ecf8e",
        CartographyStarKind.Relay => "#65b5ff",
        _ => CartographyVisuals.ColorHex(spectralClass),
    };

    static string Escape(string value) => value
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);

    static string F(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    readonly record struct Projected(CartographyStar Star, (double X, double Y) Position);

    readonly record struct SectorFrame(
        IReadOnlyList<Projected> Points,
        IReadOnlyList<CartographyRouteEdge> Edges);

    readonly record struct Bounds2D(double MinX, double MaxX, double MinY, double MaxY);

    readonly record struct MapTransform(double Left, double Top, double Right, double Bottom, Bounds2D Bounds)
    {
        public double Width => Right - Left;
        public double Height => Bottom - Top;

        public (double X, double Y) ToScreen((double X, double Y) point) =>
            (Left + ((point.X - Bounds.MinX) / (Bounds.MaxX - Bounds.MinX) * Width),
             Bottom - ((point.Y - Bounds.MinY) / (Bounds.MaxY - Bounds.MinY) * Height));

        public static MapTransform Create(Bounds2D bounds, int width, int height)
        {
            const double left = 90;
            const double top = 100;
            const double right = 42;
            const double bottom = 86;
            var availableWidth = width - left - right;
            var availableHeight = height - top - bottom;
            var dataWidth = Math.Max(1, bounds.MaxX - bounds.MinX);
            var dataHeight = Math.Max(1, bounds.MaxY - bounds.MinY);
            var scale = Math.Min(availableWidth / dataWidth, availableHeight / dataHeight);
            var mapWidth = dataWidth * scale;
            var mapHeight = dataHeight * scale;
            var mapLeft = left + ((availableWidth - mapWidth) / 2);
            var mapTop = top + ((availableHeight - mapHeight) / 2);
            return new MapTransform(mapLeft, mapTop, mapLeft + mapWidth, mapTop + mapHeight, bounds);
        }
    }
}
