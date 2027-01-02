using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Modeling;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace FourDStudio;

internal sealed class FourDEnvironmentPanel : UserControl
{
    private readonly FourDStudioSession _session;
    private readonly Action<string> _notice;
    private readonly TextBox _skybox;
    private readonly TextBox _sun;
    private readonly TextBox _ambient;
    private bool _syncing;

    public FourDEnvironmentPanel(FourDStudioSession session, Action<string> notice)
    {
        _session = session;
        _notice = notice;
        _skybox = Field("fourd.env.skybox");
        _sun = Field("fourd.env.sun");
        _ambient = Field("fourd.env.ambient");
        _skybox.LostFocus += (_, _) => Commit();
        _sun.LostFocus += (_, _) => Commit();
        _ambient.LostFocus += (_, _) => Commit();

        var title = new TextBlock { Text = "Environment", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        GraphicalProfileBinding.Bind(title, TextBlock.ForegroundProperty, Profile.TextResourceKey);
        Content = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(8),
            Children =
            {
                title,
                Label("Skybox"),
                _skybox,
                Label("Sun intensity"),
                _sun,
                Label("Ambient"),
                _ambient,
            },
        };
        AgentProperties.SetId(this, "fourd.environment");
        _session.Scene.DocumentChanged += () =>
        {
            if (Dispatcher.UIThread.CheckAccess())
                Refresh();
            else
                Dispatcher.UIThread.Post(Refresh);
        };
        Refresh();
    }

    public void Refresh()
    {
        if (_session.Scene.IsTimeTick)
            return;
        _syncing = true;
        var environment = _session.Scene.Document.Environment ?? new StageEnvironment();
        if (!_skybox.IsFocused)
            _skybox.Text = string.IsNullOrWhiteSpace(environment.Skybox) ? StageSkybox.Space : environment.Skybox;
        if (!_sun.IsFocused)
            _sun.Text = environment.SunIntensity.ToString("0.###", CultureInfo.InvariantCulture);
        if (!_ambient.IsFocused)
            _ambient.Text = environment.AmbientIntensity.ToString("0.###", CultureInfo.InvariantCulture);
        _syncing = false;
    }

    private void Commit()
    {
        if (_syncing)
            return;
        var document = _session.Scene.Document;
        document.Environment ??= new StageEnvironment();
        document.Environment.Skybox = string.IsNullOrWhiteSpace(_skybox.Text) ? null : _skybox.Text.Trim();
        if (float.TryParse(_sun.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var sun))
            document.Environment.SunIntensity = sun;
        if (float.TryParse(_ambient.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ambient))
            document.Environment.AmbientIntensity = ambient;
        FourDStudioCommands.ApplyEnvironment(document, _session.Scene.RenderSettings);
        _session.Scene.ReplaceDocument(document, _session.Scene.DocumentPath);
        _notice("Environment updated");
        Refresh();
    }

    private static TextBox Field(string id)
    {
        var box = new TextBox { MinWidth = 160 };
        AgentProperties.SetId(box, id);
        return box;
    }

    private static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, FontSize = 12 };
        GraphicalProfileBinding.Bind(label, TextBlock.ForegroundProperty, Profile.MutedResourceKey);
        return label;
    }
}
