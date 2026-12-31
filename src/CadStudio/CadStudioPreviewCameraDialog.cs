using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace CadStudio;

internal static class CadStudioPreviewCameraDialog
{
    public static async Task ShowAsync(MainWindow host)
    {
        var settings = host._render.Settings;
        var fov = new NumericUpDown
        {
            Minimum = 20,
            Maximum = 100,
            Value = (decimal)settings.CameraFov,
            Increment = 1,
        };
        var eye = new NumericUpDown
        {
            Minimum = 0.8m,
            Maximum = 3.0m,
            Value = (decimal)settings.EyeHeight,
            Increment = 0.05m,
        };
        AgentProperties.SetId(fov, "cad.studio.camera.fov");
        AgentProperties.SetId(eye, "cad.studio.camera.eyeHeight");
        var ok = new Button { Content = "Apply", MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", MinWidth = 80 };
        var window = new Window
        {
            Title = "Preview camera",
            Width = 360,
            Height = 220,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "Field of view (degrees)", Foreground = GraphicalProfile.TextBrush },
                    fov,
                    new TextBlock { Text = "Walkabout eye height (m)", Foreground = GraphicalProfile.TextBrush },
                    eye,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        Children = { ok, cancel },
                    },
                },
            },
        };
        GraphicalProfileBinding.Bind(window, Window.BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        var applied = false;
        ok.Click += (_, _) =>
        {
            applied = true;
            window.Close();
        };
        cancel.Click += (_, _) => window.Close();
        await window.ShowDialog(host);
        if (!applied)
            return;
        settings.CameraFov = (float)(fov.Value ?? 50);
        settings.EyeHeight = (float)(eye.Value ?? 1.8m);
        settings.Save();
        host.ApplyPreviewCameraSettings();
        host._feedback.Flash($"Preview camera · FOV {settings.CameraFov:0}° · eye {settings.EyeHeight:0.00} m");
    }
}
