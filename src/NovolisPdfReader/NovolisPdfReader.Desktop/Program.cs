using Avalonia;

namespace NovolisPdfReader.Desktop;

internal static class Program
{
    internal static string? StartupPath { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        StartupPath = args.Length > 0 && File.Exists(args[0]) ? Path.GetFullPath(args[0]) : null;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
