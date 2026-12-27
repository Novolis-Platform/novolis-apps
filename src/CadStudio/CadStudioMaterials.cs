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

internal sealed class CadStudioMaterials
{
    private readonly MainWindow _w;
    public CadStudioMaterials(MainWindow window) => _w = window;

    public void AssignMaterial(string name)
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetMaterial,
            Kind = name,
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus($"Material {name}.");
    }

    public void Paint(string coating)
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Paint,
            Kind = coating,
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus($"Paint {coating}.");
    }

    public void ReportLooks()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Looks });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(result.Message);
    }

    public async Task OnMaterialLibraryAsync()
    {
        var listed = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.ListMaterials });
        var names = listed.Paths ?? [];
        string? chosen = null;
        var dialog = new Window
        {
            Title = "Material library",
            Width = 420,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var list = new ListBox
        {
            Margin = new Thickness(0, 0, 0, 12),
        };
        foreach (var name in names)
        {
            list.Items.Add(new ListBoxItem
            {
                Tag = name,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new CadMaterialSphere
                        {
                            Width = 36,
                            Height = 36,
                            Material = CadMaterialSphere.Resolve(_w._doc.Document, name),
                        },
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            });
        }
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "Assign", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        ok.Click += (_, _) =>
        {
            chosen = list.SelectedItem is ListBoxItem { Tag: string tagged }
                ? tagged
                : list.SelectedItem?.ToString();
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
                list,
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        await dialog.ShowDialog(_w);
        if (!string.IsNullOrWhiteSpace(chosen))
            _w.AssignMaterial(chosen);
    }

}
