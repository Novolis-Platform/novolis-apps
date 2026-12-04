using Avalonia.Platform.Storage;

namespace BooksWriterStudio.Services;

/// <summary>A chapter layout or the bytes of an already-created reader packet, never the raster previews.</summary>
internal sealed class PreviewPdf
{
    readonly Func<byte[]> _getBytes;
    readonly string? _originalPath;

    PreviewPdf(string name, Func<byte[]> getBytes, string? originalPath = null) =>
        (SuggestedName, _getBytes, _originalPath) = (name, getBytes, originalPath);

    public string SuggestedName { get; }

    public static PreviewPdf Chapter(PreviewPdfLayout layout)
    {
        var stem = string.Join("-", layout.Title.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        return new((stem.Length > 0 ? stem + "-chapter" : "Chapter") + ".pdf", layout.RenderPdf);
    }

    public static PreviewPdf Packet(string path, byte[] originalBytes) =>
        new(Path.GetFileName(path), () => originalBytes, Path.GetFullPath(path));

    public async Task<bool> SaveAsync(IStorageFile? destination)
    {
        if (destination is null)
            return false; // Native picker cancellation: do not render, open a file, or update studio state.

        if (destination.TryGetLocalPath() is { } path)
        {
            await Task.Run(() => SaveLocal(path));
        }
        else
        {
            // Some storage providers return a URI rather than a local path. Prepare all bytes before opening it.
            var bytes = await Task.Run(_getBytes);
            await using var output = await destination.OpenWriteAsync();
            if (output.CanSeek)
            {
                output.Position = 0;
                output.SetLength(0);
            }
            await output.WriteAsync(bytes);
        }
        return true;
    }

    public void SaveLocal(string path)
    {
        var target = Path.GetFullPath(path);
        var bytes = _getBytes();
        if (string.Equals(target, _originalPath, StringComparison.Ordinal)
            && File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
            return;

        // Stage beside the destination: even a hard-linked or aliased packet path is never truncated in place.
        var staged = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(staged, bytes);
            File.Move(staged, target, overwrite: true);
        }
        finally
        {
            File.Delete(staged);
        }
    }
}
