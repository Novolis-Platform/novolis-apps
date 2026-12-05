using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed class LibraryPresentation
{
    public string RepoName { get; init; } = "";
    public string LocalPath { get; init; } = "";
    public string Remote { get; init; } = "No remote";
    public bool HasRepo { get; init; }
    public string? ManuscriptFolder { get; init; }
    public bool AutomaticSrc { get; init; }
    public bool AskForFolder { get; init; }
    public IReadOnlyList<LibraryBookRow> Books { get; init; } = [];
}
