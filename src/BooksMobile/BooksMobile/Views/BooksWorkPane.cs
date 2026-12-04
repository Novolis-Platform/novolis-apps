using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using BooksMobile.Services;
using BooksMobile.Ui;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Work;

namespace BooksMobile.Views;

/// <summary>Compact work-issue list for the open novel (GitHub label membership).</summary>
public sealed class BooksWorkPane : Border
{
    readonly BooksWorkService _work;
    readonly string _bookId;
    readonly StackPanel _root = new() { Spacing = 8 };
    readonly StackPanel _issueList = new() { Spacing = 6 };
    readonly TextBlock _status = BooksTheme.Muted("Loading work…", 12);
    readonly ComboBox _templates = new()
    {
        PlaceholderText = "Template (optional)",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        MinHeight = 36,
    };
    readonly TextBox _title = new()
    {
        PlaceholderText = "New issue title",
        MinHeight = 36,
    };
    bool _busy;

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
        create.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = CreateAsync());

        _root.Children.Add(BooksTheme.Body("Work", 16));
        _root.Children.Add(BooksTheme.Muted(
            $"Open GitHub issues labeled {BooksWorkService.NovelLabel(bookId)}.",
            12));
        _root.Children.Add(_status);
        _root.Children.Add(_issueList);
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
                _issueList.Children.Clear();
                return;
            }

            _status.Text = "Loading…";
            var issues = await _work.ListOpenIssuesAsync(_bookId).ConfigureAwait(true);
            var templates = await _work.ListTemplatesAsync().ConfigureAwait(true);

            _issueList.Children.Clear();
            if (issues.Count == 0)
                _issueList.Children.Add(BooksTheme.Muted("No open issues.", 12));
            else
            {
                foreach (var issue in issues)
                    _issueList.Children.Add(BuildIssueRow(issue));
            }

            _templates.Items.Clear();
            _templates.Items.Add(new TemplateChoice(null, "(no template)"));
            foreach (var template in templates)
                _templates.Items.Add(new TemplateChoice(template.Id, template.Name));
            _templates.SelectedIndex = 0;

            _status.Text = $"{issues.Count} open · {templates.Count} templates";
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

    Control BuildIssueRow(WorkIssue issue)
    {
        var close = BooksTheme.Button("Close", BooksButtonKind.Quiet);
        close.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = CloseAsync(issue.Id));
        DockPanel.SetDock(close, Dock.Right);
        return new DockPanel
        {
            LastChildFill = true,
            Children =
            {
                close,
                BooksTheme.Body($"#{issue.Id} {issue.Title}", 14),
            },
        };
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
            await _work.CreateIssueAsync(_bookId, title, templateId).ConfigureAwait(true);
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

    sealed record TemplateChoice(string? Id, string Name)
    {
        public override string ToString() => Name;
    }
}
