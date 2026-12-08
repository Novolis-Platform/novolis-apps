using System.Globalization;
using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>Chapter numbers as the chapter list shows them.</summary>
internal static class ChapterNumbering
{
    public static string Label(ChapterInfo chapter, ref int number, ref int appendix)
    {
        if (ChapterInsertionService.IsNumberedChapter(chapter))
            return (++number).ToString("00", CultureInfo.InvariantCulture);
        if (chapter.Kind == ChapterKind.Appendix)
            return "A" + (++appendix).ToString("00", CultureInfo.InvariantCulture);
        return "";
    }

    public static string WithTitle(string label, string title) =>
        label.Length == 0 ? title : label + "  " + title;
}
