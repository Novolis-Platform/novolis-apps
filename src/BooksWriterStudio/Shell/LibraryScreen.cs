using Avalonia.Platform.Storage;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio.Shell;

internal sealed class LibraryScreen
{
    readonly WriterShell _shell;

    public LibraryScreen(WriterShell shell) => _shell = shell;

    public void Wire()
    {
        _shell.Surface.LibraryRequested += (_, _) => Show();
        _shell.Surface.EnterBookRequested += async (_, pick) => await EnterAsync(pick);
        _shell.Surface.NewBookRequested += async (_, _) => await CreateAsync();
        _shell.Surface.ChooseRepoRequested += async (_, _) => await ChooseRepositoryAsync();
        _shell.Surface.ChooseFolderRequested += async (_, _) => await ChooseFolderAsync();
    }

    public async Task OpenRootAsync(string path, bool enterLastBook)
    {
        if (!await _shell.Editor.SaveIfNeededAsync())
            return;
        _shell.View.CatalogOpen = _shell.Books.Open(path, enterLastBook);
        if (_shell.View.CatalogOpen)
        {
            _shell.View.PrintSettings = ManuscriptPrintSettings.Load(_shell.Session.PrintSettingsPath);
            _shell.Speech.LoadWorkspaceVoice();
            if (enterLastBook && _shell.Books.PreferredChapter is { } chapter)
            {
                _shell.WorkItems.LibraryRoot = _shell.Books.Location.RepoRoot;
                await SyncWorkAsync();
                await _shell.Editor.LoadAsync(chapter, skipSavePrompt: true);
                return;
            }
        }

        Show();
    }

    public async Task EnterAsync(BookPick pick)
    {
        if (!await _shell.Editor.SaveIfNeededAsync() || _shell.Books.SelectBook(pick.SeriesId, pick.BookId) is null)
            return;
        _shell.Settings.Save();
        _shell.WorkItems.LibraryRoot = _shell.Books.Location.RepoRoot;
        await SyncWorkAsync();
        if (_shell.Books.PreferredChapter is { } chapter)
        {
            await _shell.Editor.LoadAsync(chapter, skipSavePrompt: true);
            return;
        }

        _shell.Session.FileWatcher.Stop();
        _shell.Editor.LoadSource("", "");
        _shell.Pages.Show();
    }

    public void Show()
    {
        _shell.View.Place = StudioPlace.Library;
        _shell.Surface.ActiveMenu = "Library";
        _shell.Feedback.SetStatus(string.Empty);
        var books = new List<LibraryBookRow>();
        foreach (var series in _shell.Session.Series)
        {
            foreach (var book in series.Books)
                books.Add(new LibraryBookRow(series.Id, book.Id, book.Title, $"{series.Title} · {book.Chapters.Count} chapters"));
        }

        foreach (var book in _shell.Session.StandaloneBooks)
            books.Add(new LibraryBookRow(null, book.Id, book.Title, $"{book.Chapters.Count} chapters"));

        var location = _shell.Books.Location;
        _shell.Surface.ShowLibrary(new LibraryPresentation
        {
            HasRepo = !string.IsNullOrWhiteSpace(location.RepoRoot),
            RepoName = string.IsNullOrWhiteSpace(location.RepoName) ? "Repo" : location.RepoName,
            LocalPath = location.RepoRoot,
            Remote = string.IsNullOrWhiteSpace(location.Remote) ? "No remote" : location.Remote,
            ManuscriptFolder = location.ManuscriptFolder,
            AutomaticSrc = location.AutomaticSrc,
            AskForFolder = location.AskedBecauseSrcMissing && location.ManuscriptFolder is null,
            Books = _shell.View.CatalogOpen ? books : [],
        });
    }

    async Task ChooseRepositoryAsync()
    {
        var folders = await _shell.Window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open books workspace",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
            return;
        await OpenRootAsync(folders[0].Path.LocalPath, enterLastBook: false);
    }

    async Task ChooseFolderAsync()
    {
        var folders = await _shell.Window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Manuscript folder",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
            return;

        _shell.Settings.Settings.ManuscriptFolder = folders[0].Path.LocalPath;
        _shell.Settings.Settings.ManuscriptFolderIsAutomatic = false;
        _shell.Settings.Save();
        await OpenRootAsync(_shell.Settings.Settings.RepoRoot ?? folders[0].Path.LocalPath, enterLastBook: false);
    }

    async Task CreateAsync()
    {
        if (_shell.Books.Location.ManuscriptFolder is null)
        {
            _shell.Feedback.FlashWarning("Choose the manuscript folder first.");
            return;
        }

        var title = await PromptDialog.AskAsync(_shell.Window, "New book", "Book title");
        if (string.IsNullOrWhiteSpace(title))
            return;

        LibrarySelection.CreateBook(_shell.Books.Location.RepoRoot, _shell.Books.Location.ManuscriptFolder, title);
        await OpenRootAsync(_shell.Books.Location.RepoRoot, enterLastBook: false);
        _shell.Feedback.Flash("Book created.");
    }

    async Task SyncWorkAsync()
    {
        var book = _shell.Session.SelectedBook;
        if (book is null)
            return;
        var repo = _shell.Books.Location.RepoRoot;
        var remote = string.IsNullOrWhiteSpace(repo) ? null : await Task.Run(() => LibrarySelection.RemoteLabel(repo));
        try
        {
            await _shell.WorkItems.SyncForOpenBookAsync(remote, book.Id, book.Title);
        }
        catch
        {
            // Work panel and sign-in carry explicit errors; chrome stays empty.
        }
    }
}
