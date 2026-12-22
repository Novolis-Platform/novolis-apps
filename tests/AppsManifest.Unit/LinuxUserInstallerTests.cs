using Novolis.Apps.Manifest;

namespace Novolis.Apps.Manifest.Unit;

public class LinuxUserInstallerTests
{
    [Test]
    public async Task SetupScript_InstallsPerUserAndKeepsPayloadMarker()
    {
        var script = LinuxUserInstaller.BuildScript(
            "books-writer-studio",
            "Books Writer Studio",
            "BooksWriterStudio",
            "2027.0.1.1");

        await Assert.That(script.StartsWith("#!/bin/sh\n", StringComparison.Ordinal)).IsTrue();
        await Assert.That(script).Contains("novolis/programs/$APP_KEY");
        await Assert.That(script).Contains("Do not run this installer with sudo.");
        await Assert.That(script).Contains("uninstall.sh");
        await Assert.That(script).Contains("exit 0\n" + LinuxUserInstaller.PayloadMarker);
        await Assert.That(script).Contains("APP_NAME='Books Writer Studio'");
        await Assert.That(script).Contains("StartupWMClass=$EXE_NAME");
        await Assert.That(script).Contains("pixmaps");
        await Assert.That(script).Contains("gtk-update-icon-cache");
        await Assert.That(script).Contains("index.theme");
        await Assert.That(script).Contains("%F");
        await Assert.That(script).Contains("256x256/apps/novolis-$APP_KEY.png");
    }

    [Test]
    public async Task Build_AppendsGzipPayloadAfterTheMarker()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-linux-installer-" + Guid.NewGuid().ToString("N"));
        var publish = Path.Combine(root, "app");
        Directory.CreateDirectory(publish);
        await File.WriteAllTextAsync(Path.Combine(publish, "BooksWriterStudio"), "fake");
        var installer = Path.Combine(root, "setup.run");

        try
        {
            LinuxUserInstaller.Build(
                publish,
                installer,
                "books-writer-studio",
                "Books Writer Studio",
                "BooksWriterStudio",
                "2027.0.1.1");

            var bytes = await File.ReadAllBytesAsync(installer);
            var marker = System.Text.Encoding.UTF8.GetBytes(LinuxUserInstaller.PayloadMarker + "\n");
            var index = IndexOf(bytes, marker);
            await Assert.That(index).IsGreaterThan(0);
            var payload = index + marker.Length;
            await Assert.That(bytes.Length).IsGreaterThan(payload + 2);
            await Assert.That(bytes[payload]).IsEqualTo((byte)0x1f);
            await Assert.That(bytes[payload + 1]).IsEqualTo((byte)0x8b);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task BooksWriterStudioShipsLinuxInstallerChannel()
    {
        var root = FindRepoRoot();
        var json = await File.ReadAllTextAsync(Path.Combine(root, "build", "apps.json"));
        await Assert.That(json).Contains("\"linux-tar\"");
        await Assert.That(json).Contains("\"exeName\": \"BooksWriterStudio\"");
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
                return i;
        }

        return -1;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "build", "apps.json")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find novolis-apps root.");
    }
}
