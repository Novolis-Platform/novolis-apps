using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;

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
