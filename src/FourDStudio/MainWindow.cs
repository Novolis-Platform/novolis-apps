using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;

namespace FourDStudio;

internal sealed class MainWindow : Window
{
    private readonly SceneSessionService _session;
    private readonly SceneEditorSurface _surface;
    private readonly TextBlock _status;
    private readonly DispatcherTimer _play;
    private float _time;
    private bool _playing;

    public MainWindow(SceneSessionService session)
    {
        _session = session;
        Title = FourDStudioProductInfo.ApplicationName;
        Width = 1600;
        Height = 960;
        MinWidth = 1100;
        MinHeight = 640;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        GraphicalProfileBinding.Bind(this, ForegroundProperty, GraphicalProfile.TextResourceKey);

        _surface = new SceneEditorSurface(session, composeDefaultLayout: false);
        _status = new TextBlock { Margin = new Thickness(10, 4), Text = "Scene ready" };
        _play = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _play.Tick += (_, _) => Advance();

        Content = BuildLayout();
        session.DocumentChanged += RefreshTitle;
        RefreshTitle();
        Opened += (_, _) => _surface.StartPresenting();
        Closed += (_, _) =>
        {
            _play.Stop();
            _surface.StopPresenting();
        };
    }

    private Control BuildLayout()
    {
        var commands = new WrapPanel { Margin = new Thickness(8, 6), ItemSpacing = 6 };
        commands.Children.Add(CommandButton("Open scene", () => _ = OpenSceneAsync()));
        commands.Children.Add(CommandButton("Save scene", () => _ = SaveSceneAsync()));
        commands.Children.Add(CommandButton("Link CAD", () => _ = LinkCadAsync()));
        commands.Children.Add(CommandButton("Refresh CAD", RefreshCad));
        commands.Children.Add(CommandButton("Bind cabin white", BindCabinWhite));
        commands.Children.Add(CommandButton("Play", TogglePlay));

        var right = new ScrollViewer
        {
            Width = 300,
            Content = new StackPanel
            {
                Children = { _surface.MeshAttributes, _surface.ModifierStack, _surface.Properties },
            },
        };
        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("260,*,300") };
        Grid.SetColumn(_surface.ObjectManager, 0);
        Grid.SetColumn(_surface.Viewport, 1);
        Grid.SetColumn(right, 2);
        center.Children.Add(_surface.ObjectManager);
        center.Children.Add(_surface.Viewport);
        center.Children.Add(right);

        return new DockPanel
        {
            Children =
            {
                new Border { Child = commands, [DockPanel.DockProperty] = Dock.Top },
                _status,
                center,
            },
        };
    }

    private static Button CommandButton(string label, Action action)
    {
        var button = new Button { Content = label };
        button.Click += (_, _) => action();
        return button;
    }

    private async Task OpenSceneAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Novolis scene") { Patterns = ["*.nov3djson"] }],
        });
        var file = files.FirstOrDefault();
        if (file is null)
            return;
        var path = file.Path.LocalPath;
        _session.ReplaceDocument(SceneSerializer.Load(path), path);
        _status.Text = "Opened " + Path.GetFileName(path);
    }

    private async Task SaveSceneAsync()
    {
        var path = _session.DocumentPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "scene.nov3djson",
                FileTypeChoices = [new FilePickerFileType("Novolis scene") { Patterns = ["*.nov3djson"] }],
            });
            if (file is null)
                return;
            path = file.Path.LocalPath;
        }

        SceneSerializer.Save(_session.Document, path);
        _session.ReplaceDocument(_session.Document, path);
        _status.Text = "Saved " + Path.GetFileName(path);
    }

    private async Task LinkCadAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("CAD document") { Patterns = ["*.cadjson"] }],
        });
        var file = files.FirstOrDefault();
        if (file is null)
            return;
        try
        {
            var linked = FourDStudioCommands.LinkCad(_session.Document, file.Path.LocalPath);
            _session.ReplaceDocument(linked, _session.DocumentPath);
            _status.Text = "Linked " + Path.GetFileName(file.Path.LocalPath);
        }
        catch (Exception exception)
        {
            _status.Text = exception.Message;
        }
    }

    private void RefreshCad()
    {
        try
        {
            var refreshed = FourDStudioCommands.RefreshCad(_session.Document);
            _session.ReplaceDocument(refreshed, _session.DocumentPath);
            _status.Text = "CAD link refreshed";
        }
        catch (Exception exception)
        {
            _status.Text = exception.Message;
        }
    }

    private void BindCabinWhite()
    {
        var mesh = _session.Document.SelectionId is Guid id
            ? _session.Document.Find(id) as MeshNode
            : _session.Document.Nodes.OfType<MeshNode>().FirstOrDefault();
        if (mesh is null)
        {
            _status.Text = "Select a mesh to bind a look.";
            return;
        }

        FourDStudioCommands.BindLook(_session.Document, mesh.Id, "cad.coating.cabin-white");
        _session.ReplaceDocument(_session.Document, _session.DocumentPath);
        _status.Text = "Bound cad.coating.cabin-white";
    }

    private void TogglePlay()
    {
        _playing = !_playing;
        if (_playing)
            _play.Start();
        else
            _play.Stop();
        _status.Text = _playing ? "Playing" : "Paused";
    }

    private void Advance()
    {
        var duration = Math.Max(_session.Document.Duration, SceneTimeEvaluator.Duration(_session.Document));
        if (duration <= 0)
            return;
        _time += 0.033f;
        if (_time > duration)
            _time = 0;
        SceneTimeEvaluator.Evaluate(_session.Document, _time);
        _session.ReplaceDocument(_session.Document, _session.DocumentPath);
        _status.Text = $"t = {_time:0.00}s";
    }

    private void RefreshTitle()
    {
        var path = _session.DocumentPath;
        Title = string.IsNullOrWhiteSpace(path)
            ? FourDStudioProductInfo.ApplicationName
            : $"{FourDStudioProductInfo.ApplicationName} · {Path.GetFileName(path)}";
    }
}
