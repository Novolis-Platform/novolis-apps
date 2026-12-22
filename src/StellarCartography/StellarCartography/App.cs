using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace StellarCartography;

public sealed class App : Application
{
    public const string AgentEndpoint = "novolis-avalonia-agent-stellarcartography";

    public static IServiceProvider Services { get; set; } = null!;

    static AgentHost? s_agentHost;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        GraphicalProfile.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var page = Services.GetRequiredService<UniversePage>();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow { Content = page };
            Novolis.Apps.Branding.AppBrand.ApplyWindowIcon(desktop.MainWindow);
            if (AgentHost.IsEnabledByEnvironment())
                s_agentHost = AgentHost.Attach(desktop.MainWindow, AgentEndpoint);
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            single.MainView = page;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
