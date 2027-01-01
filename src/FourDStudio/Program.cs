using Avalonia;
using Avalonia.Win32;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Novolis.Agent.Surface;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;

namespace FourDStudio;

internal static class Program
{
    internal static IHost ApplicationHost { get; private set; } = null!;
    internal static AgentSurface? SceneSurface { get; private set; }
    internal static string[] Args { get; private set; } = [];

    [STAThread]
    public static void Main(string[] args)
    {
        Args = args;
        if (args.Any(a => string.Equals(a, "--smoke", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.ExitCode = SmokeRunner.Run();
            return;
        }

        ApplicationHost = Host.CreateDefaultBuilder(args)
            .ConfigureServices(services =>
            {
                services.AddSingleton(_ =>
                {
                    var session = new SceneSessionService();
                    session.ReplaceDocument(SceneDocument.CreateStage("Untitled"), path: null);
                    session.AppId = "fourd-studio";
                    FourDStudioCommands.ApplyEnvironment(session.Document, session.RenderSettings);
                    return session;
                });
                services.AddSingleton(sp => new FourDStudioSession(sp.GetRequiredService<SceneSessionService>()));
                services.AddTransient<MainWindow>();
            })
            .Build();

        ApplicationHost.Start();
        try
        {
            var session = ApplicationHost.Services.GetRequiredService<SceneSessionService>();
            var host = ApplicationHost.Services.GetRequiredService<FourDStudioSession>();
            SceneSurface = AgentSurface.AttachAll(host, session.Definition)
                           ?? AgentSurface.TryAttachFromEnvironment(host, session.Definition);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            if (SceneSurface is not null)
                SceneSurface.DisposeAsync().AsTask().GetAwaiter().GetResult();
            ApplicationHost.StopAsync().GetAwaiter().GetResult();
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Wgl] })
            .LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
}
