namespace Novolis.Reach.Host.Linux;

internal static class LinuxEvdevKey
{
    internal static int? FromVirtualKey(int virtualKey) => virtualKey switch
    {
        >= 0x41 and <= 0x5A => Letter(virtualKey),
        >= 0x30 and <= 0x39 => Digit(virtualKey),
        >= 0x60 and <= 0x69 => Numpad(virtualKey),
        >= 0x70 and <= 0x7B => Function(virtualKey),
        0x08 => 14,
        0x09 => 15,
        0x0D => 28,
        0x1B => 1,
        0x20 => 57,
        0x25 => 105,
        0x26 => 103,
        0x27 => 106,
        0x28 => 108,
        0x2D => 110,
        0x2E => 111,
        0x24 => 102,
        0x23 => 107,
        0x21 => 104,
        0x22 => 109,
        0x10 => 42,
        0x11 => 29,
        0x12 => 56,
        0x5B => 125,
        0x5C => 126,
        0x14 => 58,
        0x2C => 99,
        0x13 => 119,
        0xBB => 13,
        0xBD => 12,
        0xBC => 51,
        0xBE => 52,
        0xBF => 53,
        0xDB => 26,
        0xDD => 27,
        0xDC => 43,
        0xBA => 39,
        0xDE => 40,
        0xC0 => 41,
        _ => null,
    };

    private static int Letter(int virtualKey) => virtualKey switch
    {
        'A' => 30, 'B' => 48, 'C' => 46, 'D' => 32, 'E' => 18,
        'F' => 33, 'G' => 34, 'H' => 35, 'I' => 23, 'J' => 36,
        'K' => 37, 'L' => 38, 'M' => 50, 'N' => 49, 'O' => 24,
        'P' => 25, 'Q' => 16, 'R' => 19, 'S' => 31, 'T' => 20,
        'U' => 22, 'V' => 47, 'W' => 17, 'X' => 45, 'Y' => 21,
        'Z' => 44, _ => 0,
    };

    private static int Digit(int virtualKey) => virtualKey == '0' ? 11 : 2 + (virtualKey - '1');

    private static int Numpad(int virtualKey) => virtualKey switch
    {
        0x60 => 82, 0x61 => 79, 0x62 => 80, 0x63 => 81, 0x64 => 75,
        0x65 => 76, 0x66 => 77, 0x67 => 71, 0x68 => 72, 0x69 => 73,
        _ => 0,
    };

    private static int Function(int virtualKey) => virtualKey switch
    {
        0x7A => 87,
        0x7B => 88,
        _ => 59 + (virtualKey - 0x70),
    };
}
