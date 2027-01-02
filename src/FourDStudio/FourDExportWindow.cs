using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace FourDStudio;

/// <summary>Chooses draft or final video size, then shows export progress.</summary>
internal sealed class FourDExportWindow : Window
{
    readonly FourDStudioSession _host;
    readonly string _path;
    readonly int _fps;
    readonly Action<string> _notice;
    readonly FourDPublicationBackend _backend;
    readonly ComboBox _preset;
    readonly ProgressBar _progress;
    readonly TextBlock _status;
    readonly Button _start;
    readonly Button _cancel;
    CancellationTokenSource? _run;
    bool _busy;

    public FourDExportWindow(
        FourDStudioSession host,
        string path,
        int fps,
        Action<string> notice,
        FourDPublicationBackend backend = FourDPublicationBackend.Cycles)
    {
        _host = host;
        _path = path;
        _fps = fps;
        _notice = notice;
        _backend = backend;
        var gpu = backend == FourDPublicationBackend.Gpu;
        Title = gpu ? "Export GPU Video" : "Export Video";
        Width = 460;
        Height = 280;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        GraphicalProfileBinding.Bind(this, ForegroundProperty, GraphicalProfile.TextResourceKey);

        _preset = new ComboBox
        {
            ItemsSource = new[] { "Draft 1920×1080", "Final 3840×2160" },
            SelectedIndex = 1,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AgentProperties.SetId(_preset, gpu ? "fourd.export.gpu.preset" : "fourd.export.preset");
        _progress = new ProgressBar { Minimum = 0, Maximum = 1, Height = 10, IsVisible = false };
        _status = new TextBlock
        {
            Text = gpu
                ? "Rasterized GPU companion. Draft and Final change resolution only. This keeps CAD geometry, finish textures, decals, lamps, particles, skybox, poses, and multicamera composition, and is not lighting-equivalent to Cycles."
                : "Both render the full Cycles look. Draft lowers resolution and samples for timing; Final is the 4K publication take.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        GraphicalProfileBinding.Bind(_status, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        _start = HostButton("Export", Start, gpu ? "fourd.export.gpu.start" : "fourd.export.start");
        _cancel = HostButton("Cancel", Cancel, gpu ? "fourd.export.gpu.cancel" : "fourd.export.cancel");

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                Label("Output"),
                new TextBlock { Text = path, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                Label("Quality"),
                _preset,
                _progress,
                _status,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { _cancel, _start },
                },
            },
        };
        AgentProperties.SetId(this, gpu ? "fourd.export.gpu" : "fourd.export");
        Closing += (_, e) =>
        {
            if (_busy)
            {
                e.Cancel = true;
                Cancel();
            }
        };
    }

    async void Start()
    {
        if (_busy)
            return;
        _busy = true;
        _start.IsEnabled = false;
        _preset.IsEnabled = false;
        _progress.IsVisible = true;
        _run = new CancellationTokenSource();
        var preset = _preset.SelectedIndex == 0 ? "draft" : "final";
        var size = FourDSceneExport.SizeForPreset(preset);
        try
        {
            var written = _backend == FourDPublicationBackend.Gpu
                ? await FourDSceneExport.ExportGpuAsync(
                    _host,
                    _path,
                    _fps,
                    message => Dispatcher.UIThread.Post(() => Report(message)),
                    size.Width,
                    size.Height,
                    _run.Token)
                : await FourDSceneExport.ExportAsync(
                    _host,
                    _path,
                    _fps,
                    message => Dispatcher.UIThread.Post(() => Report(message)),
                    size.Width,
                    size.Height,
                    _run.Token);
            Finish("Exported " + written, close: true);
        }
        catch (OperationCanceledException)
        {
            Finish(_backend == FourDPublicationBackend.Gpu ? "GPU video export cancelled." : "Video export cancelled.", close: true);
        }
        catch (Exception exception)
        {
            Finish((_backend == FourDPublicationBackend.Gpu ? "GPU video export failed: " : "Video export failed: ") + exception.Message, close: false);
        }
    }

    void Finish(string message, bool close)
    {
        _notice(message);
        _status.Text = message;
        _busy = false;
        if (close)
        {
            Close();
            return;
        }

        _start.IsEnabled = true;
        _preset.IsEnabled = true;
    }

    void Report(string message)
    {
        _status.Text = message;
        _notice(message);
        var slash = message.IndexOf('/');
        if (slash <= 0)
            return;
        var start = message.LastIndexOf(' ', slash);
        if (start < 0 || !int.TryParse(message[(start + 1)..slash], out var current))
            return;
        var end = slash + 1;
        var stop = end;
        while (stop < message.Length && char.IsDigit(message[stop]))
            stop++;
        if (stop > end && int.TryParse(message[end..stop], out var total) && total > 0)
            _progress.Value = current / (double)total;
    }

    void Cancel()
    {
        if (_busy)
            _run?.Cancel();
        else
            Close();
    }

    static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, FontWeight = Avalonia.Media.FontWeight.SemiBold };
        GraphicalProfileBinding.Bind(label, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        return label;
    }

    static Button HostButton(string label, Action click, string id)
    {
        var button = new Button { Content = label, Padding = new Thickness(12, 4) };
        GraphicalProfileBinding.Bind(button, Button.BackgroundProperty, GraphicalProfile.RaisedResourceKey);
        GraphicalProfileBinding.Bind(button, Button.ForegroundProperty, GraphicalProfile.TextResourceKey);
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => click();
        return button;
    }
}
