using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace CadStudio;

/// <summary>Modal editor for the persisted render engine and quality.</summary>
internal static class CadStudioRenderSettingsDialog
{
    public static async Task<bool> ShowAsync(Window owner, CadStudioRenderSettings settings)
    {
        var accepted = false;
        var form = new CadStudioRenderSettingsForm(settings);
        var dialog = new Window
        {
            Title = "Render settings",
            Width = 420,
            Height = 640,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = GraphicalProfile.BackgroundBrush,
        };
        AgentProperties.SetId(dialog, "cad.studio.render.settings");
        var ok = new Button { Content = "OK", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        AgentProperties.SetId(ok, "cad.studio.render.settings.ok");
        AgentProperties.SetId(cancel, "cad.studio.render.settings.cancel");
        ok.Click += (_, _) =>
        {
            form.WriteTo(settings);
            settings.Save();
            accepted = true;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { ok, cancel },
        };
        var layout = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { Content = form });
        dialog.Content = layout;
        await dialog.ShowDialog(owner);
        return accepted;
    }
}
