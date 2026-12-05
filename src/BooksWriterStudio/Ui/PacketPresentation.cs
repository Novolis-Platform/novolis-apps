using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed class PacketPresentation
{
    public string BookTitle { get; init; } = "";
    public bool ThisChapter { get; init; } = true;
    public bool ChosenChapters { get; init; }
    public bool WholeBook { get; init; }
    public IReadOnlyList<(string Id, string Title, bool On)> Chapters { get; init; } = [];
    public string Reader { get; init; } = "";
    public bool IncludeCover { get; init; } = true;
    public bool Created { get; init; }
    public string? OutputPath { get; init; }
    public IReadOnlyList<byte[]> Pages { get; init; } = [];
}
