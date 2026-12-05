namespace BooksWriterStudio.Shell;

internal sealed class PushScreen
{
    readonly WriterShell _shell;

    public PushScreen(WriterShell shell) => _shell = shell;

    public void Wire()
    {
        _shell.Surface.PushRequested += (_, _) => Open();
        _shell.Surface.PushCommitRequested += async (_, _) => await CommitAsync();
    }

    public async void Refresh()
    {
        var request = ++_shell.View.StatusRequest;
        var repo = _shell.Books.Location.RepoRoot;
        var book = _shell.Session.SelectedBook;
        var can = false;
        if (!_shell.Session.IsDirty && book is not null && !string.IsNullOrWhiteSpace(repo) && Directory.Exists(repo))
        {
            try { can = await _shell.Changes.IsPendingAsync(repo, book.DirectoryPath); }
            catch { /* No git status available. */ }
        }

        if (request != _shell.View.StatusRequest || _shell.View.CanPush == can)
            return;
        _shell.View.CanPush = can;
        if (_shell.View.Place == StudioPlace.Page && !_shell.View.PushOpen)
            _shell.Editor.UpdateStatus();
    }

    public void Open()
    {
        if (!_shell.View.CanPush || _shell.Session.IsDirty || _shell.Session.SelectedBook is null)
            return;
        _shell.View.PushMessage = SuggestedMessage();
        _shell.View.PushDone = false;
        _shell.View.PushOpen = true;
        _shell.View.CheckOpen = false;
        _shell.View.SendOpen = false;
        _shell.Work.Close();
        _shell.Surface.CommitBar.Show(_shell.WorkItems.Tracker);
        _shell.Pages.Show();
    }

    public string SuggestedMessage()
    {
        var book = _shell.Session.SelectedBook?.Title ?? "Book";
        var chapter = _shell.Session.SelectedChapter?.Title;
        return string.IsNullOrWhiteSpace(chapter) ? book : $"{book}: {chapter}";
    }

    public async Task CommitAsync()
    {
        var book = _shell.Session.SelectedBook;
        var repo = _shell.Books.Location.RepoRoot;
        var message = string.IsNullOrWhiteSpace(_shell.Surface.PushDraft) ? _shell.View.PushMessage : _shell.Surface.PushDraft.Trim();
        if (book is null || string.IsNullOrWhiteSpace(repo))
            return;
        if (string.IsNullOrWhiteSpace(message))
        {
            _shell.Feedback.FlashWarning("A commit message is required.");
            return;
        }

        if (_shell.Session.IsDirty)
        {
            _shell.Feedback.FlashWarning("Save the chapter before pushing.");
            return;
        }

        _shell.Feedback.SetBusy("Pushing…");
        try
        {
            var outcome = await _shell.WorkItems.PushAsync(
                book.Id,
                message,
                (linked, _) => _shell.Changes.PushAsync(repo, book.DirectoryPath, linked));
            _shell.Feedback.ClearBusy();
            if (!outcome.Result.Ok)
            {
                _shell.Feedback.FlashError(outcome.Result.Message);
                return;
            }

            _shell.View.PushMessage = outcome.Message;
            _shell.View.CanPush = false;
            _shell.View.PushDone = true;
            _shell.View.PushOpen = true;
            _shell.Pages.Show();
            if (outcome.CloseError is not null)
                _shell.Feedback.FlashWarning($"Pushed, but the work item stayed open. {outcome.CloseError}");
            else if (outcome.Closed)
                _shell.Feedback.Flash("Committed, pushed, and closed the work item.");
            else
                _shell.Feedback.Flash("Committed and pushed.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.ClearBusy();
            _shell.Feedback.FlashError(ex.Message);
        }
    }
}
