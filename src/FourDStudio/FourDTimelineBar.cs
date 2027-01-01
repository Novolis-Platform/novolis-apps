using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Novolis.Agent.Core;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace FourDStudio;

internal sealed class FourDTimelineBar : UserControl
{
    private readonly FourDStudioSession _host;
    private readonly SceneSessionService _session;
    private readonly Action<string> _notice;
    private readonly Button _play;
    private readonly TextBox _time;
    private readonly TextBox _duration;
    private readonly Slider _scrub;
    private readonly TextBlock _tracks;
    private bool _syncing;
    private bool _playing;

    public FourDTimelineBar(FourDStudioSession host, Action togglePlay, Action<string> notice, Action? exportVideo = null)
    {
        _host = host;
        _session = host.Scene;
        _notice = notice;

        var start = ToolButton("|<", GoStart, "fourd.timeline.start");
        var previous = ToolButton("<", PreviousKey, "fourd.timeline.prev");
        _play = ToolButton("Play", togglePlay, "fourd.timeline.play");
        var next = ToolButton(">", NextKey, "fourd.timeline.next");
        var end = ToolButton(">|", GoEnd, "fourd.timeline.end");
        var key = ToolButton("Key", KeySelection, "fourd.timeline.key");
        var cut = ToolButton("Cut", AddCut, "fourd.timeline.cut");
        var export = ToolButton("Export Video", () => exportVideo?.Invoke(), "fourd.timeline.export");

        _time = Field("0.00", "fourd.timeline.time", 64);
        _duration = Field("6.00", "fourd.timeline.duration", 64);
        _time.LostFocus += (_, _) => CommitTime();
        _time.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                CommitTime();
        };
        _duration.LostFocus += (_, _) => CommitDuration();
        _duration.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                CommitDuration();
        };

        _scrub = new Slider
        {
            Minimum = 0,
            Maximum = 6,
            MinWidth = 280,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AgentProperties.SetId(_scrub, "fourd.timeline.scrub");
        _scrub.PropertyChanged += (_, e) =>
        {
            if (_syncing || e.Property != RangeBase.ValueProperty)
                return;
            Seek((float)_scrub.Value);
        };

        _tracks = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 12,
        };
        GraphicalProfileBinding.Bind(_tracks, TextBlock.ForegroundProperty, Profile.MutedResourceKey);
        AgentProperties.SetId(_tracks, "fourd.timeline.tracks");

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(8, 6),
            Children =
            {
                start, previous, _play, next, end,
                Label("Animation"), _time,
                _scrub,
                Label("Duration"), _duration,
                key,
                cut,
                export,
                _tracks,
            },
        };

        var border = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = row,
        };
        GraphicalProfileBinding.Bind(border, Border.BackgroundProperty, Profile.SurfaceResourceKey);
        GraphicalProfileBinding.Bind(border, Border.BorderBrushProperty, Profile.BorderResourceKey);
        Content = border;
        AgentProperties.SetId(this, "fourd.timeline");

        _session.DocumentChanged += Refresh;
        Refresh();
    }

    public void SetPlaying(bool playing)
    {
        _playing = playing;
        _play.Content = playing ? "Pause" : "Play";
        Refresh();
    }

    public void Refresh()
    {
        _syncing = true;
        var duration = WorkingDuration();
        _scrub.Maximum = Math.Max(duration, 0.01);
        _scrub.Value = Math.Clamp(_session.CurrentTime, 0, duration);
        if (!_time.IsFocused)
            _time.Text = _session.CurrentTime.ToString("0.00", CultureInfo.InvariantCulture);
        if (!_duration.IsFocused)
            _duration.Text = duration.ToString("0.00", CultureInfo.InvariantCulture);
        _tracks.Text = TrackSummary();
        _syncing = false;
    }

    private void AddCut()
    {
        Guid? cameraId = _session.Document.SelectionId is Guid selected && _session.Document.Find(selected) is CameraNode
            ? selected
            : _session.Document.ActiveCameraId;
        if (cameraId is not Guid id)
        {
            _notice("Select a camera to cut.");
            return;
        }

        var result = _host.Execute(new AgentCommand
        {
            ActionId = FourDStudioSession.AddShotAction,
            NodeId = id.ToString(),
            Distance = _session.CurrentTime,
        }.With("time", _session.CurrentTime).With("cameras", id.ToString()));
        _notice(result.Ok ? result.Message ?? "Cut added." : result.Message ?? "Cut failed.");
        Refresh();
    }

    private void KeySelection()
    {
        if (_session.Document.SelectionId is not Guid id || _session.Document.Find(id) is not { } selected)
        {
            _notice("Select a group or object to key.");
            return;
        }

        var model = _session.Document.FindModel(selected.Id) ?? _session.Document.FindModelForNode(selected.Id);
        var node = model is not null && _session.Document.Find(model.GroupId) is { } group ? group : selected;
        var time = _session.CurrentTime;
        var position = KeyChannel(node, "position", time, node.Transform.Position, rotation: false);
        var rotation = KeyChannel(node, "rotation", time, node.Transform.RotationDeg, rotation: true);
        var scale = _host.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.SetKeyframe,
            NodeId = node.Id.ToString(),
            Distance = time,
        }.With("channel", "scale").With("time", time).With("sx", node.Transform.Scale[0]).With("sy", node.Transform.Scale[1]).With("sz", node.Transform.Scale[2]));
        if (!position.Ok || !rotation.Ok || !scale.Ok)
        {
            _notice(!position.Ok ? position.Message ?? "Key failed." : !rotation.Ok ? rotation.Message ?? "Key failed." : scale.Message ?? "Key failed.");
            return;
        }

        if (node.FollowSplineId is not null)
        {
            var follow = _host.Execute(new AgentCommand
            {
                ActionId = SceneSessionActionIds.SetKeyframe,
                NodeId = node.Id.ToString(),
                Distance = node.FollowOffset,
            }.With("channel", "follow").With("time", time).With("value", node.FollowOffset));
            if (!follow.Ok)
            {
                _notice(follow.Message ?? "Follow key failed.");
                return;
            }
        }

        if (node is LightNode light)
        {
            var intensity = _host.Execute(new AgentCommand
            {
                ActionId = SceneSessionActionIds.SetKeyframe,
                NodeId = node.Id.ToString(),
                Distance = light.Intensity,
            }.With("channel", "intensity").With("time", time).With("value", light.Intensity));
            if (!intensity.Ok)
            {
                _notice(intensity.Message ?? "Intensity key failed.");
                return;
            }
        }

        if (model is not null)
        {
            var states = FourDStudioCommands.DiscoverModelStates(model);
            if (selected.Id != model.GroupId)
            {
                states = states
                    .Where(channel => channel.EntityId == selected.Id
                        || channel.Id.StartsWith(selected.Name + "/", StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            else if (model.States is { Count: > 0 })
            {
                states = states.Where(channel => model.States.ContainsKey(channel.Id)).ToList();
            }
            else
            {
                states = [];
            }

            foreach (var channel in states)
            {
                var value = model.States is not null && model.States.TryGetValue(channel.Id, out var stored)
                    ? stored
                    : channel.Value;
                var keyed = _host.Execute(new AgentCommand
                {
                    ActionId = SceneSessionActionIds.SetKeyframe,
                    NodeId = model.GroupId.ToString(),
                    Distance = value,
                }.With("channel", "state").With("stateId", channel.Id).With("time", time).With("value", value));
                if (!keyed.Ok)
                {
                    _notice(keyed.Message ?? "State key failed.");
                    return;
                }
            }
        }

        if (_session.Document.Duration < WorkingDuration())
            _session.Document.Duration = WorkingDuration();
        _notice($"Keyed {selected.Name} at {time:0.00}s");
        Refresh();
    }

    private AgentCommandResult KeyChannel(SceneNode node, string channel, float time, float[] values, bool rotation)
    {
        var command = new AgentCommand
        {
            ActionId = SceneSessionActionIds.SetKeyframe,
            NodeId = node.Id.ToString(),
            Distance = time,
        }.With("channel", channel).With("time", time);
        if (rotation)
        {
            command.Rx = values[0];
            command.Ry = values[1];
            command.Rz = values[2];
        }
        else
        {
            command.X = values[0];
            command.Y = values[1];
            command.Z = values[2];
        }

        return _host.Execute(command);
    }

    private void Seek(float time)
    {
        var duration = WorkingDuration();
        time = Math.Clamp(time, 0, duration);
        var result = _host.Execute(new AgentCommand
        {
            ActionId = FourDStudioSession.SetAnimationAction,
            Distance = time,
        }.With("time", time));
        if (!result.Ok)
            _notice(result.Message ?? "Could not set animation.");
        Refresh();
    }

    private void CommitTime()
    {
        if (!float.TryParse(_time.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var time))
        {
            Refresh();
            return;
        }

        Seek(time);
    }

    private void CommitDuration()
    {
        if (!float.TryParse(_duration.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var duration) || duration < 0)
        {
            Refresh();
            return;
        }

        _session.Document.Duration = duration;
        if (_session.CurrentTime > duration)
            Seek(duration);
        else
            Refresh();
        _notice($"Duration {duration:0.00}s");
    }

    private void GoStart() => Seek(0);

    private void GoEnd() => Seek(WorkingDuration());

    private void PreviousKey() => Seek(NeighborKey(-1));

    private void NextKey() => Seek(NeighborKey(1));

    private float NeighborKey(int direction)
    {
        var times = KeyTimes();
        if (times.Count == 0)
            return direction < 0 ? 0 : WorkingDuration();

        if (direction < 0)
        {
            for (var i = times.Count - 1; i >= 0; i--)
            {
                if (times[i] < _session.CurrentTime - 0.0001f)
                    return times[i];
            }

            return times[0];
        }

        foreach (var time in times)
        {
            if (time > _session.CurrentTime + 0.0001f)
                return time;
        }

        return times[^1];
    }

    private List<float> KeyTimes()
    {
        var tracks = _session.Document.Tracks;
        if (tracks is not { Count: > 0 })
            return [];

        IEnumerable<SceneTrack> selected = tracks;
        if (_session.Document.SelectionId is Guid id)
        {
            var owned = tracks.Where(track => track.NodeId == id).ToList();
            if (owned.Count > 0)
                selected = owned;
        }

        return selected
            .SelectMany(track => track.Keys)
            .Select(key => key.Time)
            .Distinct()
            .OrderBy(time => time)
            .ToList();
    }

    private string TrackSummary()
    {
        var tracks = _session.Document.Tracks;
        var shots = _session.Document.Program?.Shots.Count ?? 0;
        if (tracks is not { Count: > 0 })
            return shots == 0 ? "No keys" : $"{shots} shots";

        if (_session.Document.SelectionId is Guid id && _session.Document.Find(id) is { } node)
        {
            var owned = tracks.Where(track => track.NodeId == id).ToList();
            if (owned.Count == 0)
                return $"{node.Name}: no keys";
            return $"{node.Name}: " + string.Join(" · ", owned.Select(track =>
                $"{track.Channel} {string.Join(", ", track.Keys.OrderBy(key => key.Time).Select(key => key.Time.ToString("0.##", CultureInfo.InvariantCulture)))}"));
        }

        return $"{tracks.Count} tracks";
    }

    private float WorkingDuration()
    {
        var keyed = Math.Max(_session.Document.Duration, SceneTimeEvaluator.Duration(_session.Document));
        return keyed > 0 ? keyed : 6f;
    }

    private static Button ToolButton(string label, Action action, string id)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(8, 4),
            MinWidth = 36,
        };
        GraphicalProfileBinding.Bind(button, Button.BackgroundProperty, Profile.RaisedResourceKey);
        GraphicalProfileBinding.Bind(button, Button.ForegroundProperty, Profile.TextResourceKey);
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => action();
        return button;
    }

    private static TextBox Field(string text, string id, double width)
    {
        var box = new TextBox
        {
            Text = text,
            Width = width,
            VerticalAlignment = VerticalAlignment.Center,
        };
        GraphicalProfileBinding.Bind(box, TextBox.BackgroundProperty, Profile.RaisedResourceKey);
        GraphicalProfileBinding.Bind(box, TextBox.ForegroundProperty, Profile.TextResourceKey);
        AgentProperties.SetId(box, id);
        return box;
    }

    private static TextBlock Label(string text)
    {
        var label = new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        GraphicalProfileBinding.Bind(label, TextBlock.ForegroundProperty, Profile.MutedResourceKey);
        return label;
    }
}
