using Novolis.IO.Git;

namespace BooksWriterStudio.Services;

/// <summary>Repository operations for the selected book, off the UI thread.</summary>
internal sealed class BookChanges(GitRepositoryService git)
{
    public Task<bool> IsPendingAsync(string repo, string bookDirectory) => Task.Run(() =>
    {
        var relative = Path.GetRelativePath(repo, bookDirectory).Replace('\\', '/').Trim('/');
        if (relative is "" or ".")
            return false;
        var status = git.GetStatus(repo, lite: true);
        return status.DirtyFiles.Any(line => IsBookPath(line, relative));
    });

    public Task<GitOperationResult> PushAsync(string repo, string bookDirectory, string message) =>
        Task.Run(() => git.Checkpoint(repo, message, new CheckpointOptions { Pathspecs = [bookDirectory], Push = true }));

    static bool IsBookPath(string porcelain, string relative)
    {
        if (porcelain.Length < 4)
            return false;
        var path = porcelain[3..].Trim();
        var arrow = path.LastIndexOf(" -> ", StringComparison.Ordinal);
        if (arrow >= 0)
            path = path[(arrow + 4)..];
        path = path.Trim('"').Replace('\\', '/');
        return path.Equals(relative, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(relative + "/", StringComparison.OrdinalIgnoreCase);
    }
}
