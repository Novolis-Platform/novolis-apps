using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;

namespace CadStudio;

/// <summary>Stage managers: cameras, walkthrough keys, lighting, and current-view render.</summary>
internal sealed class StagePage : UserControl
{
    private readonly SceneSessionService _scene;
    private readonly SceneEditorSurface _surface;
    private readonly ListBox _cameras = new() { MinHeight = 72 };
    private readonly ListBox _lights = new() { MinHeight = 72 };
    private readonly ListBox _path = new() { MinHeight = 72 };
    private readonly List<WalkKey> _keys = [];
    private readonly DispatcherTimer _play = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private float _playT;
    private Action<string>? _status;

    public StagePage(SceneSessionService scene, SceneEditorSurface surface)
    {
        _scene = scene;
        _surface = surface;
        _play.Tick += (_, _) => AdvancePath();
        _scene.DocumentChanged += RefreshLists;

        var addCamera = ActionButton("Add camera from view", "cad.studio.stage.camera.add", AddCameraFromView);
        var look = ActionButton("Look through", "cad.studio.stage.camera.look", LookThrough);
        var addKey = ActionButton("Add path key", "cad.studio.stage.path.add", AddPathKey);
        var play = ActionButton("Preview path", "cad.studio.stage.path.play", TogglePath);
        var studioLights = ActionButton("Studio lights", "cad.studio.stage.lights.studio", EnsureLights);
        var addLight = ActionButton("Add light", "cad.studio.stage.lights.add", AddLight);
        var render = ActionButton("Render current view", "cad.studio.stage.render.current", RenderCurrentView);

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
                Title("Walkthrough"),
                _path,
                addKey,
                play,
            },
        };

        var right = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(6),
            Children =
            {
                Title("Lighting"),
                _lights,
                studioLights,
                addLight,
                Title("Render"),
                render,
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
    }

    public void SetStatus(Action<string> status) => _status = status;

    public void RefreshLists()
    {
        _cameras.ItemsSource = _scene.Document.Nodes.OfType<CameraNode>()
            .Select(node => new NamedId(node.Id, string.IsNullOrWhiteSpace(node.Name) ? "Camera" : node.Name))
            .ToList();
        _lights.ItemsSource = _scene.Document.Nodes.OfType<LightNode>()
            .Select(node => new NamedId(node.Id, $"{node.Name}  {node.Intensity:0.##}"))
            .ToList();
        _path.ItemsSource = _keys.Select((key, index) => $"Key {index + 1}").ToList();
    }

    public string RenderCurrentViewTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (CadViewportExporter.TryExportPlanPng(_surface.Viewport, path) && File.Exists(path) && new FileInfo(path).Length > 32)
            return path;

        var result = _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SaveRenderPng,
            Path = path,
        });
        return result.Ok ? path : result.Message;
    }

    private void AddCameraFromView()
    {
        var added = _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.AddCamera,
            Name = $"Camera {_scene.Document.Nodes.OfType<CameraNode>().Count() + 1}",
        });
        if (!added.Ok)
        {
            _status?.Invoke(added.Message);
            return;
        }

        var eye = _surface.Viewport.Camera.Orbit.BuildEyePosition();
        var target = _surface.Viewport.Camera.Orbit.Target;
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
            Distance = _surface.Viewport.Camera.Orbit.FieldOfViewDegrees,
        });
        RefreshLists();
        _status?.Invoke("Camera added from the current view.");
    }

    private void LookThrough()
    {
        if (_cameras.SelectedItem is not NamedId camera)
        {
            _status?.Invoke("Select a camera.");
            return;
        }

        _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetActiveCamera,
            NodeId = camera.Id.ToString(),
        });
        _surface.Viewport.RequestPresent();
        _status?.Invoke($"Looking through {camera.Name}.");
    }

    private void AddPathKey()
    {
        var orbit = _surface.Viewport.Camera.Orbit;
        _keys.Add(new WalkKey(orbit.Yaw, orbit.Pitch, orbit.Distance, orbit.Target));
        RefreshLists();
        _status?.Invoke($"Walkthrough key {_keys.Count}.");
    }

    private void TogglePath()
    {
        if (_keys.Count < 2)
        {
            _status?.Invoke("Add at least two path keys.");
            return;
        }

        if (_play.IsEnabled)
        {
            _play.Stop();
            _status?.Invoke("Walkthrough stopped.");
            return;
        }

        _playT = 0f;
        _play.Start();
        _status?.Invoke("Walkthrough preview.");
    }

    private void AdvancePath()
    {
        if (_keys.Count < 2)
        {
            _play.Stop();
            return;
        }

        _playT += 0.012f;
        if (_playT >= _keys.Count - 1)
        {
            _play.Stop();
            ApplyKey(_keys[^1]);
            return;
        }

        var index = (int)_playT;
        var t = _playT - index;
        var a = _keys[index];
        var b = _keys[index + 1];
        ApplyKey(new WalkKey(
            a.Yaw + (b.Yaw - a.Yaw) * t,
            a.Pitch + (b.Pitch - a.Pitch) * t,
            a.Distance + (b.Distance - a.Distance) * t,
            System.Numerics.Vector3.Lerp(a.Target, b.Target, t)));
    }

    private void ApplyKey(WalkKey key)
    {
        var orbit = _surface.Viewport.Camera.Orbit;
        orbit.Yaw = key.Yaw;
        orbit.Pitch = key.Pitch;
        orbit.Distance = key.Distance;
        orbit.Target = key.Target;
        _surface.Viewport.RequestPresent();
    }

    private void EnsureLights()
    {
        _scene.Execute(new Novolis.Agent.Core.AgentCommand { ActionId = SceneSessionActionIds.EnsureStudioLights });
        RefreshLists();
        _status?.Invoke("Studio lights ready.");
    }

    private void AddLight()
    {
        _scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.AddLight,
            LightKind = "omni",
            Name = "Light",
        });
        RefreshLists();
        _status?.Invoke("Light added.");
    }

    private void RenderCurrentView()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "CAD Studio",
            "renders");
        var path = Path.Combine(folder, $"stage-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        var written = RenderCurrentViewTo(path);
        _status?.Invoke(File.Exists(path) ? $"Rendered {path}" : written);
    }

    private static TextBlock Title(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Opacity = 0.8,
    };

    private static Button ActionButton(string label, string id, Action action)
    {
        var button = new Button
        {
            Content = label,
            FontSize = 11,
            MinHeight = 24,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = GraphicalProfile.SurfaceBrush,
        };
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => action();
        return button;
    }

    private sealed record NamedId(Guid Id, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly record struct WalkKey(float Yaw, float Pitch, float Distance, System.Numerics.Vector3 Target);
}
