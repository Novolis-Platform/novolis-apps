using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace CadStudio;

/// <summary>Zoomable 4K still viewer: wheel zoom, drag pan, fit and 100%.</summary>
internal sealed class CadStudioRenderViewer : Border, IDisposable
{
    readonly Bitmap _bitmap;
    readonly Image _image;
    readonly Canvas _canvas;
    readonly TextBlock _zoomLabel;
    double _zoom = 1;
    double _fitZoom = 1;
    Point _pan;
    Point? _drag;
    Point _dragPan;
    bool _fitted = true;
    bool _disposed;

    public CadStudioRenderViewer(string path)
    {
        _bitmap = new Bitmap(path);
        _image = new Image
        {
            Source = _bitmap,
            Stretch = Stretch.Fill,
        };
        _canvas = new Canvas
        {
            ClipToBounds = true,
            Background = GraphicalProfile.BackgroundBrush,
            Children = { _image },
        };
        AgentProperties.SetId(_canvas, "cad.studio.render.canvas");
        Child = _canvas;
        Background = GraphicalProfile.BackgroundBrush;
        ClipToBounds = true;
        Focusable = true;

        _zoomLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0),
            MinWidth = 52,
        };
        AgentProperties.SetId(_zoomLabel, "cad.studio.render.zoom");

        var zoomOut = ToolButton("−", "cad.studio.render.zoomOut", () => ZoomAt(Center(), 1 / 1.25));
        var zoomIn = ToolButton("+", "cad.studio.render.zoomIn", () => ZoomAt(Center(), 1.25));
        var fit = ToolButton("Fit", "cad.studio.render.zoomFit", Fit);
        var actual = ToolButton("100%", "cad.studio.render.zoomActual", () => SetZoom(1, Center()));
        Toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { zoomOut, zoomIn, fit, actual, _zoomLabel },
        };

        _canvas.PointerWheelChanged += OnWheel;
        _canvas.PointerPressed += OnPressed;
        _canvas.PointerMoved += OnMoved;
        _canvas.PointerReleased += OnReleased;
        _canvas.SizeChanged += (_, _) =>
        {
            if (_fitted)
                Fit();
            else
                Apply();
        };
    }

    public Control Toolbar { get; }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _image.Source = null;
        _bitmap.Dispose();
    }

    static Button ToolButton(string text, string id, Action click)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(4, 8, 0, 8),
            MinWidth = 36,
        };
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => click();
        return button;
    }

    Point Center() => new(_canvas.Bounds.Width * 0.5, _canvas.Bounds.Height * 0.5);

    void Fit()
    {
        if (_canvas.Bounds.Width < 2 || _canvas.Bounds.Height < 2)
            return;
        _fitZoom = System.Math.Min(
            _canvas.Bounds.Width / _bitmap.PixelSize.Width,
            _canvas.Bounds.Height / _bitmap.PixelSize.Height);
        _zoom = _fitZoom;
        _fitted = true;
        _pan = new Point(
            (_canvas.Bounds.Width - _bitmap.PixelSize.Width * _zoom) * 0.5,
            (_canvas.Bounds.Height - _bitmap.PixelSize.Height * _zoom) * 0.5);
        Apply();
    }

    void SetZoom(double zoom, Point anchor)
    {
        _fitted = false;
        ZoomAt(anchor, zoom / _zoom);
    }

    void ZoomAt(Point anchor, double factor)
    {
        var next = System.Math.Clamp(_zoom * factor, _fitZoom * 0.25, 8);
        if (System.Math.Abs(next - _zoom) < 1e-6)
            return;
        var imageX = (anchor.X - _pan.X) / _zoom;
        var imageY = (anchor.Y - _pan.Y) / _zoom;
        _zoom = next;
        _fitted = System.Math.Abs(_zoom - _fitZoom) < 1e-4;
        _pan = new Point(anchor.X - imageX * _zoom, anchor.Y - imageY * _zoom);
        Apply();
    }

    void Apply()
    {
        _image.Width = _bitmap.PixelSize.Width * _zoom;
        _image.Height = _bitmap.PixelSize.Height * _zoom;
        Canvas.SetLeft(_image, _pan.X);
        Canvas.SetTop(_image, _pan.Y);
        _zoomLabel.Text = $"{_zoom * 100:0}%";
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        var factor = e.Delta.Y > 0 ? 1.25 : 1 / 1.25;
        ZoomAt(e.GetPosition(_canvas), factor);
        e.Handled = true;
    }

    void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed)
            return;
        _drag = e.GetPosition(_canvas);
        _dragPan = _pan;
        e.Pointer.Capture(_canvas);
        e.Handled = true;
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is not { } start)
            return;
        var now = e.GetPosition(_canvas);
        _pan = new Point(_dragPan.X + now.X - start.X, _dragPan.Y + now.Y - start.Y);
        _fitted = false;
        Apply();
        e.Handled = true;
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        _drag = null;
        e.Pointer.Capture(null);
    }
}
