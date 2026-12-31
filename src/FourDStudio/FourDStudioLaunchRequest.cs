namespace FourDStudio;

internal readonly record struct FourDStudioLaunchRequest(FourDStudioLaunchKind Kind, string? Path)
{
    public static FourDStudioLaunchRequest None { get; } = new(FourDStudioLaunchKind.None, null);
}
