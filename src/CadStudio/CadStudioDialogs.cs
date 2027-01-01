using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.Cad.Commands;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.Cad.Session;
using Novolis.Avalonia.Cad.Ui;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Ship.Design;
using Novolis.Avalonia.Ship.Design.Services;
using Novolis.Avalonia.Ship.Design.Session;
using Novolis.Ship.Design;
using Novolis.Avalonia.Studio;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;

namespace CadStudio;

internal sealed class CadStudioDialogs
{
    private readonly MainWindow _w;
    public CadStudioDialogs(MainWindow window) => _w = window;

    public async Task<(string Engine, string Target)?> AskRenderAsync(string engine, string target)
    {
        (string Engine, string Target)? result = null;
        var dialog = new Window
        {
            Title = "Render",
            Width = 380,
            Height = 240,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var engineBox = new ComboBox
        {
            ItemsSource = new[] { "software", "silk", "cycles", "raylib", "scene", "cpu", "vulkan" },
            SelectedItem = engine,
            Margin = new Thickness(0, 0, 0, 8),
        };
        var targetBox = new ComboBox
        {
            ItemsSource = new[] { "selection", "document" },
            SelectedItem = target is "selection" or "document" ? target : "selection",
            Margin = new Thickness(0, 0, 0, 12),
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "Render", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        ok.Click += (_, _) =>
        {
            result = (engineBox.SelectedItem?.ToString() ?? "software", targetBox.SelectedItem?.ToString() ?? "selection");
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                targetBox,
                new TextBlock { Text = "Target", Margin = new Thickness(0, 0, 0, 4), Foreground = GraphicalProfile.TextBrush },
                engineBox,
                new TextBlock { Text = "Engine", Margin = new Thickness(0, 0, 0, 4), Foreground = GraphicalProfile.TextBrush },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(targetBox, Dock.Bottom);
        await dialog.ShowDialog(_w);
        return result;
    }

    public async Task<float?> AskNumberAsync(string title, float fallback)
    {
        float? result = null;
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var box = new TextBox
        {
            Text = fallback.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Margin = new Thickness(0, 0, 0, 12),
        };
        AgentProperties.SetId(box, "cad.studio.dialog.number");
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "OK", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        AgentProperties.SetId(ok, "cad.studio.dialog.ok");
        AgentProperties.SetId(cancel, "cad.studio.dialog.cancel");
        ok.Click += (_, _) =>
        {
            if (float.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                && parsed > 0f)
                result = parsed;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                box,
                new TextBlock
                {
                    Text = title,
                    Margin = new Thickness(0, 0, 0, 8),
                    Foreground = GraphicalProfile.TextBrush,
                },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(box, Dock.Bottom);
        await dialog.ShowDialog(_w);
        return result;
    }

    public async Task<string?> AskTextAsync(string title, string fallback)
    {
        string? result = null;
        var dialog = new Window
        {
            Title = title,
            Width = 380,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var box = new TextBox
        {
            Text = fallback,
            Margin = new Thickness(0, 0, 0, 12),
        };
        AgentProperties.SetId(box, "cad.studio.dialog.text");
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "OK", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        AgentProperties.SetId(ok, "cad.studio.dialog.ok");
        AgentProperties.SetId(cancel, "cad.studio.dialog.cancel");
        ok.Click += (_, _) =>
        {
            result = box.Text;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                box,
                new TextBlock
                {
                    Text = title,
                    Margin = new Thickness(0, 0, 0, 8),
                    Foreground = GraphicalProfile.TextBrush,
                },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(box, Dock.Bottom);
        await dialog.ShowDialog(_w);
        return result;
    }

    public async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_w._forceClose)
        {
            if (_w._scenePresenting)
                _w._sceneEditor.StopPresenting();
            _w._shipAttachment?.Dispose();
            _w._settings.Save();
            return;
        }

        e.Cancel = true;
        if (!await _w.ConfirmLeaveAsync(closing: true))
            return;
        _w._forceClose = true;
        _w.Close();
    }

    public async Task<bool> ConfirmLeaveAsync(bool closing = false)
    {
        if (_w._workspace == StudioWorkspace.Ship)
            return true;

        if (_w._doc.InWorkingSet)
        {
            var choice = await _w.AskChoiceAsync(
                "Isolation",
                "An isolation is open. Apply to model writes the isolated edits back. Leave isolation discards unapplied edits. These are CAD edits, not git operations.",
                "Apply to model",
                "Leave isolation",
                "Cancel");
            if (choice == 2)
                return false;
            if (choice == 0)
                _w.OnCommitWorkingSet();
            else
                _w.OnLeaveWorkingSet(confirm: false);
        }

        if (!_w._doc.IsDirty)
            return true;

        var save = await _w.AskChoiceAsync(
            closing ? "Save before closing?" : "Save changes?",
            "The document has unsaved changes.",
            "Save",
            "Discard",
            "Cancel");
        if (save == 2)
            return false;
        if (save == 0)
        {
            _w.OnSave();
            return !_w._doc.IsDirty;
        }

        return true;
    }

    public async Task<int> AskChoiceAsync(string title, string message, string primary, string secondary, string cancel)
    {
        var result = 2;
        var dialog = new Window
        {
            Title = title,
            Width = 460,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        Button Choice(string text, int value)
        {
            var button = new Button { Content = text, Padding = new Thickness(12, 4) };
            AgentProperties.SetId(button, value switch
            {
                0 => "cad.studio.dialog.primary",
                1 => "cad.studio.dialog.secondary",
                _ => "cad.studio.dialog.cancel",
            });
            button.Click += (_, _) =>
            {
                result = value;
                dialog.Close();
            };
            return button;
        }

        buttons.Children.Add(Choice(primary, 0));
        buttons.Children.Add(Choice(secondary, 1));
        buttons.Children.Add(Choice(cancel, 2));
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 16),
                    Foreground = GraphicalProfile.TextBrush,
                },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        await dialog.ShowDialog(_w);
        return result;
    }

}
