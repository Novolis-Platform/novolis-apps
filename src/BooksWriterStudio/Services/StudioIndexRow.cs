using System.Globalization;
using Novolis.Manuscript;
using Novolis.Manuscript.Metrics;

namespace BooksWriterStudio.Services;

internal sealed record StudioIndexRow(
    string Title,
    string Detail,
    string? ChapterId,
    string? PagePath = null,
    bool Skewable = false,
    int SkewDays = 0);

/// <summary>
/// Move story dates by a number of days.
/// <paramref name="BeforeChapter"/> shifts the chapters before <paramref name="ChapterId"/> and leaves that chapter onward alone.
/// </summary>
internal readonly record struct DateSkewRequest(string ChapterId, int Days, bool BeforeChapter = false);
