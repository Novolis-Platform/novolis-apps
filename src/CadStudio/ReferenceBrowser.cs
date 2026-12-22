using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace CadStudio;

internal sealed partial class MainWindow
{
    private sealed record ReferenceItem(string Title, string Area, string Path, string Hash, Guid[] Entities)
    {
        public override string ToString() => $"{Title}   /   {Area}";
    }

    private sealed record ReferenceList(int Schema, string Revision, string Model, string Fingerprint, ReferenceItem[] Items);

    private async Task BrowseReferencesAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a CAD reference catalogue",
            FileTypeFilter = [new FilePickerFileType("Catalogue") { Patterns = ["*.json"] }]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try
        {
            var catalogue = JsonSerializer.Deserialize<ReferenceList>(await File.ReadAllBytesAsync(path), JsonSerializerOptions.Web);
            if (catalogue is not { Schema: 1, Items: not null }) throw new InvalidDataException("Unsupported catalogue.");
            var query = new TextBox { PlaceholderText = "Search title or compartment" };
            var list = new ListBox { ItemsSource = catalogue.Items };
            var status = new TextBlock { Text = "Select an item to inspect its reference path." };
            var pick = new Button { Content = "Select in current CAD document", IsEnabled = false };
            var panel = new DockPanel { Margin = new Avalonia.Thickness(16) };
            DockPanel.SetDock(query,Dock.Top);
            DockPanel.SetDock(status,Dock.Bottom);
            DockPanel.SetDock(pick,Dock.Bottom);
            panel.Children.Add(query);
            panel.Children.Add(pick);
            panel.Children.Add(status);
            panel.Children.Add(list);
            var window = new Window { Title = $"CAD references / {catalogue.Revision}", Width = 840, Height = 560, Content = panel };
            query.TextChanged += (_,_) => list.ItemsSource = catalogue.Items.Where(i =>
                i.ToString().Contains(query.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToArray();
            list.SelectionChanged += (_,_) =>
            {
                var item = list.SelectedItem as ReferenceItem;
                status.Text = item?.Path ?? "";
                pick.IsEnabled = item?.Entities is { Length: > 0 };
            };
            pick.Click += (_,_) =>
            {
                if (list.SelectedItem is not ReferenceItem item) return;
                try
                {
                    if (_doc.IsDirty || !File.Exists(_doc.DocumentPath) ||
                        !string.Equals(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_doc.DocumentPath))),
                            catalogue.Fingerprint,StringComparison.OrdinalIgnoreCase))
                    {
                        status.Text = $"Open the matching saved revision first: {catalogue.Model}";
                        return;
                    }
                    if (item.Entities.Any(id => !_doc.Document.Entities.Any(e => e.Id == id)))
                    {
                        status.Text = "Missing model components.";
                        return;
                    }
                    SetStudioWorkspace(StudioWorkspace.Draft3D);
                    _doc.SetSelection(null);
                    foreach (var id in item.Entities) _doc.SetSelection(id, additive:true);
                    window.Close();
                }
                catch (IOException ex) { status.Text = ex.Message; }
            };
            await window.ShowDialog(this);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _feedback.FlashError(ex.Message);
        }
    }
}