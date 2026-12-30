using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Render;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;

namespace CadStudio;

/// <summary>Rendering managers: cameras, look through, current-view capture, and save.</summary>
internal sealed class RenderingPage : UserControl
{
    private readonly SceneSessionService _scene;
    private readonly SceneEditorSurface _surface;
    private readonly CadStudioRenderSettings _settings;
    private readonly ListBox _cameras = new() { MinHeight = 120 };
    private readonly ComboBox _engine;
    private readonly ComboBox _preset;
    private Action<string>? _status;
    private Func<string, Task>? _preview;
    private Func<Task>? _saveAs;
    private Action? _renderCurrent;
    private Action? _openSettings;
    private bool _refreshing;

    public RenderingPage(SceneSessionService scene, SceneEditorSurface surface, CadStudioRenderSettings settings)
    {
        _scene = scene;
        _surface = surface;
        _settings = settings;
        _scene.DocumentChanged += RefreshLists;
        AgentProperties.SetId(_cameras, "cad.studio.rendering.cameras");

        _engine = EngineBox();
        _preset = PresetBox();
        var look = ActionButton("Look through", "cad.studio.rendering.camera.look", LookThrough);
        var addCamera = ActionButton("Add camera from view", "cad.studio.rendering.camera.add", AddCameraFromView);
        var settingsButton = ActionButton("Render settings…", "cad.studio.rendering.render.settings", OpenSettings);
        var render = ActionButton("Render current view", "cad.studio.rendering.render.current", RenderCurrentView);
        var save = ActionButton("Save current preview…", "cad.studio.rendering.render.save", () => _ = SaveCurrent());

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 6,
                Margin = new Thickness(6),
                Children =
                {
                    Title("Cameras"),
                    _cameras,
                    addCamera,
                    look,
                    Title("Render"),
                    Label("Engine"),
                    _engine,
                    Label("Quality preset"),
                    _preset,
                    settingsButton,
                    render,
                    save,
                },
            },
        };
        RefreshLists();
        RefreshSettings();
    }

    public void SetStatus(Action<string> status) => _status = status;

    public void SetPreview(Func<string, Task> preview) => _preview = preview;

    public void SetSaveAs(Func<Task> saveAs) => _saveAs = saveAs;

    public void SetRenderCurrent(Action renderCurrent) => _renderCurrent = renderCurrent;

    public void SetOpenSettings(Action openSettings) => _openSettings = openSettings;

    public void RefreshSettings()
    {
        _refreshing = true;
        _engine.SelectedItem = CadStudioRenderSettings.EngineLabel(_settings.Engine);
        _preset.SelectedItem = _settings.Preset;
        _refreshing = false;
    }

    public void EnsureDefaultCameras()
    {
        if (_scene.Document.Nodes.OfType<CameraNode>().Any())
        {
            RefreshLists();
            return;
        }

        var orbit = _surface.Viewport.Camera.Orbit;
        var yaw = orbit.Yaw;
        var pitch = orbit.Pitch;
        var distance = orbit.Distance;
        var target = orbit.Target;
        AddNamedCamera("Render", yaw, pitch, distance, target);
        AddNamedCamera("Front", 0f, 0f, distance, target);
        AddNamedCamera("Aft", MathF.PI, 0f, distance, target);
        AddNamedCamera("Iso", 0.72f, 0.55f, distance, target);
        orbit.Yaw = yaw;
        orbit.Pitch = pitch;
        orbit.Distance = distance;
        orbit.Target = target;
        _surface.Viewport.RequestPresent();
        RefreshLists();
        _status?.Invoke("Rendering cameras ready.");
    }

    public void RefreshLists()
    {
        _cameras.ItemsSource = _scene.Document.Nodes.OfType<CameraNode>()
            .Select(node => new NamedId(node.Id, string.IsNullOrWhiteSpace(node.Name) ? "Camera" : node.Name))
            .ToList();
    }

    public async Task<string> RenderCurrentViewTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (await SceneViewportExporter.ExportViewportPngAsync(_surface.Viewport, path)
            && File.Exists(path)
            && new FileInfo(path).Length > 32)
            return path;
        return "Rendering still failed.";
    }

    public void LookThroughSelected() => LookThrough();

    public void AddCameraFromCurrentView() => AddCameraFromView();

    public void RenderCurrent() => RenderCurrentView();

    private void RenderCurrentView()
    {
        if (_renderCurrent is not null)
        {
            _renderCurrent();
            return;
        }

        _ = RenderCurrentViewFallbackAsync();
    }

    private async Task RenderCurrentViewFallbackAsync()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "CAD Studio",
            "renders");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"render-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        var written = await RenderCurrentViewTo(path);
        if (File.Exists(path))
        {
            if (_preview is not null)
                await _preview(path);
            _status?.Invoke($"Rendered {path}");
        }
        else
            _status?.Invoke(written);
    }

    private void OpenSettings() => _openSettings?.Invoke();

    private ComboBox EngineBox()
    {
        var box = new ComboBox
        {
            ItemsSource = CadStudioRenderSettings.EngineLabels,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AgentProperties.SetId(box, "cad.studio.rendering.engine");
        box.SelectionChanged += (_, _) =>
        {
            if (_refreshing || box.SelectedItem is not string engine)
                return;
            _settings.Engine = CadStudioRenderSettings.NormalizeEngine(engine);
            _settings.Save();
            _status?.Invoke($"Render engine {_settings.Engine}.");
        };
        return box;
    }

    private ComboBox PresetBox()
    {
        var box = new ComboBox
        {
            ItemsSource = new[] { "preview", "interactive", "standard", "cinematic", "hero" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AgentProperties.SetId(box, "cad.studio.rendering.preset");
        box.SelectionChanged += (_, _) =>
        {
            if (_refreshing || box.SelectedItem is not string preset)
                return;
            _settings.ApplyPreset(preset);
            _settings.Save();
            _status?.Invoke($"Render preset {_settings.Preset}, {_settings.Width}×{_settings.Height}.");
        };
        return box;
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = GraphicalProfile.TextBrush,
    };

    private async Task SaveCurrent()
    {
        if (_saveAs is not null)
            await _saveAs();
    }

    private void AddCameraFromView()
    {
        var orbit = _surface.Viewport.Camera.Orbit;
        AddNamedCamera(
            $"Camera {_scene.Document.Nodes.OfType<CameraNode>().Count() + 1}",
            orbit.Yaw,
            orbit.Pitch,
            orbit.Distance,
            orbit.Target);
        RefreshLists();
        _status?.Invoke("Camera added from the current view.");
    }

    private void AddNamedCamera(string name, float yaw, float pitch, float distance, System.Numerics.Vector3 target)
    {
        var orbit = _surface.Viewport.Camera.Orbit;
        orbit.Yaw = yaw;
        orbit.Pitch = pitch;
        orbit.Distance = distance;
        orbit.Target = target;
        var added = _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.AddCamera,
            Name = name,
        });
        if (!added.Ok)
        {
            _status?.Invoke(added.Message);
            return;
        }

        var eye = orbit.BuildEyePosition();
        _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.MatchViewport,
            NodeId = added.NodeId ?? _scene.Document.SelectionId?.ToString(),
            X = eye.X,
            Y = eye.Y,
            Z = eye.Z,
            Rx = target.X,
            Ry = target.Y,
            Rz = target.Z,
            Distance = orbit.FieldOfViewDegrees,
        });
    }

    private void LookThrough()
    {
        if (_cameras.SelectedItem is not NamedId selected)
        {
            _status?.Invoke("Select a camera.");
            return;
        }

        var camera = _scene.Document.Nodes.OfType<CameraNode>().FirstOrDefault(node => node.Id == selected.Id);
        if (camera is null)
            return;
        _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetActiveCamera,
            NodeId = camera.Id.ToString(),
        });
        _surface.Viewport.RequestPresent();
        _status?.Invoke($"Looking through {camera.Name}.");
    }

    private static TextBlock Title(string text) => new()
    {
        Text = text,
        FontWeight = FontWeight.SemiBold,
        Foreground = GraphicalProfile.TextBrush,
    };

    private static Button ActionButton(string text, string id, Action action)
    {
        var button = new Button
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 4),
        };
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => action();
        return button;
    }

    private sealed record NamedId(Guid Id, string Name)
    {
        public override string ToString() => Name;
    }
}
