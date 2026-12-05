using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed record BookPick(string? SeriesId, string BookId);
