using Avalonia.Input;
using BooksWriterStudio.Ui;
using Novolis.Avalonia.Controls;

namespace BooksWriterStudio.Shell;

internal sealed class StudioKeys
{
    readonly WriterShell _shell;

    public StudioKeys(WriterShell shell) => _shell = shell;

    public async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            await EscapeAsync(e);
            return;
        }

        if (e.Key == Key.F11)
        {
            _shell.Pages.ToggleFocus();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.R)
        {
            _shell.Reading.ToggleChapterPage();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.S)
        {
            _shell.Editor.TrySave();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.P)
        {
            await GoToChapterAsync();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Space)
        {
            await _shell.Reading.SpeakAsync();
            e.Handled = true;
        }
    }

    async Task EscapeAsync(KeyEventArgs e)
    {
        var view = _shell.View;
        if (view.ReadAnything)
        {
            _shell.Reading.SetReadAnything(false);
            e.Handled = true;
            return;
        }

        if (view.Place == StudioPlace.Work)
        {
            _shell.Work.LeaveWorkPage();
            e.Handled = true;
            return;
        }

        if (view.CheckOpen || view.SendOpen || view.PushOpen)
        {
            _shell.Pages.Dismiss();
            e.Handled = true;
            return;
        }

        if (view.Room != EditorRoom.Draft)
        {
            view.Room = EditorRoom.Draft;
            view.JourneyFact = "";
            _shell.Pages.Show();
            e.Handled = true;
            return;
        }

        if (view.Place is StudioPlace.Lookup or StudioPlace.Index)
        {
            _shell.Pages.Show();
            e.Handled = true;
        }

        await Task.CompletedTask;
    }

    async Task GoToChapterAsync()
    {
        if (_shell.Session.SelectedBook is not { } book)
            return;
        var chapter = await FilteredPickerDialog<Novolis.Manuscript.ChapterInfo>.ShowAsync(
            _shell.Window,
            "Go To Chapter",
            book.Chapters,
            ch => $"{ch.Id} — {ch.Title}");
        if (chapter is not null)
            await _shell.Editor.LoadAsync(chapter, skipSavePrompt: false, returnToDraft: false);
    }
}
