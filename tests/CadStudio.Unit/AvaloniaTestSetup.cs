using Avalonia;
using Avalonia.Headless;

namespace CadStudio.Unit;

internal static class AvaloniaTestSetup
{
    static readonly object Gate = new();
    static bool _ready;

    internal static void Ensure()
    {
        lock (Gate)
        {
            if (_ready)
                return;

            AppBuilder.Configure<Application>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .SetupWithoutStarting();
            _ready = true;
        }
    }
}
