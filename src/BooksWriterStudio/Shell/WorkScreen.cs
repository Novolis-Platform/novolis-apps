using System.Diagnostics;
using BooksWriterStudio.Services;
using Novolis.Avalonia.Work;

namespace BooksWriterStudio.Shell;

internal sealed class WorkScreen
{
    readonly WriterShell _shell;
    CancellationTokenSource? _signIn;

    public WorkScreen(WriterShell shell) => _shell = shell;

    public void Wire()
    {
        _shell.Surface.WorkRequested += (_, _) => _ = OpenAsync();
        _shell.Surface.Board.SignInRequested += (_, _) => _ = SignInAsync();
        _shell.Surface.Board.StartRequested += (_, _) => _ = StartAsync();
        _shell.Surface.Board.CreateProjectRequested += (_, _) => _ = CreateProjectAsync();
        _shell.Surface.Board.ProjectRequested += (_, _) => _ = SelectProjectAsync();
        _shell.Surface.Board.CloseIssueRequested += (_, _) => _ = CloseAsync();
        _shell.Surface.Board.ReopenIssueRequested += (_, _) => _ = ReopenAsync();
        _shell.Surface.Board.AddNoteRequested += (_, _) => _ = AddNoteAsync();
    }

    public async Task OpenAsync()
    {
        var book = _shell.Session.SelectedBook;
        if (!_shell.View.CatalogOpen || book is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        var repo = _shell.Books.Location.RepoRoot;
        var remote = string.IsNullOrWhiteSpace(repo) ? null : await Task.Run(() => LibrarySelection.RemoteLabel(repo));
        _shell.WorkItems.LibraryRoot = repo;
        try
        {
            await _shell.WorkItems.BindBookAsync(remote, book.Id, book.Title);
            await _shell.WorkItems.RefreshAsync();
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
        Present();
    }

    public async Task SignInAsync()
    {
        var book = _shell.Session.SelectedBook;
        if (book is null)
            return;
        Cancel();
        _signIn = new CancellationTokenSource();
        var repo = _shell.Books.Location.RepoRoot;
        var remote = string.IsNullOrWhiteSpace(repo) ? null : await Task.Run(() => LibrarySelection.RemoteLabel(repo));
        _shell.WorkItems.LibraryRoot = repo;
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

    public async Task CreateProjectAsync()
    {
        var title = _shell.Surface.Board.DraftProjectTitle;
        if (string.IsNullOrWhiteSpace(title))
            return;
        try
        {
            var created = await _shell.WorkItems.CreateProjectAsync(title);
            _shell.Surface.Board.ClearProjectDraft();
            Present();
            _shell.Feedback.Flash($"Project {created.Title}.");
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

    public void Present()
    {
        var work = _shell.WorkItems;
        _shell.Surface.Board.Show(new WorkBoardState
        {
            Tracker = work.Tracker,
            Authenticated = work.IsReady,
            CanSignIn = work.CanSignIn,
            SigningIn = work.IsSigningIn,
            Status = work.Status,
            Notice = work.Notice,
            Projects = work.Projects,
            ProjectId = work.Tracker.ProjectId,
            Issues = work.OpenIssues,
            ClosedIssues = work.ClosedIssues,
            Notes = work.Notes,
            Templates = work.Templates,
        });
        _shell.Pages.Show();
    }

    public void Close()
    {
        _shell.View.WorkOpen = false;
        Cancel();
        _shell.WorkItems.CancelSignIn();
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
