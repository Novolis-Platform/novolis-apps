using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Novolis.Agent.Core;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace FourDStudio;

/// <summary>Scene program: cuts, multicam layouts, and camera rails.</summary>
internal sealed class FourDScenePanel : UserControl
{
    private readonly FourDStudioSession _session;
    private readonly Action<string> _notice;
    private readonly StackPanel _cameras;
    private readonly StackPanel _shots;
    private readonly Dictionary<Guid, CheckBox> _checks = [];

    public FourDScenePanel(FourDStudioSession session, Action<string> notice)
    {
        _session = session;
        _notice = notice;
        var title = new TextBlock { Text = "Scene", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        GraphicalProfileBinding.Bind(title, TextBlock.ForegroundProperty, Profile.TextResourceKey);
        var hint = new TextBlock
        {
            Text = "The stage expresses the scene. Cuts jump cameras. Two or three cameras stack; four become 2×2. A rail camera keeps moving when you cut away.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            FontSize = 12,
        };
        GraphicalProfileBinding.Bind(hint, TextBlock.ForegroundProperty, Profile.MutedResourceKey);
        _cameras = new StackPanel { Spacing = 2 };
        _shots = new StackPanel { Spacing = 2 };
        var look = ToolButton("Look", LookThrough, "fourd.scene.look");
        var cut = ToolButton("Cut", AddCut, "fourd.scene.cut");
        var multicam = ToolButton("Multicam", AddMulticam, "fourd.scene.multicam");
        var rail = ToolButton("Rail", PutOnRail, "fourd.scene.rail");
        Content = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(8),
            Children =
            {
                title,
                hint,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { look, cut, multicam, rail } },
                new TextBlock { Text = "Cameras", FontWeight = Avalonia.Media.FontWeight.SemiBold },
                _cameras,
                new TextBlock { Text = "Time Segments", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) },
                _shots,
            },
        };
        AgentProperties.SetId(this, "fourd.scene");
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
        var selected = _checks.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToHashSet();
        _cameras.Children.Clear();
        _checks.Clear();
        foreach (var camera in _session.Scene.Document.Nodes.OfType<CameraNode>())
        {
            var box = new CheckBox
            {
                Content = string.IsNullOrWhiteSpace(camera.Name) ? "Camera" : camera.Name,
                IsChecked = selected.Contains(camera.Id) || camera.Id == _session.Scene.Document.SelectionId,
            };
            AgentProperties.SetId(box, "fourd.scene.camera." + camera.Id.ToString("N"));
            _checks[camera.Id] = box;
            _cameras.Children.Add(box);
        }

        _shots.Children.Clear();
        var shots = _session.Scene.Document.Program?.Shots ?? [];
        if (shots.Count == 0)
        {
            var empty = new TextBlock { Text = "No time segments yet. Export uses the active camera.", FontSize = 12 };
            GraphicalProfileBinding.Bind(empty, TextBlock.ForegroundProperty, Profile.MutedResourceKey);
            _shots.Children.Add(empty);
            return;
        }

        foreach (var shot in shots.OrderBy(item => item.Time))
        {
            var names = shot.CameraIds
                .Select(id => _session.Scene.Document.Find(id)?.Name ?? "Camera")
                .ToList();
            var layout = string.IsNullOrWhiteSpace(shot.Layout) ? StageProgramResolver.LayoutFor(shot.CameraIds.Count) : shot.Layout;
            var line = new TextBlock
            {
                Text = $"{shot.Time:0.00}s  {layout}  {string.Join(" + ", names)}",
                FontSize = 12,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            };
            GraphicalProfileBinding.Bind(line, TextBlock.ForegroundProperty, Profile.TextResourceKey);
            _shots.Children.Add(line);
        }
    }

    private void LookThrough()
    {
        var cameraId = CheckedOrActive().FirstOrDefault();
        if (cameraId == Guid.Empty)
        {
            _notice("Select a camera to look through.");
            return;
        }

        var result = _session.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.SetActiveCamera,
            NodeId = cameraId.ToString(),
        });
        _notice(result.Ok ? "Looking through " + (_session.Scene.Document.Find(cameraId)?.Name ?? "camera") + "." : result.Message ?? "Look through failed.");
    }

    private void AddCut()
    {
        var ids = CheckedOrActive();
        if (ids.Count == 0)
        {
            _notice("Select a camera to cut.");
            return;
        }

        ExecuteShot([ids[0]]);
    }

    private void AddMulticam()
    {
        var ids = CheckedOrActive();
        if (ids.Count < 2)
        {
            _notice("Check two to four cameras for multicam.");
            return;
        }

        ExecuteShot(ids.Take(4).ToList());
    }

    private void PutOnRail()
    {
        var cameraId = CheckedOrActive().FirstOrDefault();
        if (cameraId == Guid.Empty && _session.Scene.Document.SelectionId is Guid selected)
            cameraId = selected;
        if (cameraId == Guid.Empty)
        {
            _notice("Select a camera to put on a rail.");
            return;
        }

        var result = _session.Execute(new AgentCommand
        {
            ActionId = FourDStudioSession.AddRailAction,
            NodeId = cameraId.ToString(),
            TargetId = _session.Scene.Document.SelectionId?.ToString(),
        });
        _notice(result.Ok ? result.Message ?? "Camera is on the rail." : result.Message ?? "Rail failed.");
        Refresh();
    }

    private void ExecuteShot(IReadOnlyList<Guid> cameraIds)
    {
        var result = _session.Execute(new AgentCommand
        {
            ActionId = FourDStudioSession.AddShotAction,
            Distance = _session.Scene.CurrentTime,
        }.With("time", _session.Scene.CurrentTime).With("cameras", string.Join(",", cameraIds)));
        _notice(result.Ok ? result.Message ?? "Shot added." : result.Message ?? "Shot failed.");
        Refresh();
    }

    private List<Guid> CheckedOrActive()
    {
        var ids = _checks.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToList();
        if (ids.Count > 0)
            return ids;
        if (_session.Scene.Document.SelectionId is Guid selected && _session.Scene.Document.Find(selected) is CameraNode)
            return [selected];
        if (_session.Scene.Document.ActiveCameraId is Guid active)
            return [active];
        return [];
    }

    private static Button ToolButton(string label, Action click, string id)
    {
        var button = new Button { Content = label, Padding = new Thickness(8, 2) };
        GraphicalProfileBinding.Bind(button, Button.BackgroundProperty, Profile.RaisedResourceKey);
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => click();
        return button;
    }
}
