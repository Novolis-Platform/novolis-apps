using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace CadStudio;

/// <summary>Engine and quality fields for Raylib, Cycles, and path-traced stills.</summary>
internal sealed class CadStudioRenderSettingsForm : StackPanel
{
    readonly ComboBox _engine;
    readonly ComboBox _preset;
    readonly TextBox _width;
    readonly TextBox _height;
    readonly TextBox _samples;
    readonly TextBox _bounces;
    readonly TextBox _noise;
    readonly ComboBox _device;
    readonly CheckBox _denoise;
    readonly TextBox _pathSamples;
    readonly Control _cyclesBlock;
    readonly Control _pathBlock;
    bool _applying;

    public CadStudioRenderSettingsForm(CadStudioRenderSettings settings)
    {
        Spacing = 6;
        _engine = Combo("cad.studio.render.engine", CadStudioRenderSettings.EngineLabels, CadStudioRenderSettings.EngineLabel(settings.Engine));
        _preset = Combo("cad.studio.render.preset", ["preview", "interactive", "standard", "cinematic", "hero"], settings.Preset);
        _width = Field("cad.studio.render.width", settings.Width.ToString());
        _height = Field("cad.studio.render.height", settings.Height.ToString());
        _samples = Field("cad.studio.render.samples", settings.Samples.ToString());
        _bounces = Field("cad.studio.render.bounces", settings.Bounces.ToString());
        _noise = Field("cad.studio.render.noise", settings.NoiseThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _device = Combo("cad.studio.render.device", ["auto", "cpu", "optix", "hybrid"], settings.Device);
        _denoise = new CheckBox
        {
            Content = "GPU denoise",
            IsChecked = settings.GpuDenoise,
            Foreground = GraphicalProfile.TextBrush,
        };
        AgentProperties.SetId(_denoise, "cad.studio.render.denoise");
        _pathSamples = Field("cad.studio.render.pathSamples", settings.PathTraceSamples.ToString());

        _cyclesBlock = Block(
            Label("Samples"),
            _samples,
            Label("Bounces"),
            _bounces,
            Label("Noise threshold"),
            _noise,
            Label("Device"),
            _device,
            _denoise);
        _pathBlock = Block(
            Label("Path-trace samples"),
            _pathSamples);

        Children.Add(Label("Engine"));
        Children.Add(_engine);
        Children.Add(Label("Quality preset"));
        Children.Add(_preset);
        Children.Add(Label("Width"));
        Children.Add(_width);
        Children.Add(Label("Height"));
        Children.Add(_height);
        Children.Add(_cyclesBlock);
        Children.Add(_pathBlock);

        _engine.SelectionChanged += (_, _) => RefreshEngine();
        _preset.SelectionChanged += (_, _) => ApplySelectedPreset();
        RefreshEngine();
    }

    public void WriteTo(CadStudioRenderSettings settings)
    {
        settings.Engine = CadStudioRenderSettings.NormalizeEngine(Selected(_engine, "Raylib"));
        settings.Preset = Selected(_preset, "hero");
        settings.Device = Selected(_device, "auto");
        settings.GpuDenoise = _denoise.IsChecked == true;
        ReadSize(settings);
        ReadQuality(settings);
        settings.Normalize();
    }

    void ReadSize(CadStudioRenderSettings settings)
    {
        settings.Width = ParseInt(_width.Text, settings.Width);
        settings.Height = ParseInt(_height.Text, settings.Height);
    }

    void ReadQuality(CadStudioRenderSettings settings)
    {
        settings.Samples = ParseInt(_samples.Text, settings.Samples);
        settings.Bounces = ParseInt(_bounces.Text, settings.Bounces);
        settings.NoiseThreshold = ParseDouble(_noise.Text, settings.NoiseThreshold);
        settings.PathTraceSamples = ParseInt(_pathSamples.Text, settings.PathTraceSamples);
    }

    void ApplySelectedPreset()
    {
        if (_applying)
            return;
        var preset = Selected(_preset, "hero");
        var options = CadStudioRenderSettings.ParsePreset(preset);
        var mapped = Novolis.Cad.Rendering.RenderOptions.For(options);
        _applying = true;
        _width.Text = mapped.Width.ToString();
        _height.Text = mapped.Height.ToString();
        _samples.Text = mapped.Samples.ToString();
        _bounces.Text = mapped.Bounces.ToString();
        _noise.Text = mapped.NoiseThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _denoise.IsChecked = mapped.GpuDenoise;
        _pathSamples.Text = CadStudioRenderSettings.PathTraceSamplesFor(options).ToString();
        _applying = false;
    }

    void RefreshEngine()
    {
        var engine = CadStudioRenderSettings.NormalizeEngine(Selected(_engine, "Raylib"));
        _cyclesBlock.IsVisible = engine == "cycles";
        _pathBlock.IsVisible = CadStudioRenderSettings.IsPathTrace(engine);
    }

    static StackPanel Block(params Control[] children)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var child in children)
            panel.Children.Add(child);
        return panel;
    }

    static TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = GraphicalProfile.TextBrush,
    };

    static ComboBox Combo(string id, string[] items, string selected)
    {
        var box = new ComboBox
        {
            ItemsSource = items,
            SelectedItem = items.Contains(selected) ? selected : items[0],
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AgentProperties.SetId(box, id);
        return box;
    }

    static TextBox Field(string id, string text)
    {
        var box = new TextBox { Text = text };
        AgentProperties.SetId(box, id);
        return box;
    }

    static string Selected(ComboBox box, string fallback) =>
        box.SelectedItem?.ToString() ?? fallback;

    static int ParseInt(string? text, int fallback) =>
        int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    static double ParseDouble(string? text, double fallback) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;
}
