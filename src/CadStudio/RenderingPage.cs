using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;

namespace CadStudio;

/// <summary>Rendering view: cameras, current-view stills, and save.</summary>
internal sealed class RenderingPage : UserControl
{
    private readonly SceneSessionService _scene;
    private readonly SceneEditorSurface _surface;
    private readonly ListBox _cameras = new() { MinHeight = 120 };
    private Action<string>? _status;
    private Func<string, Task>? _preview;
    private Func<Task>? _saveAs;
    private Func<Task>? _cycles;
    private Func<string, Task>? _still;
    private Func<string, Task>? _movie;

    public RenderingPage(SceneSessionService scene, SceneEditorSurface surface)
    {
        _scene = scene;
        _surface = surface;
        _scene.DocumentChanged += RefreshLists;
        AgentProperties.SetId(_cameras, "cad.studio.rendering.cameras");

        var look = ActionButton("Look through", "cad.studio.rendering.camera.look", LookThrough);
        var addCamera = ActionButton("Add camera from view", "cad.studio.rendering.camera.add", AddCameraFromView);
        var render = ActionButton("Render current view", "cad.studio.rendering.render.current", RenderCurrentView);
        var save = ActionButton("Save current view…", "cad.studio.rendering.render.save", () => _ = SaveCurrent());
        var cycles = ActionButton("Cycles stills…", "cad.studio.rendering.render.cycles", () => _ = Cycles());
        var raylib = ActionButton("Raylib still…", "cad.studio.rendering.render.raylib", () => _ = Still("raylib"));
        var cpu = ActionButton("CPU path trace…", "cad.studio.rendering.render.cpu", () => _ = Still("cpu"));
        var vulkan = ActionButton("Vulkan path trace…", "cad.studio.rendering.render.vulkan", () => _ = Still("vulkan"));
        var orbit = ActionButton("Orbit movie…", "cad.studio.rendering.movie.orbit", () => _ = Movie("orbit"));
        var flyby = ActionButton("Flyby movie…", "cad.studio.rendering.movie.flyby", () => _ = Movie("flyby"));
        var walk = ActionButton("Walk movie…", "cad.studio.rendering.movie.walk", () => _ = Movie("walk"));
        var captain = ActionButton("Captain look…", "cad.studio.rendering.movie.captain", () => _ = Movie("captain"));

        var left = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(6),
            Children =
            {
                Title("Cameras"),
                _cameras,
                addCamera,
                look,
            },
        };
        var right = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(6),
            Children =
            {
                Title("Render"),
                render,
                save,
                cycles,
                raylib,
                cpu,
                vulkan,
                Title("Movies"),
                orbit,
                flyby,
                walk,
                captain,
                surface.Properties,
            },
        };

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*,300") };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(surface.Viewport, 1);
        Grid.SetColumn(right, 2);
        layout.Children.Add(left);
        layout.Children.Add(surface.Viewport);
        layout.Children.Add(right);
        Content = layout;
        RefreshLists();
        AttachedToVisualTree += (_, _) =>
        {
            _surface.Viewport.Fit();
            _surface.Viewport.RequestPresent();
        };
    }

    public void SetStatus(Action<string> status) => _status = status;

    public void SetPreview(Func<string, Task> preview) => _preview = preview;

    public void SetSaveAs(Func<Task> saveAs) => _saveAs = saveAs;

    public void SetCycles(Func<Task> cycles) => _cycles = cycles;

    public void SetStill(Func<string, Task> still) => _still = still;

    public void SetMovie(Func<string, Task> movie) => _movie = movie;

    public void EnsureDefaultCameras()
    {
        if (_scene.Document.Nodes.OfType<CameraNode>().Any())
        {
            RefreshLists();
            return;
        }

        var orbit = _surface.Viewport.Camera.Orbit;
        AddNamedCamera("Render", orbit.Yaw, orbit.Pitch, orbit.Distance, orbit.Target);
        AddNamedCamera("Front", 0f, 0f, orbit.Distance, orbit.Target);
        AddNamedCamera("Aft", MathF.PI, 0f, orbit.Distance, orbit.Target);
        AddNamedCamera("Iso", 0.72f, 0.55f, orbit.Distance, orbit.Target);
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

    private async void RenderCurrentView()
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

    private async Task SaveCurrent()
    {
        if (_saveAs is not null)
            await _saveAs();
    }

    private async Task Cycles()
    {
        if (_cycles is not null)
            await _cycles();
    }

    private async Task Still(string engine)
    {
        if (_still is not null)
            await _still(engine);
    }

    private async Task Movie(string move)
    {
        if (_movie is not null)
            await _movie(move);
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
