using Novolis.Avalonia.Cad.Core;

namespace CadStudio.Unit;

public sealed class CadStudioRecentFilesTests
{
    [Test]
    public async Task RememberRecent_PutsNewestFirstAndDropsDuplicates()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-cadstudio-recent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var first = Path.Combine(root, "alpha.cadjson");
            var second = Path.Combine(root, "beta.shipjson");
            await File.WriteAllTextAsync(first, "{}");
            await File.WriteAllTextAsync(second, "{}");

            var settings = new CadEditorSettings(root);
            settings.RememberRecentDocument(first);
            settings.RememberRecentDocument(second);
            settings.RememberRecentDocument(first);

            var recent = settings.RecentDocuments();
            await Assert.That(recent.Count).IsEqualTo(2);
            await Assert.That(recent[0]).IsEqualTo(Path.GetFullPath(first));
            await Assert.That(recent[1]).IsEqualTo(Path.GetFullPath(second));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task RecentDocuments_ReloadFromSettingsAndHonorClear()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-cadstudio-recent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "last.cadjson");
            await File.WriteAllTextAsync(path, "{}");
            var settings = new CadEditorSettings(root);
            settings.RememberRecentDocument(path);

            var reloaded = new CadEditorSettings(root);
            reloaded.Load();
            var recent = reloaded.RecentDocuments();
            await Assert.That(recent.Count).IsEqualTo(1);
            await Assert.That(recent[0]).IsEqualTo(Path.GetFullPath(path));

            reloaded.ClearRecentDocuments();
            await Assert.That(reloaded.RecentDocuments().Count).IsEqualTo(0);

            var afterClear = new CadEditorSettings(root);
            afterClear.Load();
            await Assert.That(afterClear.RecentDocuments().Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Load_SeedsRecentFromLastDocumentWhenListIsMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-cadstudio-recent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "legacy.cadjson");
            await File.WriteAllTextAsync(path, "{}");
            await File.WriteAllTextAsync(
                Path.Combine(root, "settings.json"),
                $$"""
                {
                  "lastDocumentPath": {{System.Text.Json.JsonSerializer.Serialize(path)}}
                }
                """);

            var settings = new CadEditorSettings(root);
            settings.Load();
            var recent = settings.RecentDocuments();
            await Assert.That(recent.Count).IsEqualTo(1);
            await Assert.That(recent[0]).IsEqualTo(Path.GetFullPath(path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task MenuHeader_AddsFolderWhenNamesCollide()
    {
        var paths = new[]
        {
            @"D:\jobs\alpha\hull.cadjson",
            @"D:\jobs\beta\hull.cadjson",
            @"D:\jobs\alpha\deck.cadjson",
        };

        await Assert.That(CadStudio.CadStudioRecentFiles.MenuHeader(paths[0], paths))
            .IsEqualTo(@"hull.cadjson — D:\jobs\alpha");
        await Assert.That(CadStudio.CadStudioRecentFiles.MenuHeader(paths[2], paths))
            .IsEqualTo("deck.cadjson");
        await Assert.That(CadStudio.CadStudioRecentFiles.IsShipPath(paths[0])).IsFalse();
        await Assert.That(CadStudio.CadStudioRecentFiles.IsShipPath(@"D:\jobs\alpha\ship.shipjson")).IsTrue();
    }
}
