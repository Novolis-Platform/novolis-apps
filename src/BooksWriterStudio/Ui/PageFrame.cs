using Avalonia.Controls;

namespace BooksWriterStudio.Ui;

/// <summary>The chapter rail stays mounted while chapter content, toolbar and overlays change.</summary>
internal sealed class PageFrame : Grid
{
    readonly ContentControl _menuHost = new();
    readonly Border _toolbar = new();
    readonly Grid _columns = new();
    readonly ChapterRail _rail;
    Control? _overlay;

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

    public void SetMenu(Control menu) => _menuHost.Content = menu;

    public Grid Begin(Control toolbar, bool chaptersOpen, bool references, bool splitPreview, bool workingSide = false)
    {
        _toolbar.Child = toolbar;
        while (_columns.Children.Count > 1)
            _columns.Children.RemoveAt(_columns.Children.Count - 1);
        // Working is a true editor side column (not a flyout). Prefer refs/preview when those are open.
        var tail = references ? ",320" : splitPreview ? ",*" : workingSide ? ",380" : "";
        if ((references || splitPreview) && workingSide)
            tail = references ? ",320" : ",*";
        else if (workingSide && !references && !splitPreview)
            tail = ",380";
        _columns.ColumnDefinitions = new ColumnDefinitions(
            (chaptersOpen ? "248,*" : "0,*") + tail);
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
