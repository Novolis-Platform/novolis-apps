using Avalonia.Platform.Storage;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    bool _catalogOpen;

    void WireLibrary()
    {
        _surface.LibraryRequested += (_, _) => ShowLibrary();
        _surface.EnterBookRequested += async (_, pick) => await EnterBookAsync(pick);
        _surface.NewBookRequested += async (_, _) => await CreateBookAsync();
        _surface.ChooseRepoRequested += async (_, _) => await ChooseRepositoryAsync();
        _surface.ChooseFolderRequested += async (_, _) => await ChooseManuscriptFolderAsync();
    }

    async Task OpenLibraryRootAsync(string path, bool enterLastBook)
    {
        if (!await SaveCurrentIfNeededAsync())
            return;
        _catalogOpen = _library.Open(path, enterLastBook);
        if (_catalogOpen)
        {
            _printSettings = ManuscriptPrintSettings.Load(_session.PrintSettingsPath);
            _speech.LoadWorkspaceVoice();
            if (enterLastBook && _library.PreferredChapter is { } chapter)
            {
                await LoadChapterAsync(chapter, skipSavePrompt: true);
                return;
            }
        }
        ShowLibrary();
    }

    async Task EnterBookAsync(BookPick pick)
    {
        if (!await SaveCurrentIfNeededAsync() || _library.SelectBook(pick.SeriesId, pick.BookId) is null)
            return;
        _settings.Save();
        if (_library.PreferredChapter is { } chapter)
        {
            await LoadChapterAsync(chapter, skipSavePrompt: true);
            return;
        }
        _session.FileWatcher.Stop();
        LoadEditorSource("", "");
        ShowPage();
    }

    void ShowLibrary()
    {
        _place = StudioPlace.Library;
        _surface.ActiveMenu = "Library";
        _feedback.SetStatus(string.Empty);
        var books = new List<LibraryBookRow>();
        foreach (var series in _session.Series)
        {
            foreach (var book in series.Books)
                books.Add(new LibraryBookRow(series.Id, book.Id, book.Title, $"{series.Title} · {book.Chapters.Count} chapters"));
        }

        foreach (var book in _session.StandaloneBooks)
            books.Add(new LibraryBookRow(null, book.Id, book.Title, $"{book.Chapters.Count} chapters"));

        _surface.ShowLibrary(new LibraryPresentation
        {
            HasRepo = !string.IsNullOrWhiteSpace(_library.Location.RepoRoot),
            RepoName = string.IsNullOrWhiteSpace(_library.Location.RepoName) ? "Repo" : _library.Location.RepoName,
            LocalPath = _library.Location.RepoRoot,
            Remote = string.IsNullOrWhiteSpace(_library.Location.Remote) ? "No remote" : _library.Location.Remote,
            ManuscriptFolder = _library.Location.ManuscriptFolder,
            AutomaticSrc = _library.Location.AutomaticSrc,
            AskForFolder = _library.Location.AskedBecauseSrcMissing && _library.Location.ManuscriptFolder is null,
            Books = _catalogOpen ? books : [],
        });
    }

    async Task ChooseRepositoryAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open books workspace",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
            return;

        var path = folders[0].Path.LocalPath;
        await OpenLibraryRootAsync(path, enterLastBook: false);
    }

    async Task ChooseManuscriptFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Manuscript folder",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
            return;

        _settings.Settings.ManuscriptFolder = folders[0].Path.LocalPath;
        _settings.Settings.ManuscriptFolderIsAutomatic = false;
        _settings.Save();
        await OpenLibraryRootAsync(_settings.Settings.RepoRoot ?? folders[0].Path.LocalPath, enterLastBook: false);
    }

    async Task CreateBookAsync()
    {
        if (_library.Location.ManuscriptFolder is null)
        {
            _feedback.FlashWarning("Choose the manuscript folder first.");
            return;
        }

        var title = await PromptDialog.AskAsync(this, "New book", "Book title");
        if (string.IsNullOrWhiteSpace(title))
            return;

        LibrarySelection.CreateBook(_library.Location.RepoRoot, _library.Location.ManuscriptFolder, title);
        await OpenLibraryRootAsync(_library.Location.RepoRoot, enterLastBook: false);
        _feedback.Flash("Book created.");
    }
}
