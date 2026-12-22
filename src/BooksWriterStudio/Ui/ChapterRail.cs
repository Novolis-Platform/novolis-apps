using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

/// <summary>
/// Chapter navigator that survives page refreshes. Selection updates the active row
/// and leaves the scroll offset where the reader left it.
/// </summary>
internal sealed class ChapterRail : Border
{
    readonly ScrollViewer _scroll = new() { BringIntoViewOnFocusChange = false };
    readonly StackPanel _rows = new() { Margin = new Thickness(8, 4, 4, 8) };
    readonly List<Slot> _slots = [];
    string _catalog = "";
    Vector _offset;
    bool _keep;

    public ChapterRail()
    {
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        GraphicalProfileBinding.Bind(this, BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        BorderThickness = new Thickness(0, 0, 1, 0);
        ColumnsButton = new Button
        {
            Content = "Columns",
            Margin = new Thickness(8, 6, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            FontSize = 12,
        };
        GraphicalProfileBinding.Bind(ColumnsButton, Button.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        GraphicalProfileBinding.Bind(ColumnsButton, Button.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _scroll.Content = _rows;
        var host = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(ColumnsButton, Dock.Top);
        host.Children.Add(ColumnsButton);
        host.Children.Add(_scroll);
        Child = host;
    }

    public Button ColumnsButton { get; }

    public event EventHandler<string>? ChapterChosen;
    public event EventHandler<(string Path, bool Before)>? InsertRequested;

    public void Show(
        IReadOnlyList<ChapterLine> chapters,
        bool showPov,
        bool showLocation,
        bool showDate,
        bool showStatus)
    {
        var catalog = string.Join('\n', chapters.Select(static chapter => chapter.SourcePath ?? chapter.Id));
        if (!string.Equals(catalog, _catalog, StringComparison.Ordinal) || _slots.Count != chapters.Count)
        {
            _catalog = catalog;
            _offset = default;
            _keep = false;
            Rebuild(chapters, showPov, showLocation, showDate, showStatus);
            return;
        }

        _keep = true;
        for (var i = 0; i < chapters.Count; i++)
            Paint(_slots[i], chapters[i], showPov, showLocation, showDate, showStatus);
    }

    public void RefreshTheme()
    {
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        GraphicalProfileBinding.Bind(this, BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        foreach (var slot in _slots)
        {
            slot.Button.Background = slot.Button.BorderThickness.Left > 0
                ? GraphicalProfile.RaisedBrush
                : Brushes.Transparent;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_keep)
            _offset = _scroll.Offset;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var offset = _offset;
        void Apply(object? sender, EventArgs args)
        {
            if (_scroll.Extent.Height <= 0)
                return;
            _scroll.LayoutUpdated -= Apply;
            _scroll.Offset = offset;
        }

        _scroll.LayoutUpdated += Apply;
        Dispatcher.UIThread.Post(() => _scroll.Offset = offset, DispatcherPriority.Background);
    }

    void Rebuild(
        IReadOnlyList<ChapterLine> chapters,
        bool showPov,
        bool showLocation,
        bool showDate,
        bool showStatus)
    {
        _rows.Children.Clear();
        _slots.Clear();
        foreach (var chapter in chapters)
        {
            var title = new TextBlock
            {
                FontFamily = GraphicalProfile.BodyFont,
                TextWrapping = TextWrapping.Wrap,
            };
            GraphicalProfileBinding.Bind(title, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
            var meta = new TextBlock
            {
                FontSize = 11,
                Opacity = 0.62,
                FontFamily = GraphicalProfile.BodyFont,
                TextWrapping = TextWrapping.Wrap,
            };
            GraphicalProfileBinding.Bind(meta, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
            var stack = new StackPanel();
            stack.Children.Add(title);
            stack.Children.Add(meta);
            var row = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(6, 4),
                BorderBrush = GraphicalProfile.BorderBrush,
                Content = stack,
            };
            var slot = new Slot(row, title, meta);
            Paint(slot, chapter, showPov, showLocation, showDate, showStatus);
            var id = chapter.SourcePath ?? chapter.Id;
            row.Click += (_, _) => ChapterChosen?.Invoke(this, id);
            if (chapter is { CanInsert: true, SourcePath: { } path })
            {
                var before = new MenuItem { Header = "Add before" };
                var after = new MenuItem { Header = "Add after" };
                before.Click += (_, _) => InsertRequested?.Invoke(this, (path, true));
                after.Click += (_, _) => InsertRequested?.Invoke(this, (path, false));
                row.ContextMenu = new ContextMenu { Items = { before, after } };
            }
            _slots.Add(slot);
            _rows.Children.Add(row);
        }
    }

    static void Paint(Slot slot, ChapterLine chapter, bool showPov, bool showLocation, bool showDate, bool showStatus)
    {
        slot.Title.Text = chapter.Number.Length == 0 ? chapter.Title : $"{chapter.Number}  {chapter.Title}";
        var meta = Meta(chapter, showPov, showLocation, showDate, showStatus);
        slot.Meta.Text = meta;
        slot.Meta.IsVisible = meta.Length > 0;
        slot.Button.Background = chapter.Active ? GraphicalProfile.RaisedBrush : Brushes.Transparent;
        slot.Button.BorderThickness = new Thickness(chapter.Active ? 2 : 0, 0, 0, 0);
    }

    static string Meta(ChapterLine chapter, bool showPov, bool showLocation, bool showDate, bool showStatus)
    {
        var parts = new List<string>();
        if (showPov && !string.IsNullOrWhiteSpace(chapter.Pov))
            parts.Add(chapter.Pov.Trim());
        if (showLocation && !string.IsNullOrWhiteSpace(chapter.Location))
            parts.Add(chapter.Location.Trim());
        if (showDate && !string.IsNullOrWhiteSpace(chapter.Date))
            parts.Add(chapter.Date.Trim());
        if (showStatus && !string.IsNullOrWhiteSpace(chapter.Status))
            parts.Add(chapter.Status.Trim());
        return string.Join(" · ", parts);
    }

    sealed record Slot(Button Button, TextBlock Title, TextBlock Meta);
}
