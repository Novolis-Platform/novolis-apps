using Avalonia.Controls;

namespace BooksWriterStudio.Ui;

/// <summary>The chapter rail stays mounted while chapter content, toolbar and overlays change.</summary>
internal sealed class PageFrame : Grid
{
    readonly Border _toolbar = new();
    readonly Grid _columns = new();
    readonly ChapterRail _rail;
    Control? _overlay;

    public PageFrame(Control menu, ChapterRail rail)
    {
        _rail = rail;
        var shell = new DockPanel();
        DockPanel.SetDock(menu, Dock.Top);
        DockPanel.SetDock(_toolbar, Dock.Top);
        shell.Children.Add(menu);
        shell.Children.Add(_toolbar);
        shell.Children.Add(_columns);
        _columns.Children.Add(_rail);
        Children.Add(shell);
    }

    public Grid Begin(Control toolbar, bool chaptersOpen, bool references, bool splitPreview)
    {
        _toolbar.Child = toolbar;
        while (_columns.Children.Count > 1)
            _columns.Children.RemoveAt(_columns.Children.Count - 1);
        _columns.ColumnDefinitions = new ColumnDefinitions(
            (chaptersOpen ? "248,*" : "0,*") + (references ? ",320" : splitPreview ? ",*" : ""));
        _rail.IsVisible = chaptersOpen;
        return _columns;
    }

    public void ShowOverlay(Control? overlay)
    {
        if (_overlay is not null)
            Children.Remove(_overlay);
        _overlay = overlay;
        if (overlay is not null)
            Children.Add(overlay);
    }
}
