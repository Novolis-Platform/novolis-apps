using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Novolis.Avalonia.Cad.Session;
using Novolis.Cad.Primitives;

namespace CadStudio;

internal sealed class AssemblyPositions : Window
{
    public AssemblyPositions(CadSessionService session)
    {
        Title = "Assembly positions";
        Width = 490;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        Content = new ScrollViewer { Content = panel };
        var targets = new Dictionary<Guid, float>();
        var doc = session.Document.Document;
        foreach (var part in CadAssembly.Movable(doc))
        {
            var value = part.Position ?? 0;
            targets.Add(part.Id, value);
            var label = new TextBlock { Text = $"{part.Name}   {value:0.##}%" };
            var slider = new Slider { Minimum = 0, Maximum = 100, Value = value,
                SmallChange = 1, LargeChange = 10 };
            slider.ValueChanged += (_, e) =>
            {
                targets[part.Id] = (float)e.NewValue;
                label.Text = $"{part.Name}   {e.NewValue:0.##}%";
            };
            panel.Children.Add(label);
            panel.Children.Add(slider);
        }
        if (targets.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "This document has no movable assembly instances." });
            return;
        }
        var start = new Dictionary<Guid,float>(targets);
        var timeline = new Slider { Minimum = 0, Maximum = 100, Value = 100, SmallChange = 1, LargeChange = 10 };
        var time = new TextBlock { Text = "Travel from initial to target positions   100%" };
        timeline.ValueChanged += (_, e) => time.Text = $"Travel from initial to target positions   {e.NewValue:0.#}%";
        panel.Children.Add(time);
        panel.Children.Add(timeline);
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var apply = new Button { Content = "Apply positions" };
        var close = new Button { Content = "Close" };
        apply.Click += (_, _) =>
        {
            try
            {
                var next = CadAssembly.Interpolate(start, targets, (float)timeline.Value / 100);
                foreach (var (id, value) in next)
                {
                    var channel = CadStates.Discover(session.Document.Document)
                        .FirstOrDefault(item => item.Kind == CadStateKind.Position && item.EntityId == id);
                    if (channel is null)
                        continue;
                    var result = session.Execute(new CadCommandDto
                    {
                        ActionId = CadSessionActionIds.SetState,
                        Prompt = channel.Id,
                        Properties = new Dictionary<string, string>
                        {
                            ["value"] = value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                        },
                    });
                    if (!result.Ok)
                    {
                        status.Text = result.Message;
                        return;
                    }
                }

                status.Text = string.Join("   ", CadAssembly.Movable(session.Document.Document).Select(i => $"{i.Name} {i.Position:0.##}%"));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException)
            {
                status.Text = ex.Message;
            }
        };
        close.Click += (_, _) => Close();
        row.Children.Add(apply);
        row.Children.Add(close);
        panel.Children.Add(row);
        panel.Children.Add(status);
    }
}
