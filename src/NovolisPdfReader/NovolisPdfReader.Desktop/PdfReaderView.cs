using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Pdf.Abstractions;
using Novolis.Pdf.Core;
using Novolis.Pdf.Rendering;
using Novolis.Pdf.Rendering.Skia;

namespace NovolisPdfReader.Desktop;

internal sealed class PdfReaderView : UserControl
{
    readonly TextBlock _status = new() { Text = "Open a PDF to read it." };
    readonly TextBlock _pageLabel = new() { Text = "No document" };
    readonly Image _page = new() { Stretch = Avalonia.Media.Stretch.Uniform };
    readonly PdfSkiaPageRenderer _renderer = new();
    PdfDocumentSession? _session;
    int _pageIndex;
    int _pageCount;

    public PdfReaderView(string? startupPath)
    {
        var open = new Button { Content = "Open" };
        var previous = new Button { Content = "Previous" };
        var next = new Button { Content = "Next" };
        open.Click += async (_, _) => await PickAndOpenAsync();
        previous.Click += async (_, _) => await ShowPageAsync(_pageIndex - 1);
        next.Click += async (_, _) => await ShowPageAsync(_pageIndex + 1);

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { open, previous, next, _pageLabel },
        };
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        GraphicalProfileBinding.Bind(_status, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);

        Content = new DockPanel
        {
            Margin = new Avalonia.Thickness(12),
            Children =
            {
                toolbar,
                _status,
                new ScrollViewer { Content = _page },
            },
        };

        if (!string.IsNullOrWhiteSpace(startupPath))
            AttachedToVisualTree += async (_, _) => await OpenPathAsync(startupPath);
    }

    async Task PickAndOpenAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open PDF",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("PDF") { Patterns = ["*.pdf"] },
            ],
        });
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
            await OpenPathAsync(path);
    }

    async Task OpenPathAsync(string path)
    {
        _status.Text = "Opening " + Path.GetFileName(path);
        try
        {
            if (_session is not null)
                await _session.DisposeAsync();

            var source = PdfSources.OpenFile(path);
            _session = await PdfDocumentSession.OpenAsync(
                source,
                new PdfOpenOptions
                {
                    PasswordProvider = AskPasswordAsync,
                });
            _pageCount = PdfPageTree.Resolve(_session.Document).Count;
            _pageIndex = 0;
            await ShowPageAsync(0);
            _status.Text = Path.GetFileName(path);
        }
        catch (Exception exception)
        {
            _status.Text = exception.Message;
        }
    }

    async Task ShowPageAsync(int pageIndex)
    {
        if (_session is null || pageIndex < 0 || pageIndex >= _pageCount)
            return;

        var rendered = await _renderer.RenderAsync(_session.Document, new PdfRenderRequest(pageIndex));
        await using var stream = new MemoryStream(rendered.PngBytes);
        _page.Source = new Bitmap(stream);
        _pageIndex = pageIndex;
        _pageLabel.Text = $"Page {pageIndex + 1} of {_pageCount}";
    }

    async ValueTask<string?> AskPasswordAsync(PdfPasswordRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var message = request.PreviousFailure == PdfPasswordFailureReason.Invalid
            ? "That password was not accepted. Try again."
            : "This PDF is password protected.";
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            var dialog = new PasswordPromptWindow(message);
            if (owner is null)
                return null;
            return await dialog.ShowDialog<string?>(owner);
        });
    }
}
