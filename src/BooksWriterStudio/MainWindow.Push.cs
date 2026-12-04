namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    bool _pushOpen;
    bool _pushDone;
    bool _canPush;
    string _pushMessage = "";
    int _statusRequest;

    void WirePush()
    {
        _surface.PushRequested += (_, _) => OpenPush();
        _surface.PushCommitRequested += async (_, _) => await CommitAndPushAsync();
    }

    async void RefreshPushAvailability()
    {
        var request = ++_statusRequest;
        var repo = _library.Location.RepoRoot;
        var book = _session.SelectedBook;
        var can = false;
        if (!_session.IsDirty && book is not null && !string.IsNullOrWhiteSpace(repo) && Directory.Exists(repo))
        {
            try { can = await _changes.IsPendingAsync(repo, book.DirectoryPath); }
            catch { /* No git status available. */ }
        }
        if (request != _statusRequest || _canPush == can)
            return;
        _canPush = can;
        if (_place == StudioPlace.Page && !_pushOpen)
            UpdateStatus();
    }

    void OpenPush()
    {
        if (!_canPush || _session.IsDirty || _session.SelectedBook is null)
            return;
        _pushMessage = SuggestedCommitMessage();
        _pushDone = false;
        _pushOpen = true;
        _checkOpen = false;
        _sendOpen = false;
        ShowPage();
    }

    string SuggestedCommitMessage()
    {
        var book = _session.SelectedBook?.Title ?? "Book";
        var chapter = _session.SelectedChapter?.Title;
        return string.IsNullOrWhiteSpace(chapter) ? book : $"{book}: {chapter}";
    }

    async Task CommitAndPushAsync()
    {
        var book = _session.SelectedBook;
        var repo = _library.Location.RepoRoot;
        var message = string.IsNullOrWhiteSpace(_surface.PushDraft) ? _pushMessage : _surface.PushDraft.Trim();
        if (book is null || string.IsNullOrWhiteSpace(repo))
            return;
        if (string.IsNullOrWhiteSpace(message))
        {
            _feedback.FlashWarning("A commit message is required.");
            return;
        }

        if (_session.IsDirty)
        {
            _feedback.FlashWarning("Save the chapter before pushing.");
            return;
        }

        _pushMessage = message;
        _feedback.SetBusy("Pushing…");
        try
        {
            var result = await _changes.PushAsync(repo, book.DirectoryPath, message);
            _feedback.ClearBusy();
            if (!result.Ok)
            {
                _feedback.FlashError(result.Message);
                return;
            }

            _canPush = false;
            _pushDone = true;
            _pushOpen = true;
            ShowPage();
            _feedback.Flash("Committed and pushed.");
        }
        catch (Exception ex)
        {
            _feedback.ClearBusy();
            _feedback.FlashError(ex.Message);
        }
    }
}
