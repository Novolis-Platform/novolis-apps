using System.Diagnostics;

namespace Novolis.Reach.Host.Linux;

internal static class LinuxClipboard
{
    internal static Task<string?> ReadTextAsync(CancellationToken cancellationToken) =>
        RunAsync("wl-paste", ["-n", "-t", "text/plain"], input: null, cancellationToken);

    internal static async Task WriteTextAsync(string text, CancellationToken cancellationToken)
    {
        await RunAsync("wl-copy", ["-t", "text/plain"], text, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<string?> RunAsync(
        string fileName,
        string[] arguments,
        string? input,
        CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    RedirectStandardInput = input is not null,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };
            foreach (var argument in arguments)
                process.StartInfo.ArgumentList.Add(argument);

            if (!process.Start())
                return null;

            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken)
                    .ConfigureAwait(false);
                process.StandardInput.Close();
            }

            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken)
                .ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode == 0 ? output : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
