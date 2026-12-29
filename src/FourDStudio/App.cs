using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Microsoft.Extensions.DependencyInjection;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace FourDStudio;

public sealed class App : Application
{
    public const string AgentEndpoint = "novolis-avalonia-agent-fourd";

    static AgentHost? s_agentHost;

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        GraphicalProfile.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = Program.ApplicationHost.Services.GetRequiredService<MainWindow>();
            desktop.MainWindow = window;
            Novolis.Apps.Branding.AppBrand.ApplyWindowIcon(window);
            if (AgentHost.IsEnabledByEnvironment())
                s_agentHost = AgentHost.Attach(window, AgentEndpoint);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
