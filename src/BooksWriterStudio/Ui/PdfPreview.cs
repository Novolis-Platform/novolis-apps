using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Markdown;

namespace BooksWriterStudio.Ui;

/// <summary>Print-page preview. Zoom is a multiple of the pane width, kept across chapter changes.</summary>
internal sealed class PdfPreview : UserControl
{
    readonly ScrollViewer _scroll = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
    readonly StackPanel _pages = new()
    {
        Margin = new Thickness(16),
        Spacing = 12,
        HorizontalAlignment = HorizontalAlignment.Center,
    };
    readonly List<Image> _images = [];
    readonly Button _save;
    double _zoom = MarkdownZoom.Default;

    public PdfPreview(Button save)
    {
        _save = save;
        _save.HorizontalAlignment = HorizontalAlignment.Right;
        _save.Margin = new Thickness(8, 2);
        DockPanel.SetDock(_save, Dock.Top);
        _scroll.Content = _pages;
        Content = new DockPanel { Children = { _save, _scroll } };
        _scroll.SizeChanged += (_, _) => Fit();
        CtrlScrollZoom.Attach(_scroll, () => Zoom, value => Zoom = value);
    }

    public event EventHandler<double>? ZoomChanged;

    public double Zoom
    {
        get => _zoom;
        set
        {
            var next = Math.Clamp(value, MarkdownZoom.Minimum, MarkdownZoom.Maximum);
            if (Math.Abs(next - _zoom) < 0.0001)
                return;
            _zoom = next;
            Fit();
            ZoomChanged?.Invoke(this, next);
        }
    }

    public void Show(IReadOnlyList<byte[]> pages, string? note, bool canSave)
    {
        _save.IsEnabled = canSave;
        _pages.Children.Clear();
        _images.Clear();
        if (!string.IsNullOrWhiteSpace(note))
        {
            _pages.Children.Add(new TextBlock
            {
                Text = note,
                Foreground = GraphicalProfile.TextBrush,
                Opacity = 0.62,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        if (pages.Count == 0)
        {
            _pages.Children.Add(new TextBlock
            {
                Text = "The page is rendering.",
                Foreground = GraphicalProfile.TextBrush,
                Opacity = 0.62,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        foreach (var png in pages)
        {
            using var stream = new MemoryStream(png);
            var image = new Image
            {
                Source = new Bitmap(stream),
                Stretch = Stretch.Uniform,
            };
            _images.Add(image);
            _pages.Children.Add(new Border
            {
                BorderBrush = GraphicalProfile.BorderBrush,
                BorderThickness = new Thickness(1),
                Child = image,
            });
        }

        Fit();
        _scroll.Offset = default;
    }

    void Fit()
    {
        var viewport = _scroll.Bounds.Width;
        if (viewport < 32 || _images.Count == 0)
            return;

        var width = Math.Max(120, (viewport - 32) * _zoom);
        _scroll.HorizontalScrollBarVisibility = _zoom > 1.01
            ? ScrollBarVisibility.Auto
            : ScrollBarVisibility.Disabled;
        foreach (var image in _images)
        {
            image.Width = width;
            if (image.Source is Bitmap bitmap && bitmap.PixelSize.Width > 0)
                image.Height = width * bitmap.PixelSize.Height / bitmap.PixelSize.Width;
        }
    }
}
