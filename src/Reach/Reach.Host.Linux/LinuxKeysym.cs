namespace Novolis.Reach.Host.Linux;

internal static class LinuxKeysym
{
    internal static int? FromCharacter(char character) => character switch
    {
        '\r' or '\n' => 0xff0d,
        '\t' => 0xff09,
        '\b' => 0xff08,
        >= ' ' and <= '~' => character,
        >= '\u00a0' and <= '\u00ff' => character,
        _ => null,
    };
}
