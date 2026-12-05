using System.Diagnostics;

namespace BooksWriterStudio.Services;

/// <summary>Reads the GitHub CLI credential when the BooksMobile app token cannot see issues.</summary>
internal static class GitHubCliAccess
{
    public static async Task<string?> TryReadAsync(CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo("gh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("auth");
        psi.ArgumentList.Add("token");
        using var process = Process.Start(psi);
        if (process is null)
            return null;
        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (process.ExitCode != 0)
            return null;
        var token = output.Trim();
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }
}
