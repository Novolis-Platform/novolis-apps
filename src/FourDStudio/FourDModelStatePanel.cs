using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Cad.Primitives;
using Novolis.Modeling;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace FourDStudio;

internal sealed class FourDModelStatePanel : UserControl
{
    private readonly FourDStudioSession _session;
    private readonly Action<string> _notice;
    private readonly StackPanel _rows;
    private readonly TextBlock _empty;

    public FourDModelStatePanel(FourDStudioSession session, Action<string> notice)
    {
        _session = session;
        _notice = notice;
        var title = new TextBlock { Text = "Model state", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        GraphicalProfileBinding.Bind(title, TextBlock.ForegroundProperty, Profile.TextResourceKey);
        _empty = new TextBlock { Text = "Select a linked model to open hatches or set lamp intensity.", TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12 };
        GraphicalProfileBinding.Bind(_empty, TextBlock.ForegroundProperty, Profile.MutedResourceKey);
        _rows = new StackPanel { Spacing = 4 };
        Content = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(8),
            Children = { title, _empty, _rows },
        };
        AgentProperties.SetId(this, "fourd.modelState");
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
        _rows.Children.Clear();
        var document = _session.Scene.Document;
        StageModel? model = null;
        if (document.SelectionId is Guid selected)
            model = document.FindModel(selected) ?? document.FindModelForNode(selected);
        if (model is null)
        {
            _empty.IsVisible = true;
            return;
        }

        _empty.IsVisible = false;
        var selectedId = document.SelectionId;
        var channels = FourDStudioCommands.DiscoverModelStates(model);
        if (selectedId is Guid partId && partId != model.GroupId && document.Find(partId) is { } part)
        {
            channels = channels
                .Where(channel => channel.EntityId == part.Id
                    || channel.Id.StartsWith(part.Name + "/", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        foreach (var channel in channels)
            _rows.Children.Add(Row(model, channel));
        if (_rows.Children.Count == 0)
        {
            _empty.Text = selectedId is Guid id && id != model.GroupId
                ? document.Find(id)?.Name + " has no hatch or lamp state."
                : model.Name + " has no hatch or lamp channels.";
            _empty.IsVisible = true;
        }
    }

    private Control Row(StageModel model, CadStateChannel channel)
    {
        var value = model.States is not null && model.States.TryGetValue(channel.Id, out var stored)
            ? stored
            : channel.Value;
        var box = new TextBox
        {
            Width = 72,
            Text = value.ToString("0.###", CultureInfo.InvariantCulture),
        };
        var set = new Button { Content = "Set", Padding = new Thickness(8, 2) };
        var key = new Button { Content = "Key", Padding = new Thickness(8, 2) };
        GraphicalProfileBinding.Bind(set, Button.BackgroundProperty, Profile.RaisedResourceKey);
        GraphicalProfileBinding.Bind(key, Button.BackgroundProperty, Profile.RaisedResourceKey);
        set.Click += (_, _) => Apply(model, channel.Id, box.Text, key: false);
        key.Click += (_, _) => Apply(model, channel.Id, box.Text, key: true);
        var name = new TextBlock
        {
            Text = channel.Id,
            VerticalAlignment = VerticalAlignment.Center,
            Width = 160,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        GraphicalProfileBinding.Bind(name, TextBlock.ForegroundProperty, Profile.TextResourceKey);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { name, box, set, key },
        };
    }

    private void Apply(StageModel model, string stateId, string? text, bool key)
    {
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            _notice("State value must be a number.");
            return;
        }

        try
        {
            _session.Execute(new Novolis.Agent.Core.AgentCommand
            {
                ActionId = FourDStudioSession.SetModelStateAction,
                NodeId = model.GroupId.ToString(),
                Distance = value,
            }.With("stateId", stateId).With("value", value));
            if (key)
            {
                _session.Execute(new Novolis.Agent.Core.AgentCommand
                {
                    ActionId = Novolis.Avalonia.Modeling.Session.SceneSessionActionIds.SetKeyframe,
                    NodeId = model.GroupId.ToString(),
                    Distance = value,
                }.With("channel", "state").With("stateId", stateId).With("time", _session.Scene.CurrentTime).With("value", value));
            }

            _notice(key ? $"Keyed {stateId}" : $"Set {stateId}");
        }
        catch (Exception exception)
        {
            _notice(exception.Message);
        }
    }
}
