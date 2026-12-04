using Avalonia.Input;
using Novolis.Avalonia.Controls;
using Novolis.Manuscript;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_readAnythingMode)
            {
                SetReadAnythingMode(false);
                e.Handled = true;
                return;
            }

            if (_checkOpen || _sendOpen || _pushOpen)
            {
                DismissOverlay();
                e.Handled = true;
                return;
            }

            if (_previewOpen || _refsOpen)
            {
                _previewOpen = false;
                _refsOpen = false;
                ShowPage();
                e.Handled = true;
                return;
            }

            if (_place is StudioPlace.Lookup or StudioPlace.Index)
            {
                ShowPage();
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.F11)
        {
            ToggleFocusMode();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.R)
        {
            ToggleReferences();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.S)
        {
            TrySaveCurrent();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.P)
        {
            _ = GoToChapterAsync();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Space)
        {
            _ = SpeakAsync();
            e.Handled = true;
        }
    }

    async Task GoToChapterAsync()
    {
        if (_session.SelectedBook is not { } book)
            return;
        var chapter = await FilteredPickerDialog<ChapterInfo>.ShowAsync(this, "Go To Chapter", book.Chapters,
            ch => $"{ch.Id} — {ch.Title}");
        if (chapter is not null)
            await LoadChapterAsync(chapter, skipSavePrompt: false);
    }
}
