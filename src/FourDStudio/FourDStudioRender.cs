using System.Numerics;
using Avalonia.Controls;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Avalonia.Render;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Hosts the shared studio renderer inside 4D Studio.</summary>
internal sealed class FourDStudioRender : IStudioRenderHost
{
    readonly MainWindow _window;
    readonly SceneSessionService _session;
    readonly FourDStudioSession? _host;
    readonly SceneEditorSurface _surface;
    readonly StudioRenderSession _render;

    public FourDStudioRender(MainWindow window, SceneSessionService session, SceneEditorSurface surface, FourDStudioSession? host = null)
    {
        _window = window;
        _session = session;
        _host = host;
        _surface = surface;
        Settings = StudioRenderSettings.Load(SettingsPath);
        if (!File.Exists(SettingsPath) || Settings.Preset is "preview" or "interactive")
        {
            Settings.ApplyPreset("cinematic");
            Settings.Engine = "ilgpu";
            Settings.Fps = 24;
            Settings.Save(SettingsPath);
        }

        _render = new StudioRenderSession(this, StudioRenderIds.FourD);
    }

    public StudioRenderSettings Settings { get; }

    public Window Owner => _window;

    public string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "4D Studio",
            "render-settings.json");

    public string RenderFolder =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "4D Studio",
            "renders");

    public IReadOnlyList<string> CameraNames =>
        _session.Document.Nodes.OfType<CameraNode>()
            .Select(node => string.IsNullOrWhiteSpace(node.Name) ? "Camera" : node.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public Task OpenSettingsAsync() => _render.OpenSettingsAsync();

    public Task RenderToPictureViewerAsync() => _render.RenderToPictureViewerAsync();

    public void ShowPictureViewer()
    {
        var latest = LatestRender();
        if (latest is null)
        {
            FlashError("No render yet.");
            return;
        }

        _render.ShowPictureViewer(latest);
    }

    public async Task PrepareFrameAsync(int frame, CancellationToken cancellation = default)
    {
        var time = frame / (float)Math.Max(1, Settings.Fps);
        var command = new Novolis.Agent.Core.AgentCommand
        {
            ActionId = _host is null ? SceneSessionActionIds.SetTime : FourDStudioSession.SetAnimationAction,
            Distance = time,
        }.With("time", time);
        if (_host is null)
            _session.Execute(command);
        else
            _host.EvaluateAnimation(time);
        _surface.Viewport.RequestPresent();
        _ = await _surface.Viewport.CaptureRgbaAsync().WaitAsync(cancellation);
    }

    public async Task<string> RenderCurrentAsync(CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(RenderFolder);
        var path = Path.Combine(RenderFolder, $"render-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        ApplyNamedCamera();
        var time = _session.CurrentTime;
        var width = Settings.Width;
        var height = Settings.Height;
        if (_host is not null && _session.Document.Models is { Count: > 0 })
        {
            SetStatus("Rendering full Cycles publication scene…");
            await FourDSceneExport.RenderStillAsync(_host, path, width, height, cancellation);
            return path;
        }

        SetStatus($"Rendering {Settings.Engine} scene preview…");
        if (_session.Document.Program?.Shots is { Count: > 0 })
        {
            await Task.Run(() => FourDStudioCapture.WriteSceneStill(_session.Document, path, time, Settings, width, height), cancellation);
            return path;
        }

        var orbit = _surface.Viewport.Camera.Orbit;
        var eye = orbit.BuildEyePosition();
        var target = orbit.Target;
        var fov = orbit.FieldOfViewDegrees;
        await Task.Run(() => FourDStudioCapture.WriteStill(_session.Document, path, eye, target, fov, Settings, width, height), cancellation);
        return path;
    }

    public async Task<string> RenderGpuCurrentAsync(string? requestedPath = null, CancellationToken cancellation = default)
    {
        if (_host is null)
            throw new InvalidOperationException("GPU companion rendering is not attached.");
        if (_session.Document.Models is not { Count: > 0 })
            throw new InvalidOperationException("GPU companion still needs at least one linked CAD model.");

        Directory.CreateDirectory(RenderFolder);
        var path = string.IsNullOrWhiteSpace(requestedPath)
            ? Path.Combine(RenderFolder, $"render-gpu-{DateTime.Now:yyyyMMdd-HHmmss}.png")
            : Path.GetFullPath(requestedPath);
        ApplyNamedCamera();
        SetStatus("Rendering GPU companion still…");
        await FourDSceneExport.RenderGpuStillAsync(_host, path, Settings.Width, Settings.Height, cancellation);
        return path;
    }

    public async Task SavePreviewAsync()
    {
        Directory.CreateDirectory(RenderFolder);
        var path = Path.Combine(RenderFolder, $"preview-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        if (!await SceneViewportExporter.ExportViewportPngAsync(_surface.Viewport, path))
        {
            FlashError("Preview capture failed.");
            return;
        }

        _render.ShowPictureViewer(path);
        SetStatus($"Saved preview {path}");
    }

    public void SetStatus(string message) => _surface.StatusBar.SetNotice(message);

    public void FlashError(string message) => _surface.StatusBar.SetNotice(message);

    void ApplyNamedCamera()
    {
        if (string.IsNullOrWhiteSpace(Settings.Camera))
            return;
        var camera = _session.Document.Nodes.OfType<CameraNode>()
            .FirstOrDefault(node => string.Equals(node.Name, Settings.Camera, StringComparison.OrdinalIgnoreCase));
        if (camera is null)
            return;
        _session.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetActiveCamera,
            NodeId = camera.Id.ToString(),
        });
        _surface.Viewport.Camera.FollowDocumentCamera = true;
        _surface.Viewport.Camera.ApplyActiveCameraFromDocument();
        _surface.Viewport.RequestPresent();
    }

    string? LatestRender()
    {
        if (!Directory.Exists(RenderFolder))
            return null;
        return Directory.GetFiles(RenderFolder, "render-*.*")
            .Concat(Directory.GetFiles(RenderFolder, "preview-*.*"))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }
}
