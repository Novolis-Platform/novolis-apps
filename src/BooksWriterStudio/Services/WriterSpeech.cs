using Novolis.Avalonia.Speech;
using Novolis.Manuscript.Export.Audio;

namespace BooksWriterStudio.Services;

internal sealed class WriterSpeech(SpeechFront front, SpeechPreview preview, WriterSession session)
{
    VoiceSettings _voice = new();

    public Task InitializeAsync() => WriterSpeechStartup.InitializeAsync(front);

    public void LoadWorkspaceVoice() => _voice = File.Exists(session.VoiceMapPath)
        ? VoiceMapStore.Load(session.VoiceMapPath)
        : new VoiceSettings();

    public Task SpeakAsync(string text) => preview.PreviewAsync(text, _voice);
}
