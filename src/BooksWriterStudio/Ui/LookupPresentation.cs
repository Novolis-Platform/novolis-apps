using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed class LookupPresentation
{
    public string Query { get; init; } = "";
    public string Prose { get; init; } = "";
    public IReadOnlyList<ReferenceHit> Hits { get; init; } = [];
    public string? Reading { get; init; }
    public bool ReadAnything { get; init; }
}
