using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Studio;

namespace CadStudio;

/// <summary>Opens a CAD reference catalogue and selects matching entities in the current document.</summary>
internal static class CadReferenceBrowser
{
    private sealed record ReferenceItem(string Title, string Area, string Path, string Hash, Guid[] Entities)
    {
        public override string ToString() => $"{Title}   /   {Area}";
    }

    private sealed record ReferenceList(int Schema, string Revision, string Model, string Fingerprint, ReferenceItem[] Items);

    public static async Task BrowseAsync(
        Window owner,
        CadDocumentSession document,
        Action<StudioWorkspace> setWorkspace,
        StudioFeedback feedback)
    {
        var path = await PickCatalogueAsync(owner);
        if (path is null)
            return;

        try
        {
            var catalogue = ReadCatalogue(path);
            await ShowCatalogueAsync(owner, document, setWorkspace, catalogue);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            feedback.FlashError(ex.Message);
        }
    }

    private static async Task<string?> PickCatalogueAsync(Window owner)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a CAD reference catalogue",
            FileTypeFilter = [new FilePickerFileType("Catalogue") { Patterns = ["*.json"] }],
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private static ReferenceList ReadCatalogue(string path)
    {
        var catalogue = JsonSerializer.Deserialize<ReferenceList>(File.ReadAllBytes(path), JsonSerializerOptions.Web);
        if (catalogue is not { Schema: 1, Items: not null })
            throw new InvalidDataException("Unsupported catalogue.");
        return catalogue;
    }

    private static async Task ShowCatalogueAsync(
        Window owner,
        CadDocumentSession document,
        Action<StudioWorkspace> setWorkspace,
        ReferenceList catalogue)
    {
        var query = new TextBox { PlaceholderText = "Search title or area" };
        var list = new ListBox { ItemsSource = catalogue.Items };
        var status = new TextBlock { Text = "Select an item to inspect its reference path." };
        var pick = new Button { Content = "Select in current CAD document", IsEnabled = false };
        var window = new Window
        {
            Title = $"CAD references / {catalogue.Revision}",
            Width = 840,
            Height = 560,
            Content = CataloguePanel(query, list, status, pick),
        };

        query.TextChanged += (_, _) => FilterCatalogue(list, catalogue, query.Text);
        list.SelectionChanged += (_, _) => ShowSelection(list, status, pick);
        pick.Click += (_, _) => SelectCatalogueItem(document, setWorkspace, catalogue, list, status, window);
        await window.ShowDialog(owner);
    }

    private static DockPanel CataloguePanel(TextBox query, ListBox list, TextBlock status, Button pick)
    {
        var panel = new DockPanel { Margin = new Avalonia.Thickness(16) };
        DockPanel.SetDock(query, Dock.Top);
        DockPanel.SetDock(status, Dock.Bottom);
        DockPanel.SetDock(pick, Dock.Bottom);
        panel.Children.Add(query);
        panel.Children.Add(pick);
        panel.Children.Add(status);
        panel.Children.Add(list);
        return panel;
    }

    private static void FilterCatalogue(ListBox list, ReferenceList catalogue, string? text)
    {
        list.ItemsSource = catalogue.Items
            .Where(item => item.ToString().Contains(text ?? "", StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static void ShowSelection(ListBox list, TextBlock status, Button pick)
    {
        var item = list.SelectedItem as ReferenceItem;
        status.Text = item?.Path ?? "";
        pick.IsEnabled = item?.Entities is { Length: > 0 };
    }

    private static void SelectCatalogueItem(
        CadDocumentSession document,
        Action<StudioWorkspace> setWorkspace,
        ReferenceList catalogue,
        ListBox list,
        TextBlock status,
        Window window)
    {
        if (list.SelectedItem is not ReferenceItem item)
            return;

        try
        {
            if (!MatchesSavedRevision(document, catalogue))
            {
                status.Text = $"Open the matching saved revision first: {catalogue.Model}";
                return;
            }

            if (item.Entities.Any(id => document.Document.Entities.All(entity => entity.Id != id)))
            {
                status.Text = "Missing model components.";
                return;
            }

            setWorkspace(StudioWorkspace.Draft3D);
            document.SetSelection(null);
            foreach (var id in item.Entities)
                document.SetSelection(id, additive: true);
            window.Close();
        }
        catch (IOException ex)
        {
            status.Text = ex.Message;
        }
    }

    private static bool MatchesSavedRevision(CadDocumentSession document, ReferenceList catalogue)
    {
        if (document.IsDirty || !File.Exists(document.DocumentPath))
            return false;
        var fingerprint = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(document.DocumentPath)));
        return string.Equals(fingerprint, catalogue.Fingerprint, StringComparison.OrdinalIgnoreCase);
    }
}
