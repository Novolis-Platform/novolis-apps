using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace Merglyph.Desktop;

internal sealed class App : Application
{
    public const string AgentEndpoint = "novolis-avalonia-agent-merglyph";

    static AgentHost? s_agentHost;

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://AvaloniaEdit"))
        {
            Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml"),
        });
        GraphicalProfile.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
            Novolis.Apps.Branding.AppBrand.ApplyWindowIcon(desktop.MainWindow);
            if (AgentHost.IsEnabledByEnvironment())
                s_agentHost = AgentHost.Attach(desktop.MainWindow, AgentEndpoint);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
