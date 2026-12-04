using System.Diagnostics;
using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>Repo, remote, and manuscript folder for the library place.</summary>
internal static class LibrarySelection
{
    public readonly record struct Decision(
        string RepoRoot,
        string RepoName,
        string Remote,
        string? ManuscriptFolder,
        bool AskedBecauseSrcMissing,
        bool AutomaticSrc);

    public static string FindRepo(string start)
    {
        var full = Path.GetFullPath(string.IsNullOrWhiteSpace(start) ? Environment.CurrentDirectory : start);
        var dir = new DirectoryInfo(full);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git"))
                || File.Exists(Path.Combine(dir.FullName, ".git")))
                return dir.FullName;
            dir = dir.Parent;
        }

        return full;
    }

    public static Decision Decide(string repoRoot, string? savedFolder, bool savedIsAutomatic)
    {
        var root = Path.GetFullPath(repoRoot);
        var name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(name))
            name = root;
        var remote = RemoteLabel(root);
        var src = Path.Combine(root, "src");
        var srcExists = Directory.Exists(src);

        if (!string.IsNullOrWhiteSpace(savedFolder)
            && Directory.Exists(savedFolder)
            && !savedIsAutomatic)
        {
            return new Decision(root, name, remote, Path.GetFullPath(savedFolder), !srcExists, false);
        }

        if (srcExists)
            return new Decision(root, name, remote, src, false, true);

        if (!string.IsNullOrWhiteSpace(savedFolder) && Directory.Exists(savedFolder))
            return new Decision(root, name, remote, Path.GetFullPath(savedFolder), true, false);

        return new Decision(root, name, remote, null, true, false);
    }

    public static string WorkspaceRoot(string repoRoot, string manuscriptFolder)
    {
        if (ManuscriptWorkspace.TryOpen(repoRoot, out var fromRepo) && fromRepo is not null)
            return fromRepo.ContentRoot;
        if (ManuscriptWorkspace.TryOpen(manuscriptFolder, out var fromFolder) && fromFolder is not null)
            return fromFolder.ContentRoot;
        return Path.GetFullPath(manuscriptFolder);
    }

    public static string CreateBook(string repoRoot, string manuscriptFolder, string title)
    {
        var id = Slug(title);
        var src = Path.Combine(repoRoot, "src");
        string bookDir;
        if (Directory.Exists(src)
            && (string.Equals(Path.GetFullPath(manuscriptFolder), Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase)
                || Path.GetFullPath(manuscriptFolder).StartsWith(Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase)))
        {
            var universe = Path.Combine(src, "Fiction", "local");
            Directory.CreateDirectory(universe);
            var universeYaml = Path.Combine(universe, "universe.yaml");
            if (!File.Exists(universeYaml))
                File.WriteAllText(universeYaml, "title: Local\n");
            var manuscript = Path.Combine(repoRoot, "manuscript.yaml");
            if (!File.Exists(manuscript))
                File.WriteAllText(manuscript, "protocol: novolis.manuscript\nversion: 1\n");
            bookDir = Path.Combine(universe, id);
        }
        else
        {
            bookDir = Path.Combine(manuscriptFolder, "content", "books", id);
        }

        var chapters = Path.Combine(bookDir, "Chapters");
        Directory.CreateDirectory(chapters);
        var safeTitle = title.Replace("\"", "'", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(bookDir, "book.yaml"), $"title: \"{safeTitle}\"\n");
        File.WriteAllText(Path.Combine(chapters, "01.md"), $"# {safeTitle}\n\n");
        return bookDir;
    }

    public static string RemoteLabel(string repoRoot)
    {
        try
        {
            var psi = new ProcessStartInfo("git")
            {
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("remote");
            psi.ArgumentList.Add("get-url");
            psi.ArgumentList.Add("origin");
            using var process = Process.Start(psi);
            if (process is null)
                return "No remote";
            var output = process.StandardOutput.ReadToEnd().Trim();
            if (!process.WaitForExit(4000))
                return "No remote";
            return process.ExitCode == 0 && output.Length > 0 ? output : "No remote";
        }
        catch
        {
            return "No remote";
        }
    }

    static string Slug(string title)
    {
        var chars = title.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars).Trim('-');
        while (slug.Contains("--", StringComparison.Ordinal))
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        return slug.Length == 0 ? "book" : slug;
    }
}
