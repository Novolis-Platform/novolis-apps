using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;

namespace CadStudio;

/// <summary>Shared Studio chrome widgets.</summary>
internal static class CadStudioUi
{
    public static MenuItem MenuCmd(string header, Action action, string agentId, KeyGesture? gesture = null)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture };
        AgentProperties.SetId(item, agentId);
        item.Click += (_, _) => action();
        return item;
    }

    public static Button CompactBtn(string text, Action action, string agentId, string? tip = null)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(8, 3),
            Margin = new Thickness(0, 0, 4, 0),
        };
        AgentProperties.SetId(button, agentId, AgentRoleNames.Button);
        if (!string.IsNullOrWhiteSpace(tip))
            ToolTip.SetTip(button, tip);
        button.Click += (_, _) => action();
        return button;
    }

    public static Button IconBtn(string icon, Action action, string agentId, string tip)
    {
        var button = new Button
        {
            Content = StudioIcons.Create(icon),
            Padding = new Thickness(6, 4),
            Margin = new Thickness(0, 0, 4, 0),
        };
        AgentProperties.SetId(button, agentId, AgentRoleNames.Button);
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => action();
        return button;
    }

    public static Control Sep() => new Border
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(4, 0),
        Background = GraphicalProfile.BorderBrush,
        Opacity = 0.7,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static void StyleMode(Button button, bool on)
    {
        button.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        button.Background = on ? GraphicalProfile.AccentFillBrush : GraphicalProfile.RaisedBrush;
        button.Foreground = on ? GraphicalProfile.OnAccentFillBrush : GraphicalProfile.TextBrush;
        StudioIcons.Tint(button.Content as Control, button.Foreground);
    }
}
