using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

/// <summary>Chapter list and side-panel widths after a drag.</summary>
internal readonly record struct ColumnWidths(double Rail, double Tool);

/// <summary>The chapter rail stays mounted while chapter content, toolbar and overlays change.</summary>
internal sealed class PageFrame : Grid
{
    internal enum ToolWidth
    {
        None,
        Names,
        Half,
    }

    readonly ContentControl _menuHost = new();
    readonly Border _toolbar = new();
    readonly Grid _columns = new();
    readonly ChapterRail _rail;
    Control? _overlay;
    ColumnDefinition? _railColumn;
    ColumnDefinition? _toolColumn;

    public PageFrame(Control menu, ChapterRail rail)
    {
        _rail = rail;
        var shell = new DockPanel();
        _menuHost.Content = menu;
        DockPanel.SetDock(_menuHost, Dock.Top);
        DockPanel.SetDock(_toolbar, Dock.Top);
        shell.Children.Add(_menuHost);
        shell.Children.Add(_toolbar);
        shell.Children.Add(_columns);
        _columns.Children.Add(_rail);
        Children.Add(shell);
    }

    public event EventHandler<ColumnWidths>? ColumnsResized;

    public Grid Columns => _columns;

    public void SetMenu(Control menu) => _menuHost.Content = menu;

    public (int Draft, int Tool) Begin(
        Control toolbar,
        bool chaptersOpen,
        bool draftOpen,
        bool toolOpen,
        double railWidth,
        double toolWidth)
    {
        _toolbar.Child = toolbar;
        while (_columns.Children.Count > 1)
            _columns.Children.RemoveAt(1);

        var defs = new ColumnDefinitions();
        var column = 0;
        _railColumn = null;
        _toolColumn = null;
        if (chaptersOpen)
        {
            _railColumn = Pixel(railWidth, 160, 640);
            defs.Add(_railColumn);
            Grid.SetColumn(_rail, column);
            _rail.IsVisible = true;
            column++;
            defs.Add(new ColumnDefinition(6, GridUnitType.Pixel));
            AddSplitter(column);
            column++;
        }
        else
        {
            defs.Add(new ColumnDefinition(0, GridUnitType.Pixel));
            Grid.SetColumn(_rail, 0);
            _rail.IsVisible = false;
            column = 1;
        }

        var draftColumn = -1;
        if (draftOpen)
        {
            draftColumn = column;
            defs.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 240 });
            column++;
        }

        var toolColumn = -1;
        if (toolOpen)
        {
            if (draftOpen)
            {
                defs.Add(new ColumnDefinition(6, GridUnitType.Pixel));
                AddSplitter(column);
                column++;
                toolColumn = column;
                _toolColumn = Pixel(toolWidth, 220, 1100);
                defs.Add(_toolColumn);
            }
            else
            {
                toolColumn = column;
                defs.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 240 });
            }
        }

        _columns.ColumnDefinitions = defs;
        return (draftColumn, toolColumn);
    }

    public void ShowOverlay(Control? overlay)
    {
        if (_overlay is not null)
            Children.Remove(_overlay);
        _overlay = overlay;
        if (overlay is not null)
            Children.Add(overlay);
    }

    void AddSplitter(int column)
    {
        var split = new GridSplitter
        {
            Width = 6,
            ResizeDirection = GridResizeDirection.Columns,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = GraphicalProfile.BorderBrush,
        };
        split.PointerReleased += (_, _) => Report();
        Grid.SetColumn(split, column);
        _columns.Children.Add(split);
    }

    void Report()
    {
        var rail = _railColumn is { Width.IsAbsolute: true } ? _railColumn.Width.Value : 0;
        var tool = _toolColumn is { Width.IsAbsolute: true } ? _toolColumn.Width.Value : 0;
        if (rail <= 0 && tool <= 0)
            return;
        ColumnsResized?.Invoke(this, new ColumnWidths(rail, tool));
    }

    static ColumnDefinition Pixel(double width, double min, double max) =>
        new(Math.Clamp(width, min, max), GridUnitType.Pixel) { MinWidth = min, MaxWidth = max };
}
