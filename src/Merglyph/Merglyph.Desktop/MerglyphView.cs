using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Merglyph.Core;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Markdown;

namespace Merglyph.Desktop;

internal sealed class MerglyphView : UserControl
{
    readonly MarkdownSourceEditor _editor = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    readonly MarkdownPreviewPane _preview = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    readonly TextBlock _status = new() { Text = "Open or create a Markdown file." };
    readonly MarkdownDocumentReader _reader = new();
    string? _path;

    public MerglyphView(string? startupPath)
    {
        var open = new Button { Content = "Open" };
        var create = new Button { Content = "New" };
        var save = new Button { Content = "Save" };
        open.Click += async (_, _) => await OpenAsync();
        create.Click += async (_, _) => await CreateAsync();
        save.Click += async (_, _) => await SaveAsync();
        _editor.PropertyChanged += (_, e) =>
        {
            if (e.Property == MarkdownSourceEditor.TextProperty)
                _preview.Markdown = _editor.Text;
        };

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { open, create, save, _status },
        };
        DockPanel.SetDock(toolbar, Dock.Top);
        GraphicalProfileBinding.Bind(_status, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);

        Content = new DockPanel
        {
            Margin = new Avalonia.Thickness(12),
            Children =
            {
                toolbar,
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,*"),
                    Children =
                    {
                        _editor,
                        _preview,
                    },
                },
            },
        };
        Grid.SetColumn(_preview, 1);

        if (!string.IsNullOrWhiteSpace(startupPath))
            AttachedToVisualTree += async (_, _) => await LoadPathAsync(startupPath);
    }

    async Task OpenAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Markdown",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Markdown") { Patterns = ["*.md", "*.markdown", "*.mdown", "*.mkd"] },
            ],
        });
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
            await LoadPathAsync(path);
    }

    async Task CreateAsync()
    {
        var documents = UserDocumentsPaths.Resolve();
        Directory.CreateDirectory(documents);
        var path = Path.Combine(documents, "Untitled.md");
        var index = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(documents, $"Untitled-{index}.md");
            index++;
        }

        await File.WriteAllTextAsync(path, "# Untitled\n");
        await LoadPathAsync(path);
    }

    async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(_path))
        {
            _status.Text = "Open or create a file before saving.";
            return;
        }

        await File.WriteAllTextAsync(_path, _editor.Text ?? string.Empty);
        _status.Text = "Saved " + Path.GetFileName(_path);
    }

    async Task LoadPathAsync(string path)
    {
        if (!SupportedMarkdownDocuments.IsSupported(path))
        {
            _status.Text = "Choose a Markdown file.";
            return;
        }

        await using var stream = File.OpenRead(path);
        var document = await _reader.ReadAsync(new DocumentName(path), stream);
        _path = path;
        _editor.Text = document.Content.Value;
        _preview.Markdown = document.Content.Value;
        _status.Text = Path.GetFileName(path);
    }
}
