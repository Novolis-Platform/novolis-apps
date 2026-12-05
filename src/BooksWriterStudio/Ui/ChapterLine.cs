using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed record ChapterLine(
    string Number,
    string Title,
    string Id,
    bool Active,
    string Pov = "",
    string Location = "",
    string Date = "",
    string Status = "",
    string? SourcePath = null,
    bool CanInsert = false);
