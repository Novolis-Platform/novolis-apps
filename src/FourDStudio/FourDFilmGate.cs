using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;
using SkiaSharp;

namespace FourDStudio;

/// <summary>Draws the 16:9 publication frame over the live viewport.</summary>
internal sealed class FourDFilmGateOverlay : Control
{
    public FourDFilmGateOverlay()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public override void Render(DrawingContext context)
    {
        var gate = Fit(Bounds.Width, Bounds.Height);
        if (gate.Width <= 1 || gate.Height <= 1)
            return;

        var background = GraphicalProfile.Background;
        var dim = new SolidColorBrush(Color.FromArgb(168, background.R, background.G, background.B));
        if (gate.Y > 0.5)
        {
            context.FillRectangle(dim, new Rect(0, 0, Bounds.Width, gate.Y));
            context.FillRectangle(dim, new Rect(0, gate.Bottom, Bounds.Width, Bounds.Height - gate.Bottom));
        }

        if (gate.X > 0.5)
        {
            context.FillRectangle(dim, new Rect(0, 0, gate.X, Bounds.Height));
            context.FillRectangle(dim, new Rect(gate.Right, 0, Bounds.Width - gate.Right, Bounds.Height));
        }

        var pen = new Pen(GraphicalProfile.AccentBrush, 1.5);
        context.DrawRectangle(null, pen, gate.Deflate(0.75));
    }

    internal static void PaintOntoWindowPng(string path, Control window, Control viewport)
    {
        if (!File.Exists(path))
            return;
        var origin = viewport.TranslatePoint(new Point(0, 0), window);
        if (origin is null)
            return;

        using var decoded = SKBitmap.Decode(path);
        if (decoded is null)
            return;
        using var loaded = decoded.Copy();
        if (loaded is null)
            return;

        var destX = (int)System.Math.Round(origin.Value.X);
        var destY = (int)System.Math.Round(origin.Value.Y);
        var destW = System.Math.Max(1, (int)System.Math.Round(viewport.Bounds.Width));
        var destH = System.Math.Max(1, (int)System.Math.Round(viewport.Bounds.Height));
        var gate = Fit(destW, destH);
        var background = GraphicalProfile.Background;
        var dim = new SKColor(background.R, background.G, background.B, 168);
        var accent = GraphicalProfile.Accent;
        using (var canvas = new SKCanvas(loaded))
        using (var dimPaint = new SKPaint { Color = dim, Style = SKPaintStyle.Fill })
        using (var border = new SKPaint
        {
            Color = new SKColor(accent.R, accent.G, accent.B, accent.A),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true,
        })
        {
            canvas.Save();
            canvas.ClipRect(new SKRect(destX, destY, destX + destW, destY + destH));
            if (gate.Y > 0.5)
            {
                canvas.DrawRect(destX, destY, destW, (float)gate.Y, dimPaint);
                canvas.DrawRect(destX, destY + (float)gate.Bottom, destW, destH - (float)gate.Bottom, dimPaint);
            }

            if (gate.X > 0.5)
            {
                canvas.DrawRect(destX, destY, (float)gate.X, destH, dimPaint);
                canvas.DrawRect(destX + (float)gate.Right, destY, destW - (float)gate.Right, destH, dimPaint);
            }

            canvas.DrawRect(
                destX + (float)gate.X + 0.75f,
                destY + (float)gate.Y + 0.75f,
                (float)gate.Width - 1.5f,
                (float)gate.Height - 1.5f,
                border);
            canvas.Restore();
        }

        using var image = SKImage.FromBitmap(loaded);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null)
            return;
        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
            data.SaveTo(stream);
        File.Copy(temp, path, overwrite: true);
        File.Delete(temp);
    }

    internal static Rect Fit(double width, double height)
    {
        const double aspect = 16.0 / 9.0;
        if (width <= 1 || height <= 1)
            return default;
        if (width / height > aspect)
        {
            var framed = height * aspect;
            return new Rect((width - framed) * 0.5, 0, framed, height);
        }

        var framedHeight = width / aspect;
        return new Rect(0, (height - framedHeight) * 0.5, width, framedHeight);
    }
}
