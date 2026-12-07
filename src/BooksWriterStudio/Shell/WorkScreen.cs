using System.Diagnostics;
using BooksWriterStudio.Services;
using Novolis.Avalonia.Work;
using Novolis.Work;

namespace BooksWriterStudio.Shell;

internal sealed class WorkScreen
{
    readonly WriterShell _shell;
    CancellationTokenSource? _signIn;
    bool _labelManageOpen;
    string? _labelSyncNotice;

    public WorkScreen(WriterShell shell) => _shell = shell;

    public void Wire()
    {
        _shell.Surface.WorkRequested += (_, _) => _ = ToggleAsync();
        _shell.Surface.WorkBackRequested += (_, _) => LeaveWorkPage();
        _shell.Surface.Board.SignInRequested += (_, _) => _ = SignInAsync();
        _shell.Surface.Board.StartRequested += (_, _) => _ = StartAsync();
        _shell.Surface.Board.ProjectRequested += (_, _) => _ = SelectProjectAsync();
        _shell.Surface.Board.CloseIssueRequested += (_, _) => _ = CloseAsync();
        _shell.Surface.Board.ReopenIssueRequested += (_, _) => _ = ReopenAsync();
        _shell.Surface.Board.AddNoteRequested += (_, _) => _ = AddNoteAsync();
        _shell.Surface.Board.ManageLabelsRequested += (_, _) =>
        {
            _labelManageOpen = true;
            Present();
        };
        _shell.Surface.Board.CancelLabelManageRequested += (_, _) =>
        {
            _labelManageOpen = false;
            Present();
        };
        _shell.Surface.Board.ConfirmLabelSyncRequested += (_, _) => _ = ConfirmLabelsAsync();
        _shell.Surface.Board.PinWorkingRequested += (_, _) => PinWorking();
        _shell.Surface.Board.UnpinWorkingRequested += (_, _) => UnpinWorking();
        _shell.Surface.Board.HierarchyChanged += (_, _) => _ = ApplyHierarchyAsync();
        _shell.Surface.Board.StatusChangeRequested += (_, statusId) => _ = SetStatusAsync(statusId);
        _shell.Surface.WorkLinkRequested += (_, href) => OpenWorkLink(href);
    }

    public async Task ToggleAsync()
    {
        if (_shell.View.Place == StudioPlace.Work)
        {
            LeaveWorkPage();
            return;
        }

        await OpenAsync();
    }

    public async Task OpenAsync()
    {
        var book = _shell.Session.SelectedBook;
        if (!_shell.View.CatalogOpen || book is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        _shell.WorkItems.LibraryRoot = _shell.Books.Location.RepoRoot;
        var repo = _shell.Books.Location.RepoRoot;
        var remote = string.IsNullOrWhiteSpace(repo) ? null : await Task.Run(() => LibrarySelection.RemoteLabel(repo));
        try
        {
            await _shell.WorkItems.SyncForOpenBookAsync(remote, book.Id, book.Title);
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
            return;
        }

        _shell.View.CheckOpen = false;
        _shell.View.SendOpen = false;
        _shell.View.PushOpen = false;
        _shell.View.WorkOpen = true;
        _shell.View.Place = StudioPlace.Work;
        Present();
    }

    public async Task SignInAsync()
    {
        var book = _shell.Session.SelectedBook;
        if (book is null)
            return;
        Cancel();
        _signIn = new CancellationTokenSource();
        _shell.WorkItems.LibraryRoot = _shell.Books.Location.RepoRoot;
        var repo = _shell.Books.Location.RepoRoot;
        var remote = string.IsNullOrWhiteSpace(repo) ? null : await Task.Run(() => LibrarySelection.RemoteLabel(repo));
        try
        {
            var signIn = await _shell.WorkItems.BeginSignInAsync(_signIn.Token);
            Present();
            OpenVerification(signIn.VerificationUrl);
            await _shell.WorkItems.CompleteSignInAsync(signIn, remote, book.Id, book.Title, _signIn.Token);
            await _shell.WorkItems.RefreshAsync(_signIn.Token);
            Present();
            _shell.Feedback.Flash("Signed in to GitHub.");
        }
        catch (OperationCanceledException)
        {
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
            Present();
        }
    }

    public async Task StartAsync()
    {
        var title = _shell.Surface.Board.DraftTitle;
        if (string.IsNullOrWhiteSpace(title))
            return;
        try
        {
            var created = await _shell.WorkItems.StartAsync(title, _shell.Surface.Board.DraftTemplateId);
            _shell.Surface.Board.ClearDraft();
            Present();
            _shell.Feedback.Flash($"Started #{created.Id.Value} {created.Title}.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public async Task SelectProjectAsync()
    {
        var id = _shell.Surface.Board.ChosenProjectId;
        if (string.IsNullOrWhiteSpace(id))
            return;
        try
        {
            await _shell.WorkItems.SelectProjectAsync(id);
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public async Task CloseAsync()
    {
        try
        {
            _shell.WorkItems.SelectPreview(_shell.Surface.Board.PreviewIssueId);
            await _shell.WorkItems.CloseActiveAsync();
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public async Task ReopenAsync()
    {
        try
        {
            _shell.WorkItems.SelectPreview(_shell.Surface.Board.PreviewIssueId);
            await _shell.WorkItems.ReopenActiveAsync();
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public async Task AddNoteAsync()
    {
        var note = _shell.Surface.Board.DraftNote;
        if (string.IsNullOrWhiteSpace(note))
            return;
        try
        {
            await _shell.WorkItems.AddNoteAsync(note);
            _shell.Surface.Board.ClearNote();
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    async Task ConfirmLabelsAsync()
    {
        try
        {
            await _shell.WorkItems.UpsertHierarchyLabelsAsync();
            _labelSyncNotice = "Hierarchy labels upserted on GitHub.";
            _labelManageOpen = false;
            _shell.Feedback.Flash("Hierarchy labels upserted.");
            Present();
        }
        catch (Exception ex)
        {
            _labelSyncNotice = ex.Message;
            Present();
        }
    }

    void PinWorking()
    {
        var previewId = _shell.Surface.Board.PreviewIssueId;
        if (previewId is null)
            return;
        try
        {
            _shell.WorkItems.PinWorking(previewId.Value);
            _shell.Feedback.Flash($"Pinned #{previewId.Value.Value} beside the editor.");
            LeaveWorkPage();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    void UnpinWorking()
    {
        var previewId = _shell.Surface.Board.PreviewIssueId;
        if (previewId is null)
            return;
        _shell.WorkItems.UnpinWorking(previewId.Value);
        Present();
    }

    void OpenWorkLink(string href)
    {
        var book = _shell.Session.SelectedBook;
        if (book is null)
            return;
        if (!WorkIssueLinks.TryResolveTarget(book, href, out var kind, out var path))
        {
            _shell.Feedback.FlashWarning("No chapter or reference matches that link in this book.");
            return;
        }

        if (kind == "chapter")
        {
            var chapter = book.Chapters.FirstOrDefault(c =>
                string.Equals(c.FilePath, path, StringComparison.OrdinalIgnoreCase));
            if (chapter is not null)
                _ = _shell.Editor.LoadAsync(chapter, skipSavePrompt: false);
            return;
        }

        if (kind == "reference")
            _shell.Reading.ShowLookup(Path.GetFileNameWithoutExtension(path), ReferenceLookup.Read(path));
    }

    async Task ApplyHierarchyAsync()
    {
        var previewId = _shell.Surface.Board.PreviewIssueId;
        if (previewId is null)
            return;
        try
        {
            await _shell.WorkItems.SetHierarchyAsync(
                previewId.Value,
                _shell.Surface.Board.PickedUniverse,
                _shell.Surface.Board.PickedSeries,
                _shell.Surface.Board.PickedBook);
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    async Task SetStatusAsync(string statusId)
    {
        var previewId = _shell.Surface.Board.PreviewIssueId;
        if (previewId is null || string.IsNullOrWhiteSpace(statusId))
            return;
        try
        {
            await _shell.WorkItems.SetStatusAsync(previewId.Value, statusId);
            Present();
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public void Present()
    {
        var work = _shell.WorkItems;
        var book = _shell.Session.SelectedBook;
        var open = work.OpenIssues;
        var pinned = work.WorkingChromeIssues;
        var stages = WorkStageGroups.From(open, work.StatusOptions, pinned);
        var unstaged = WorkStageGroups.Unstaged(open, stages, pinned);
        var candidates = work.HierarchyCandidates;
        var (universe, series, bookLabel) = work.OpenBookHierarchy;
        _shell.Surface.ActiveMenu = "Work";
        _shell.Surface.Board.Show(new WorkBoardState
        {
            Tracker = work.Tracker,
            Authenticated = work.IsReady,
            CanSignIn = work.CanSignIn,
            SigningIn = work.IsSigningIn,
            UserCode = work.UserCode,
            Status = work.Status,
            Notice = work.Notice,
            PageLayout = true,
            ScopeLine = work.Status,
            BookTitle = book?.Title,
            Projects = work.Projects,
            ProjectId = work.Tracker.ProjectId,
            ShowProjectPicker = work.UsesLocalProjectPicker,
            Issues = unstaged,
            InboxIssues = [],
            WorkingIssues = pinned,
            TodoIssues = [],
            BacklogIssues = [],
            ClosedIssues = work.ClosedIssues,
            Stages = stages,
            StatusOptions = work.StatusOptions,
            Notes = work.Notes,
            Templates = work.Templates,
            UniverseOptions = candidates.Universes,
            SeriesOptions = candidates.Series,
            BookOptions = candidates.Books,
            DefaultUniverse = universe,
            DefaultSeries = series,
            DefaultBook = bookLabel,
            LabelManageOpen = _labelManageOpen,
            LabelPlan = work.BuildHierarchyUpsertPlan()
                .Select(row => new WorkLabelPlanRow(row.Label, row.Action))
                .ToArray(),
            LabelSyncNotice = _labelSyncNotice,
        });
        _shell.Surface.ShowWork(work.WorkingChromeIssues);
    }

    public void LeaveWorkPage()
    {
        _shell.View.WorkOpen = false;
        _shell.View.Place = StudioPlace.Page;
        _labelManageOpen = false;
        Cancel();
        _shell.WorkItems.CancelSignIn();
        _shell.Pages.Show();
    }

    public void Close()
    {
        _labelManageOpen = false;
        if (_shell.View.Place == StudioPlace.Work)
            LeaveWorkPage();
        else
        {
            _shell.View.WorkOpen = false;
            Cancel();
            _shell.WorkItems.CancelSignIn();
        }
    }

    public void Cancel()
    {
        if (_signIn is null)
            return;
        _signIn.Cancel();
        _signIn.Dispose();
        _signIn = null;
    }

    static void OpenVerification(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url)
            {
                UseShellExecute = true,
                CreateNoWindow = true,
            });
        }
        catch
        {
            // The user code stays on the work panel.
        }
    }
}
