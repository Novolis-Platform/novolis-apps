using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using BooksMobile.Services;
using BooksMobile.Ui;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Work;

namespace BooksMobile.Views;

/// <summary>
/// Work for the open book: the active issue, stage groups, notes, checks, and releases.
/// Commits from this book mention the active issue unless the writer turns linking off.
/// </summary>
public sealed class BooksWorkPane : Border
{
    readonly BooksWorkService _work;
    readonly string _bookId;
    readonly StackPanel _root = new() { Spacing = 10 };
    readonly StackPanel _body = new() { Spacing = 10 };
    readonly TextBlock _status = BooksTheme.Muted("Loading work…", 13);
    readonly ComboBox _templates = new()
    {
        PlaceholderText = "Template (optional)",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        MinHeight = 44,
    };
    readonly TextBox _title = new()
    {
        PlaceholderText = "New issue title",
        MinHeight = 44,
    };
    bool _busy;
    bool _syncing;
    bool _closedOpen;

    /// <summary>Creates the pane for a manuscript book id.</summary>
    public BooksWorkPane(BooksWorkService work, string bookId)
    {
        _work = work;
        _bookId = bookId;
        Background = GraphicalProfile.SurfaceBrush;
        BorderBrush = GraphicalProfile.BorderBrush;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(GraphicalProfileColors.CardRadius);
        Padding = new Thickness(GraphicalProfileColors.CardPadding);
        Margin = new Thickness(0, 12, 0, 0);

        var create = BooksTheme.Button("Create issue", BooksButtonKind.Secondary);
        create.MinHeight = 44;
        create.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = CreateAsync());

        _root.Children.Add(BooksTheme.Body("Work", 18));
        _root.Children.Add(_status);
        _root.Children.Add(new ScrollViewer
        {
            MaxHeight = 720,
            Content = _body,
        });
        _root.Children.Add(_templates);
        _root.Children.Add(_title);
        _root.Children.Add(create);
        Child = _root;
        Dispatcher.UIThread.Post(() => _ = RefreshAsync());
    }

    async Task RefreshAsync()
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            if (!_work.IsAvailable)
            {
                _status.Text = "Sign in with GitHub to see work issues.";
                _body.Children.Clear();
                return;
            }

            _status.Text = "Loading…";
            var open = await _work.ListOpenIssuesAsync(_bookId).ConfigureAwait(true);
            var closed = await _work.ListClosedIssuesAsync(_bookId).ConfigureAwait(true);
            var statuses = await _work.ListStatusesAsync().ConfigureAwait(true);
            var templates = await _work.ListTemplatesAsync().ConfigureAwait(true);
            var active = _work.ActiveFor(_bookId, open);
            var notes = active is null ? [] : await _work.ListNotesAsync(active.Id).ConfigureAwait(true);
            var activity = active is null ? WorkIssueActivity.None : await _work.ActivityAsync(active.Id).ConfigureAwait(true);

            _body.Children.Clear();
            if (active is not null)
                _body.Children.Add(ActiveCard(active, statuses, notes, activity));
            else
                _body.Children.Add(BooksTheme.Muted("No in-progress issue. Commits from this book are not linked.", 13));

            foreach (var group in Groups(open, statuses, active))
            {
                _body.Children.Add(BooksTheme.Body(group.Name, 14));
                foreach (var issue in group.Issues)
                    _body.Children.Add(IssueRow(issue));
            }

            var closedButton = BooksTheme.Button(_closedOpen ? "Hide closed" : $"Closed ({closed.Count})", BooksButtonKind.Quiet);
            closedButton.MinHeight = 44;
            closedButton.Click += (_, _) =>
            {
                _closedOpen = !_closedOpen;
                Dispatcher.UIThread.Post(() => _ = RefreshAsync());
            };
            _body.Children.Add(closedButton);
            if (_closedOpen)
            {
                if (closed.Count == 0)
                    _body.Children.Add(BooksTheme.Muted("No closed issues.", 13));
                foreach (var issue in closed.Take(20))
                    _body.Children.Add(IssueRow(issue, closed: true));
            }

            _syncing = true;
            _templates.Items.Clear();
            _templates.Items.Add(new TemplateChoice(null, "(no template)"));
            foreach (var template in templates)
                _templates.Items.Add(new TemplateChoice(template.Id, template.Name));
            _templates.SelectedIndex = 0;
            _syncing = false;

            var linked = active is null || !_work.CommitLinkEnabled(_bookId)
                ? "not linked"
                : $"commits link #{active.Id.Value}";
            _status.Text = $"{open.Count} open · {linked}";
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    Control ActiveCard(
        WorkIssue issue,
        IReadOnlyList<WorkIssueStatus> statuses,
        IReadOnlyList<WorkComment> notes,
        WorkIssueActivity activity)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(BooksTheme.Body($"#{issue.Id.Value}  {issue.Title}", 16));
        stack.Children.Add(BooksTheme.Muted(issue.Status?.Name ?? "Open", 12));
        if (statuses.Count > 0 && issue.State == WorkIssueState.Open)
            stack.Children.Add(StatusPicker(issue, statuses));
        stack.Children.Add(BooksTheme.Body(Excerpt(issue.Body), 14));
        stack.Children.Add(BooksTheme.Muted("CI", 12));
        if (activity.Checks.Count == 0)
            stack.Children.Add(BooksTheme.Muted("No associated runs.", 13));
        foreach (var check in activity.Checks)
            stack.Children.Add(LinkRow($"{check.Name} — {check.Conclusion}", check.Url));
        stack.Children.Add(BooksTheme.Muted("Releases", 12));
        if (activity.Releases.Count == 0)
            stack.Children.Add(BooksTheme.Muted("No associated releases.", 13));
        foreach (var release in activity.Releases)
            stack.Children.Add(LinkRow(release.Title, release.Url));

        var link = new CheckBox
        {
            Content = "Link this issue on commits from this book",
            IsChecked = _work.CommitLinkEnabled(_bookId),
            MinHeight = 44,
            Foreground = GraphicalProfile.TextBrush,
        };
        link.IsCheckedChanged += (_, _) =>
        {
            if (_syncing)
                return;
            _work.SetCommitLink(_bookId, link.IsChecked == true);
            if (link.IsChecked == true)
                _work.ChooseForCommits(_bookId, issue.Id.Value);
        };
        var close = new CheckBox
        {
            Content = "Close it after a successful push",
            IsChecked = _work.CloseAfterPush(_bookId),
            MinHeight = 44,
            Foreground = GraphicalProfile.TextBrush,
        };
        close.IsCheckedChanged += (_, _) =>
        {
            if (_syncing)
                return;
            _work.SetCloseAfterPush(_bookId, close.IsChecked == true);
        };
        stack.Children.Add(link);
        stack.Children.Add(close);

        foreach (var note in notes.TakeLast(4))
            stack.Children.Add(BooksTheme.Muted(note.Body, 13));
        var noteBox = new TextBox { PlaceholderText = "Note", MinHeight = 44 };
        var add = BooksTheme.Button("Add note", BooksButtonKind.Quiet);
        add.MinHeight = 44;
        add.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = NoteAsync(issue.Id, noteBox));
        stack.Children.Add(noteBox);
        stack.Children.Add(add);
        if (issue.State == WorkIssueState.Open)
        {
            var closeIssue = BooksTheme.Button("Close issue", BooksButtonKind.Quiet);
            closeIssue.MinHeight = 44;
            closeIssue.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = CloseAsync(issue.Id));
            stack.Children.Add(closeIssue);
        }

        return new Border
        {
            Background = GraphicalProfile.RaisedBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = stack,
        };
    }

    Control StatusPicker(WorkIssue issue, IReadOnlyList<WorkIssueStatus> statuses)
    {
        var choices = statuses.Select(status => new StatusChoice(status)).ToArray();
        var combo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 44,
            ItemsSource = choices,
        };
        combo.SelectedItem = choices.FirstOrDefault(choice =>
            issue.Status is not null && choice.Status.Id.Equals(issue.Status.Id, StringComparison.Ordinal));
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing || combo.SelectedItem is not StatusChoice choice)
                return;
            if (issue.Status is not null && choice.Status.Id.Equals(issue.Status.Id, StringComparison.Ordinal))
                return;
            Dispatcher.UIThread.Post(() => _ = SetStatusAsync(issue.Id, choice.Status.Id));
        };
        return combo;
    }

    Control IssueRow(WorkIssue issue, bool closed = false)
    {
        var use = BooksTheme.Button(closed ? "Reopen" : "Use", BooksButtonKind.Quiet);
        use.MinWidth = 88;
        use.MinHeight = 44;
        use.HorizontalAlignment = HorizontalAlignment.Right;
        use.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = closed
            ? ReopenAsync(issue.Id)
            : UseAsync(issue.Id));
        DockPanel.SetDock(use, Dock.Right);
        var text = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                BooksTheme.Body($"#{issue.Id.Value}  {issue.Title}", 14),
                BooksTheme.Muted(issue.Status?.Name ?? (closed ? "Closed" : "Open"), 12),
            },
        };
        return new DockPanel
        {
            LastChildFill = true,
            MinHeight = 44,
            Children = { use, text },
        };
    }

    Control LinkRow(string label, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return BooksTheme.Muted(label, 13);
        var button = BooksTheme.Button(label, BooksButtonKind.Quiet);
        button.MinHeight = 44;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.Click += async (_, _) =>
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return;
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null)
                await launcher.LaunchUriAsync(uri);
        };
        return button;
    }

    static IEnumerable<(string Name, IReadOnlyList<WorkIssue> Issues)> Groups(
        IReadOnlyList<WorkIssue> open,
        IReadOnlyList<WorkIssueStatus> statuses,
        WorkIssue? active)
    {
        var rest = open.Where(issue => active is null || issue.Id != active.Id).ToArray();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var status in statuses)
        {
            var rows = rest.Where(issue => issue.Status is not null && issue.Status.Id.Equals(status.Id, StringComparison.Ordinal)).ToArray();
            if (rows.Length == 0)
                continue;
            foreach (var row in rows)
                used.Add(row.Id.Value);
            yield return (status.Name, rows);
        }

        var plain = rest.Where(issue => !used.Contains(issue.Id.Value)).ToArray();
        if (plain.Length > 0)
            yield return ("Open", plain);
    }

    static string Excerpt(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "(No description)";
        var text = body.Trim().Replace("\r\n", "\n", StringComparison.Ordinal);
        return text.Length <= 500 ? text : text[..500] + "…";
    }

    async Task UseAsync(WorkIssueId id)
    {
        _work.ChooseForCommits(_bookId, id.Value);
        _work.SetCommitLink(_bookId, true);
        await RefreshAsync().ConfigureAwait(true);
    }

    async Task SetStatusAsync(WorkIssueId id, string statusId)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await _work.SetStatusAsync(id, statusId).ConfigureAwait(true);
            _busy = false;
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            _busy = false;
        }
    }

    async Task NoteAsync(WorkIssueId id, TextBox box)
    {
        var text = box.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            _status.Text = "Enter a note.";
            return;
        }

        if (_busy)
            return;
        _busy = true;
        try
        {
            await _work.AddNoteAsync(id, text).ConfigureAwait(true);
            box.Text = string.Empty;
            _busy = false;
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            _busy = false;
        }
    }

    async Task CreateAsync()
    {
        if (_busy)
            return;
        var title = _title.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            _status.Text = "Enter a title.";
            return;
        }

        _busy = true;
        try
        {
            var templateId = (_templates.SelectedItem as TemplateChoice)?.Id;
            var created = await _work.CreateIssueAsync(_bookId, title, templateId).ConfigureAwait(true);
            _work.ChooseForCommits(_bookId, created.Id.Value);
            _title.Text = string.Empty;
            _busy = false;
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            _busy = false;
        }
    }

    async Task CloseAsync(WorkIssueId id)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await _work.CloseIssueAsync(id).ConfigureAwait(true);
            _busy = false;
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            _busy = false;
        }
    }

    async Task ReopenAsync(WorkIssueId id)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await _work.ReopenIssueAsync(id).ConfigureAwait(true);
            _busy = false;
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            _busy = false;
        }
    }

    sealed record TemplateChoice(string? Id, string Name)
    {
        public override string ToString() => Name;
    }

    sealed record StatusChoice(WorkIssueStatus Status)
    {
        public override string ToString() => Status.Name;
    }
}
