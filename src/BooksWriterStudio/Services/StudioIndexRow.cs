using System.Globalization;
using Novolis.Manuscript;
using Novolis.Manuscript.Metrics;

namespace BooksWriterStudio.Services;

internal sealed record StudioIndexRow(string Title, string Detail, string? ChapterId);
