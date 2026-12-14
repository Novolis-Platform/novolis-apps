using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using SinsOfACapitalismTycoon.Cli;

namespace SinsOfACapitalismTycoon.Ui;

public sealed class App : Application
{
    static AgentHost? s_agentHost;

    /// <summary>Set once before desktop lifetime starts.</summary>
    internal static RunOptions RunOptions { get; private set; } = RunOptions.Default;

    public static string? CoreReportText { get; private set; }

    internal static void Configure(RunOptions options, string? coreReportText)
    {
        RunOptions = options ?? RunOptions.Default;
        CoreReportText = coreReportText;
    }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        GraphicalProfile.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var options = RunOptions;
            Window window = options.Engine == EngineKind.Campaign
                ? new MainWindow(options)
                : new CoreReportWindow(CoreReportText ?? "");
            desktop.MainWindow = window;
            Novolis.Apps.Branding.AppBrand.ApplyWindowIcon(window);
            // Dedicated pipe so the default novolis-avalonia-agent endpoint cannot steal the session.
            if (AgentHost.IsEnabledByEnvironment())
            {
                var endpoint = Environment.GetEnvironmentVariable(UiTransportEndpoints.EndpointEnvVar);
                if (string.IsNullOrWhiteSpace(endpoint))
                {
                    endpoint = "novolis-avalonia-agent-sins";
                }

                s_agentHost = AgentHost.Attach(window, endpoint);
            }
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            var options = RunOptions with
            {
                Mode = AppMode.Avalonia,
                Engine = EngineKind.Campaign,
                Player = true,
                Seed = 42,
                // Leave room for the first long Parts hauls and normal Drive maintenance.
                DaysHours = 180L * 24,
                Board = JobBoardScope.Dock,
            };
            single.MainView = new MobileView(options);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
