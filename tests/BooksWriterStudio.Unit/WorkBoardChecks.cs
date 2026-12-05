using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BooksWriterStudio.Ui;
using Novolis.Avalonia.Work;
using Novolis.Work;

namespace BooksWriterStudio.Unit;

internal static class WorkBoardChecks
{
    public static void Verify()
    {
        var tracker = new WorkTracker(new IdleIssues());
        var project = new WorkProjectId("harbor");
        var quay = new WorkIssue(new WorkIssueId("3"), project, "Quay");
        var light = new WorkIssue(new WorkIssueId("4"), project, "Light");
        var template = new IssueTemplate("scene", "Scene");
        var surface = new StudioSurface();
        var window = new Window { Width = 900, Height = 700, Content = surface };
        window.Show();
        try
        {
            var signIns = 0;
            var starts = 0;
            surface.Board.SignInRequested += (_, _) => signIns++;
            surface.Board.StartRequested += (_, _) => starts++;
            surface.Board.Show(new WorkBoardState
            {
                CanSignIn = true,
                Status = "Sign in to track work on GitHub.",
            });
            surface.ShowPage(new PagePresentation { WorkOpen = true }, new TextBox());
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            if (Count(surface, "WorkStart") != 0)
                throw new InvalidOperationException("Sign-in must come before the start form.");
            Find<Button>(surface, "WorkSignIn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (signIns != 1)
                throw new InvalidOperationException("Sign in was not requested.");

            surface.Board.Show(new WorkBoardState
            {
                CanSignIn = true,
                SigningIn = true,
                Status = "Enter ABCD-EFGH on GitHub and approve access.",
                UserCode = "ABCD-EFGH",
            });
            surface.ShowPage(new PagePresentation { WorkOpen = true }, new TextBox());
            window.UpdateLayout();
            var deviceCode = Find<TextBox>(surface, "WorkDeviceCode");
            if (deviceCode.Text != "ABCD-EFGH" || !deviceCode.IsReadOnly)
                throw new InvalidOperationException("The device code must be shown and selectable.");
            if (Count(surface, "WorkCopyCode") != 1)
                throw new InvalidOperationException("The device code needs a copy button.");

            surface.Board.Show(new WorkBoardState
            {
                Tracker = tracker,
                Authenticated = true,
                Status = "Ada",
                Issues = [quay, light],
                Templates = [template],
            });
            surface.ShowPage(new PagePresentation { WorkOpen = true }, new TextBox());
            window.UpdateLayout();
            var start = Find<Button>(surface, "WorkStart");
            if (start.IsEnabled)
                throw new InvalidOperationException("A blank title must not start a work item.");
            var title = Find<TextBox>(surface, "WorkTitle");
            title.Text = "  Harbor light  ";
            Dispatcher.UIThread.RunJobs();
            if (!start.IsEnabled || surface.Board.DraftTitle != "Harbor light")
                throw new InvalidOperationException("The start field must use the trimmed title.");
            Find<ComboBox>(surface, "WorkTemplate").SelectedItem = template;
            Dispatcher.UIThread.RunJobs();
            if (surface.Board.DraftTemplateId != "scene")
                throw new InvalidOperationException("The selected template was not kept.");
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (starts != 1)
                throw new InvalidOperationException("Start was not requested.");
            if (Count(surface, "WorkCreateProject") != 0 || Count(surface, "WorkProject") != 0)
                throw new InvalidOperationException("An empty GitHub project list must not invent projects.");

            Find<Button>(surface, "WorkIssue-4").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            if (tracker.Active?.Id.Value != "4")
                throw new InvalidOperationException("Choosing a row must select that work item.");
            Find<Button>(surface, "WorkStopLinking").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (tracker.Active is not null || tracker.CloseAfterPush)
                throw new InvalidOperationException("Stop linking must clear the active item.");
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Find<Button>(surface, "WorkIssue-3").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            surface.CommitBar.Show(tracker);
            surface.ShowPage(new PagePresentation { PushOpen = true, PushMessage = "Draft" }, new TextBox());
            window.UpdateLayout();
            var close = Find<CheckBox>(surface, "WorkCloseAfterPush");
            var hint = Find<TextBlock>(surface, "WorkCommitHint");
            if (!close.IsEnabled || close.IsChecked == true || !hint.Text!.Contains("leaves it open", StringComparison.Ordinal))
                throw new InvalidOperationException("A linked commit must leave the item open until the writer checks the box.");
            close.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            if (!tracker.CloseAfterPush || !hint.Text!.Contains("closes", StringComparison.Ordinal))
                throw new InvalidOperationException("Checking the box must opt in to closing after the push.");
            close.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            if (tracker.CloseAfterPush || !hint.Text!.Contains("leaves it open", StringComparison.Ordinal))
                throw new InvalidOperationException("Clearing the box must keep the item open.");

            tracker.Clear();
            surface.CommitBar.Show(tracker);
            surface.ShowPage(new PagePresentation { PushOpen = true, PushMessage = "Draft" }, new TextBox());
            window.UpdateLayout();
            var unlinked = Find<CheckBox>(surface, "WorkCloseAfterPush");
            if (unlinked.IsEnabled || !Find<TextBlock>(surface, "WorkCommitHint").Text!.Contains("not linked", StringComparison.Ordinal))
                throw new InvalidOperationException("A commit with no work item must say it is not linked.");
        }
        finally
        {
            window.Close();
        }
    }

    static T Find<T>(Control root, string name) where T : Control
    {
        var matches = root.GetVisualDescendants().OfType<T>()
            .Where(control => AutomationProperties.GetName(control) == name)
            .ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException($"Expected one {typeof(T).Name} named {name}, found {matches.Length}.");
        return matches[0];
    }

    static int Count(Control root, string name) =>
        root.GetVisualDescendants().Count(control => AutomationProperties.GetName(control) == name);

    sealed class IdleIssues : IWorkIssueStore
    {
        public Task<IReadOnlyList<WorkIssue>> ListByProjectAsync(WorkProjectId projectId, WorkIssueState? state = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not load issues.");

        public Task<WorkIssue?> GetAsync(WorkIssueId id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not load issues.");

        public Task<WorkIssue> CreateAsync(CreateWorkIssueRequest request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not create issues.");

        public Task<WorkIssue> SetStateAsync(WorkIssueId id, WorkIssueState state, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not close issues.");

        public Task<WorkIssue> SetLabelsAsync(WorkIssueId id, IReadOnlyList<string> labels, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not label issues.");

        public Task<WorkComment> AddCommentAsync(WorkIssueId id, string body, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not comment.");

        public Task<IReadOnlyList<WorkComment>> ListCommentsAsync(WorkIssueId id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The board test does not comment.");
    }
}
