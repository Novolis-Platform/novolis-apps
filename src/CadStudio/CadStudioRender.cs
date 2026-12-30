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
using Novolis.Avalonia.Render;
using Novolis.Avalonia.Studio;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;
using System.Numerics;

namespace CadStudio;

internal sealed class CadStudioRender : IStudioRenderHost
{
    private readonly MainWindow _w;
    private readonly StudioRenderSession _session;
    internal CadStudioRenderSettings Settings { get; } = CadStudioRenderSettings.Load();
    public CadStudioRender(MainWindow window)
    {
        _w = window;
        _session = new StudioRenderSession(this, StudioRenderIds.Cad);
    }

    Window IStudioRenderHost.Owner => _w;
    StudioRenderSettings IStudioRenderHost.Settings => Settings;
    public string SettingsPath => CadStudioRenderSettings.DefaultPath;
    public string RenderFolder => Path.Combine(CadStudioDataMigration.DefaultRoot, "renders");
    public IReadOnlyList<string> CameraNames =>
        _w._scene.Document.Nodes.OfType<CameraNode>()
            .Select(node => string.IsNullOrWhiteSpace(node.Name) ? "Camera" : node.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public Task PrepareFrameAsync(int frame, CancellationToken cancellation = default) => Task.CompletedTask;

    public async Task<string> RenderCurrentAsync(CancellationToken cancellation = default) =>
        await RenderCurrentViewToPathAsync();

    public void SetStatus(string message) => _w._feedback.SetStatus(message);

    public void FlashError(string message) => _w._feedback.FlashError(message);

    public Task SavePreviewAsync() => OnSaveCurrentPreviewAsync();

    public async Task OnRenderSettingsAsync()
    {
        await _session.OpenSettingsAsync();
        _w._renderingPage?.RefreshSettings();
    }

    public async Task OnExportCyclesAsync()
    {
        await OnRenderStillAsync("cycles", "document");
    }

    public async Task OnRenderEngineStillsAsync()
    {
        await OnRenderStillAsync(Settings.Engine, "document");
    }

    public async Task OnRenderStillAsync(string? engine = null, string? target = null)
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("Rendering is available in generic CAD modes.");
            return;
        }

        var choice = await ResolveRenderChoiceAsync(engine, target);
        if (choice is null)
            return;
        if (!HasRenderSelection(choice.Value.Target))
            return;

        var path = await PickRenderPathAsync(choice.Value.Engine, choice.Value.Target);
        if (string.IsNullOrWhiteSpace(path))
            return;
        ExecuteRenderStill(choice.Value.Engine, choice.Value.Target, path);
    }

    async Task<(string Engine, string Target)?> ResolveRenderChoiceAsync(string? engine, string? target)
    {
        engine ??= "software";
        target ??= _w._doc.SelectedIds.Count > 0 || _w._doc.SelectedId is not null ? "selection" : "document";
        if (engine != "ask" && target != "ask")
            return (engine, target);
        return await _w.AskRenderAsync(engine == "ask" ? "software" : engine, target);
    }

    public bool HasRenderSelection(string target)
    {
        if (target != "selection" || _w._doc.SelectedIds.Count > 0 || _w._doc.SelectedId is not null)
            return true;
        _w._feedback.FlashError("Select one or more objects to render.");
        return false;
    }

    async Task<string?> PickRenderPathAsync(string engine, string target)
    {
        Settings.Engine = CadStudioRenderSettings.NormalizeEngine(engine);
        Settings.Save();
        if (engine is "cycles")
            return await PickCyclesFolderAsync(target);

        return await PickRenderPngPathAsync(engine);
    }

    async Task<string?> PickCyclesFolderAsync(string target)
    {
        var folders = await _w.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = target == "selection" ? "Render selection Cycles stills" : "Export Cycles stills",
            AllowMultiple = false,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    async Task<string?> PickRenderPngPathAsync(string engine)
    {
        var stem = Path.GetFileNameWithoutExtension(_w._doc.DocumentPath);
        if (string.IsNullOrWhiteSpace(stem))
            stem = "cad-document";
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Render {engine}",
            SuggestedFileName = $"{stem}-{engine}.png",
            DefaultExtension = "png",
            FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }],
        });
        return file?.TryGetLocalPath();
    }

    async void ExecuteRenderStill(string engine, string target, string path)
    {
        _w._feedback.SetStatus($"Rendering {engine}…");
        var command = new CadCommandDto
        {
            ActionId = CadSessionActionIds.RenderStill,
            Path = path,
            Kind = engine,
            Realization = target,
            Mode = "iso",
        };
        var result = engine is "cycles" or "cpu" or "ilgpu" or "vulkan" or "raylib"
            ? await Task.Run(() => _w._cad.Execute(command))
            : _w._cad.Execute(command);
        if (result.Ok)
            _w._feedback.Flash(result.Message);
        else
            _w._feedback.FlashError(result.Message);
    }

    public CadCommandResultDto RenderStillFromHost(CadCommandDto command)
    {
        var engine = (command.Kind ?? "scene").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(command.Path))
            return RenderStillFailure("path required.", "badPath");

        try
        {
            if (engine is "raylib" or "model")
                return RenderRaylibStill(command);
            if (engine is "cycles")
                return RenderCyclesStill(command);
            if (CadStudioRenderSettings.IsPathTrace(engine))
                return RenderPathTraceStill(command, engine);
            return RenderSceneStill(command, engine);
        }
        catch (Exception ex)
        {
            return RenderStillFailure(ex.Message, "render");
        }
    }

    public CadCommandResultDto RenderRaylibStill(CadCommandDto command)
    {
        using var hosts = ReleaseCaptureHosts();
        using var hidden = HideUnselectedForRender(command);
        try
        {
            CadStudioCapture.WriteRaylibStill(
                _w._doc.Document,
                command.Path!,
                RenderSolidIds(command),
                Settings.Width,
                Settings.Height,
                scale: Settings.RaylibScale);
            return RenderStillOk(command.Path!);
        }
        catch (Exception ex)
        {
            return RenderStillFailure(ex.Message, "raylib");
        }
    }

    public CadCommandResultDto RenderCyclesStill(CadCommandDto command)
    {
        try
        {
            var folder = command.Path!;
            if (folder.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                var solids = CadTourSolids.Remaining(_w._doc.Document, solidIds: RenderSolidIds(command));
                var iso = CadStillRig.DefaultViews(solids, ["iso"])[0];
                CadStudioCapture.WriteCyclesStill(
                    _w._doc.Document,
                    folder,
                    iso,
                    Settings.ToCyclesOptions(),
                    RenderSolidIds(command));
                return RenderStillOk(folder);
            }

            var written = CadStudioCapture.WriteCyclesViews(
                _w._doc.Document,
                folder,
                Settings.ToCyclesOptions(),
                RenderSolidIds(command));
            return new CadCommandResultDto
            {
                Ok = true,
                ActionId = CadSessionActionIds.RenderStill,
                Message = folder,
                Paths = written.ToArray(),
            };
        }
        catch (Exception ex)
        {
            return RenderStillFailure(ex.Message, "cycles");
        }
    }

    public CadCommandResultDto RenderPathTraceStill(CadCommandDto command, string engine)
    {
        using var hidden = HideUnselectedForRender(command);
        try
        {
            CadStudioCapture.WritePathTraceStill(
                _w._doc.Document,
                command.Path!,
                vulkan: engine == "vulkan",
                RenderSolidIds(command),
                Settings.Width,
                Settings.Height,
                Settings.EffectivePathTraceSamples,
                backend: engine,
                keepAlpha: Settings.TransparentBackground || Settings.Alpha);
            return RenderStillOk(command.Path!);
        }
        catch (Exception ex)
        {
            return RenderStillFailure(ex.Message, "pathtrace");
        }
    }

    public async Task OnRenderMovieAsync(string move)
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("Movies are available in generic CAD modes.");
            return;
        }

        var path = await PickMoviePathAsync(move);
        if (string.IsNullOrWhiteSpace(path))
            return;

        _w._feedback.SetStatus($"Recording {move}…");
        using var hosts = ReleaseCaptureHosts();
        try
        {
            var target = _w._doc.SelectedIds.Count > 0 || _w._doc.SelectedId is not null ? "selection" : "document";
            var command = new CadCommandDto { Realization = target };
            await Task.Run(() => CadStudioCapture.WriteRaylibMovie(_w._doc.Document, path, move, RenderSolidIds(command)));
            _w._feedback.Flash(path);
        }
        catch (Exception ex)
        {
            _w._feedback.FlashError(ex.Message);
        }
    }

    async Task<string?> PickMoviePathAsync(string move)
    {
        var stem = Path.GetFileNameWithoutExtension(_w._doc.DocumentPath);
        if (string.IsNullOrWhiteSpace(stem))
            stem = "cad-document";
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Record {move}",
            SuggestedFileName = $"{stem}-{move}.mp4",
            DefaultExtension = "mp4",
            FileTypeChoices = [new FilePickerFileType("MP4 video") { Patterns = ["*.mp4"] }],
        });
        return file?.TryGetLocalPath();
    }

    async Task<(Vector3 Eye, Vector3 Target, float Fov, double Aspect)> ReadyCurrentViewCameraAsync()
    {
        if (_w._workspace == StudioWorkspace.Walkabout)
        {
            var host = _w._cadEditor.ModelHost;
            for (var i = 0; i < 20 && (host.Bounds.Width < 2 || host.Bounds.Height < 2); i++)
                await Task.Delay(50);
            var walk = _w._cadEditor.ModelRenderer.Walk;
            var walkAspect = host.Bounds.Width / Math.Max(1.0, host.Bounds.Height);
            return (walk.Eye, walk.Target, walk.FieldOfViewDegrees, walkAspect);
        }

        var viewport = await ReadyDraft3DViewportAsync();
        var orbit = viewport.Orbit;
        var aspect = viewport.Bounds.Width / Math.Max(1.0, viewport.Bounds.Height);
        return (orbit.BuildEyePosition(), orbit.Target, orbit.FieldOfViewDegrees, aspect);
    }

    void RenderCurrentViewStill(
        string path,
        string engine,
        Vector3 eye,
        Vector3 target,
        float fov,
        int width,
        int height)
    {
        var solids = CadTourSolids.Remaining(_w._doc.Document);
        var camera = CadStudioCapture.CurrentViewCamera(eye, target, fov, width / (float)height, solids);
        if (engine is "cycles")
        {
            CadStudioCapture.WriteCyclesStill(
                _w._doc.Document,
                path,
                camera,
                Settings.ToCyclesOptions(width, height),
                environment: CadStudioCapture.ScaleAmbient(CadStudioCapture.AmbientLights(solids), Settings.AmbientStrength, Settings.AmbientOcclusion));
            return;
        }

        if (CadStudioRenderSettings.IsPathTrace(engine))
        {
            CadStudioCapture.WritePathTraceStill(
                _w._doc.Document,
                path,
                vulkan: engine == "vulkan",
                width: width,
                height: height,
                samples: Settings.EffectivePathTraceSamples,
                eye: eye,
                target: target,
                fieldOfViewDegrees: fov,
                backend: engine,
                keepAlpha: Settings.TransparentBackground || Settings.Alpha);
            return;
        }

        CadStudioCapture.WriteRaylibStill(
            _w._doc.Document,
            path,
            width: width,
            height: height,
            camera: camera,
            scale: width <= 1920 ? 2 : 1);
    }

    async Task<Novolis.Avalonia.Cad.Ui.CadDraft3DViewport> ReadyDraft3DViewportAsync()
    {
        var switched = _w._workspace != StudioWorkspace.Draft3D;
        if (switched)
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);

        var viewport = _w._cadEditor.Draft3DViewport;
        for (var i = 0; i < 20 && (viewport.Bounds.Width < 2 || viewport.Bounds.Height < 2); i++)
            await Task.Delay(50);
        if (switched)
            viewport.Fit();
        return viewport;
    }

    IDisposable ReleaseCaptureHosts()
    {
        _w._cadEditor.ModelHost.SetHostActive(false);
        _w._shipEditor.ModelHost.SetHostActive(false);
        return new RestoreCaptureHosts(_w);
    }

    IReadOnlyCollection<Guid>? RenderSolidIds(CadCommandDto command)
    {
        try
        {
            return CadExchangeActions.ResolveSolidIds(_w._doc, command, defaultToSelection: true);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    static CadCommandResultDto RenderStillOk(string path) =>
        new()
        {
            Ok = true,
            ActionId = CadSessionActionIds.RenderStill,
            Message = path,
            Paths = [path],
        };

    public CadCommandResultDto RenderSceneStill(CadCommandDto command, string engine)
    {
        var previousBackend = _w._sceneBackend;
        try
        {
            _w.SetSceneBackend(SceneBackendForEngine(engine));
            BridgeSelectionToScene(command);
            _w.SetStudioWorkspace(StudioWorkspace.Stage);
            _w._sceneEditor.Viewport.Fit();
            _w._sceneEditor.Viewport.RequestPresent();
            MainWindow.WaitForUiTask(Task.Delay(160).ContinueWith(_ => true));
            return CaptureSceneStill(command, engine);
        }
        finally
        {
            RestoreSceneStill(previousBackend);
        }
    }

    public CadCommandResultDto CaptureSceneStill(CadCommandDto command, string engine)
    {
        var viewportError = _w._sceneEditor.Viewport.LastError;
        if (!string.IsNullOrWhiteSpace(viewportError))
            return RenderStillFailure(viewportError, "backend");

        var ok = engine is "scene" or "opengl"
            ? MainWindow.WaitForUiTask(SceneRenderActions.SaveRenderPngToAsync(_w._sceneEditor, _w._scene, command.Path!))
            : MainWindow.WaitForUiTask(SceneViewportExporter.ExportViewportPngAsync(_w._sceneEditor.Viewport, command.Path!));
        return new CadCommandResultDto
        {
            Ok = ok,
            ActionId = CadSessionActionIds.RenderStill,
            Message = ok ? command.Path! : "Scene still failed.",
            ErrorCode = ok ? null : "exportFailed",
            Paths = ok ? [command.Path!] : null,
        };
    }

    void RestoreSceneStill(SceneViewportBackendKind previousBackend)
    {
        if (_w._sceneBackend != previousBackend)
            _w.SetSceneBackend(previousBackend);
        _w._bridgeDirty = true;
        if (MainWindow.IsSceneWorkspace(_w._workspace))
            _w.EnsureSceneFromCad(force: true);
    }

    static SceneViewportBackendKind SceneBackendForEngine(string engine) =>
        engine switch
        {
            "cpu" => SceneViewportBackendKind.Cpu,
            "vulkan" => SceneViewportBackendKind.Vulkan,
            "scene-raylib" => SceneViewportBackendKind.Raylib,
            _ => SceneViewportBackendKind.OpenGl,
        };

    static CadCommandResultDto RenderStillFailure(string message, string errorCode) =>
        new()
        {
            Ok = false,
            ActionId = CadSessionActionIds.RenderStill,
            Message = message,
            ErrorCode = errorCode,
        };

    void BridgeSelectionToScene(CadCommandDto command)
    {
        IReadOnlyCollection<Guid>? solidIds = null;
        try
        {
            solidIds = CadExchangeActions.ResolveSolidIds(_w._doc, command, defaultToSelection: true);
        }
        catch (InvalidOperationException)
        {
            solidIds = null;
        }

        var scene = CadSceneBridge.ToSceneDocument(_w._doc.Document, new CadSceneBridgeOptions
        {
            EnsureStudioLights = true,
            SolidIds = solidIds,
        });
        _w._scene.ReplaceDocument(scene);
        _w._bridgeDirty = false;
    }

    IDisposable HideUnselectedForRender(CadCommandDto command)
    {
        IReadOnlyCollection<Guid>? solidIds = null;
        try
        {
            solidIds = CadExchangeActions.ResolveSolidIds(_w._doc, command, defaultToSelection: true);
        }
        catch (InvalidOperationException)
        {
            solidIds = null;
        }

        if (solidIds is null)
            return new RestoreVisibility([]);

        var roots = CadRenderSelection.RemainingRoots(_w._doc.Document, solidIds).ToHashSet();
        var changed = new List<(CadEntity Entity, bool Visible)>();
        foreach (var entity in _w._doc.Document.Entities)
        {
            if (roots.Contains(entity.Id) || !entity.Visible)
                continue;
            changed.Add((entity, entity.Visible));
            entity.Visible = false;
        }

        _w._doc.Notify();
        return new RestoreVisibility(changed, _w._doc);
    }

    public void ReplaceSceneHost()
    {
        if (_w._scenePresenting)
        {
            _w._sceneEditor.StopPresenting();
            _w._scenePresenting = false;
        }

        var next = _w.BuildSceneHost(_w._sceneEditor);
        _w._viewportHost.Children.Remove(_w._sceneHost);
        _w._sceneHost = next;
        _w._sceneHost.IsVisible = MainWindow.IsSceneWorkspace(_w._workspace);
        _w._viewportHost.Children.Add(_w._sceneHost);
        _w._chrome.RebuildSceneManagers();
    }

    public static void Detach(Control control)
    {
        if (control.Parent is Panel panel)
        {
            panel.Children.Remove(control);
            return;
        }

        if (control.Parent is Decorator decorator)
        {
            decorator.Child = null;
            return;
        }

        if (control.Parent is ContentControl content)
            content.Content = null;
    }

    public void OnSliceTop()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.SetSliceTop });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(result.Message);
        _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
        _w._cadEditor.Draft3DViewport.SetOrbit(0.72f, 0.92f);
        _w._cadEditor.Draft3DViewport.Fit();
    }

    public void OnClearSlice()
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetSliceTop,
            Mode = "off",
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(result.Message);
    }

    public async void OnRenderCurrentView() => await _session.RenderToPictureViewerAsync();

    public void ShowRenderPreview(string path) => _session.ShowPictureViewer(path);

    async Task<string> RenderCurrentViewToPathAsync()
    {
        Directory.CreateDirectory(RenderFolder);
        var path = Path.Combine(RenderFolder, $"render-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        ApplyNamedCamera();
        var walkabout = _w._workspace == StudioWorkspace.Walkabout;
        var (eye, target, fov, aspect) = await ReadyCurrentViewCameraAsync();
        if (walkabout)
        {
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
            await Task.Delay(200);
        }

        Settings.Normalize();
        var (width, height) = Settings.CurrentViewSize(aspect);
        var engine = Settings.Engine;
        _w._feedback.SetStatus($"Rendering {engine} current view from {eye.X:0.##},{eye.Y:0.##},{eye.Z:0.##}…");
        try
        {
            using var hosts = engine is "raylib" ? ReleaseCaptureHosts() : null;
            await Task.Run(() => RenderCurrentViewStill(path, engine, eye, target, fov, width, height));
        }
        catch (Exception)
        {
            if (walkabout)
                _w.SetStudioWorkspace(StudioWorkspace.Walkabout);
            throw;
        }

        if (walkabout)
            _w.SetStudioWorkspace(StudioWorkspace.Walkabout);
        return path;
    }

    void ApplyNamedCamera()
    {
        if (string.IsNullOrWhiteSpace(Settings.Camera))
            return;
        var camera = _w._scene.Document.Nodes.OfType<CameraNode>()
            .FirstOrDefault(node => string.Equals(node.Name, Settings.Camera, StringComparison.OrdinalIgnoreCase));
        if (camera is null)
            return;
        _w._scene.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetActiveCamera,
            NodeId = camera.Id.ToString(),
        });
        _w._sceneEditor.Viewport.Camera.FollowDocumentCamera = true;
        _w._sceneEditor.Viewport.Camera.ApplyActiveCameraFromDocument();
        var orbit = _w._sceneEditor.Viewport.Camera.Orbit;
        _w._cadEditor.Draft3DViewport.SetOrbit(orbit.Yaw, orbit.Pitch);
    }

    public async Task OnSaveCurrentViewAsync() => await OnSaveCurrentPreviewAsync();

    public async Task OnSaveCurrentPreviewAsync()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "CAD Studio",
            "renders");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"preview-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        if (_w._workspace != StudioWorkspace.Draft3D)
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.RenderCurrentView,
            Path = path,
        });
        if (!result.Ok)
        {
            _w._feedback.FlashError(result.Message);
            return;
        }

        var saved = await SaveRenderCopyAsync(path);
        if (saved is not null)
        {
            ShowRenderPreview(saved);
            _w._feedback.SetStatus($"Saved preview {saved}");
        }
    }

    async Task<string?> SaveRenderCopyAsync(string sourcePath)
    {
        var format = StudioRenderSettings.NormalizeFormat(Settings.Format);
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save render",
            SuggestedFileName = Path.GetFileNameWithoutExtension(sourcePath) + StudioRenderImage.Extension(format),
            FileTypeChoices =
            [
                new FilePickerFileType("PNG image") { Patterns = ["*.png"] },
                new FilePickerFileType("JPEG image") { Patterns = ["*.jpg", "*.jpeg"] },
            ],
        });
        var dest = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(dest))
            return null;
        var destFormat = dest.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            || dest.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
            ? "jpeg"
            : "png";
        return StudioRenderImage.CopyAs(sourcePath, dest, destFormat);
    }

    public string? LatestRender()
    {
        if (!Directory.Exists(RenderFolder))
            return null;
        return Directory.GetFiles(RenderFolder, "render-*.*")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    sealed class RestoreCaptureHosts : IDisposable
    {
        readonly MainWindow _window;

        public RestoreCaptureHosts(MainWindow window) => _window = window;

        public void Dispose()
        {
            var preview = _window._workspace is StudioWorkspace.Model or StudioWorkspace.Ship or StudioWorkspace.Walkabout;
            if (_window._workspace == StudioWorkspace.Ship)
                _window._shipEditor.ModelHost.SetHostActive(true);
            else if (preview)
                _window._cadEditor.ModelHost.SetHostActive(true);
        }
    }

    sealed class RestoreVisibility : IDisposable
    {
        private readonly List<(CadEntity Entity, bool Visible)> _changed;
        private readonly CadDocumentSession? _document;

        public RestoreVisibility(List<(CadEntity Entity, bool Visible)> changed, CadDocumentSession? document = null)
        {
            _changed = changed;
            _document = document;
        }

        public void Dispose()
        {
            foreach (var (entity, visible) in _changed)
                entity.Visible = visible;
            _document?.Notify();
        }
    }
}