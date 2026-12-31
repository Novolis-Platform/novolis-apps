namespace FourDStudio;

/// <summary>Command-line open and CAD-link requests for 4D Studio.</summary>
internal static class FourDStudioLaunch
{
    public static FourDStudioLaunchRequest Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--smoke", StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.Equals(arg, "--open", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
                return FromPath(args[i + 1]);
            if (string.Equals(arg, "--link", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
                return new FourDStudioLaunchRequest(FourDStudioLaunchKind.LinkCad, args[i + 1]);
            if (!arg.StartsWith('-'))
                return FromPath(arg);
        }

        return FourDStudioLaunchRequest.None;
    }

    private static FourDStudioLaunchRequest FromPath(string path)
    {
        if (path.EndsWith(".cadjson", StringComparison.OrdinalIgnoreCase))
            return new FourDStudioLaunchRequest(FourDStudioLaunchKind.LinkCad, path);
        return new FourDStudioLaunchRequest(FourDStudioLaunchKind.OpenScene, path);
    }
}
