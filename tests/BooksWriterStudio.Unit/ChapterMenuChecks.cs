using Avalonia.Controls;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Unit;

internal static class ChapterMenuChecks
{
    public static void Verify()
    {
        var surface = new StudioSurface();
        var window = new Window { Width = 1000, Height = 750, Content = surface };
        window.Show();
        try
        {
            var requests = new List<(string Path, bool Before)>();
            surface.InsertChapterRequested += (_, where) => requests.Add(where);
            surface.ShowPage(new PagePresentation
            {
                ChaptersOpen = true,
                Chapters = [
                    new("01", "First", "first", true, SourcePath: "first.md", CanInsert: true),
                    new("02", "Second", "second", false, SourcePath: "second.md", CanInsert: true),
                    new("A01", "Appendix", "appendix", false, SourcePath: "appendix.md"),
                ],
            }, new TextBox());
            window.UpdateLayout();
            var rows = surface.GetVisualDescendants().OfType<Button>().Where(b => b.ContextMenu is not null).ToArray();
            if (rows.Length != 2)
                throw new InvalidOperationException("Each numbered chapter should have its own context menu.");
            var items = rows[1].ContextMenu!.Items.OfType<MenuItem>().ToArray();
            if (!items.Select(item => item.Header as string).SequenceEqual(new[] { "Add before", "Add after" }))
                throw new InvalidOperationException("Both insert positions must be offered.");
            foreach (var item in items)
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (!requests.SequenceEqual(new[] { ("second.md", true), ("second.md", false) }))
                throw new InvalidOperationException("Insertion must target the clicked row, not the current selection.");

            var prompt = PromptDialog.AskAsync(window, "Add chapter", "Chapter name", confirm: "Add chapter");
            Dispatcher.UIThread.RunJobs();
            var modal = window.OwnedWindows.Single();
            var confirm = modal.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault);
            if (confirm.IsEnabled)
                throw new InvalidOperationException("Blank names must not confirm.");
            modal.GetVisualDescendants().OfType<TextBox>().Single().Text = "  Harbor  ";
            confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            if (!prompt.IsCompletedSuccessfully || prompt.Result != "Harbor")
                throw new InvalidOperationException("Confirm must return the entered chapter name.");
            var cancel = PromptDialog.AskAsync(window, "Add chapter", "Chapter name");
            Dispatcher.UIThread.RunJobs();
            window.OwnedWindows.Single().Close();
            Dispatcher.UIThread.RunJobs();
            if (!cancel.IsCompletedSuccessfully || cancel.Result is not null)
                throw new InvalidOperationException("Closing the modal must not request an insertion.");

            var editor = new TextBox();
            void Show(int active) => surface.ShowPage(new PagePresentation
            {
                ChaptersOpen = true,
                Chapters = Enumerable.Range(1, 120).Select(i =>
                    new ChapterLine($"{i}", $"Chapter {i}", $"ch{i}", i == active)).ToArray(),
            }, editor);
            Show(1);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var rail = surface.GetVisualDescendants().OfType<ChapterRail>().Single();
            var scroll = rail.GetVisualDescendants().OfType<ScrollViewer>().Single();
            scroll.Offset = new Vector(0, 420);
            window.UpdateLayout();
            var y = scroll.Offset.Y;
            var detached = false;
            rail.DetachedFromVisualTree += (_, _) => detached = true;
            var row = rail.GetVisualDescendants().OfType<Button>().ElementAt(20);
            surface.ChapterChosen += (_, _) => Show(21);
            row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            if (detached || y <= 0 || Math.Abs(scroll.Offset.Y - y) > 1
                || !ReferenceEquals(row, rail.GetVisualDescendants().OfType<Button>().ElementAt(20)))
                throw new InvalidOperationException("Selecting a chapter replaced or repositioned the navigator.");
        }
        finally
        {
            window.Close();
        }
    }
}
