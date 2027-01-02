using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;
using Novolis.Visual.Materials;

namespace FourDStudio;

internal sealed class MainWindow : Window
{
    private readonly FourDStudioSession _host;
    private readonly SceneSessionService _session;
    private readonly SceneEditorSurface _surface;
    private readonly DispatcherTimer _play;
    private readonly ComboBox _looks;
    private readonly FourDTimelineBar _timeline;
    private readonly Button _playButton;
    private readonly FourDStudioRender _render;
    private readonly SceneArtifactDumper _artifacts;
    private float _time;
    private DateTime _playStartedUtc;
    private float _playOrigin;
    private bool _playing;
    private bool _dumpBusy;
    private bool _dirty;
    private bool _forceClose;
    private string? _pendingDump;

    public MainWindow(FourDStudioSession host)
    {
        _host = host;
        _session = host.Scene;
        Title = FourDStudioProductInfo.ApplicationName;
        Width = 1600;
        Height = 960;
        MinWidth = 1100;
        MinHeight = 720;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        GraphicalProfileBinding.Bind(this, ForegroundProperty, GraphicalProfile.TextResourceKey);

        _surface = new SceneEditorSurface(_session, composeDefaultLayout: false, staging: true);
        _artifacts = new SceneArtifactDumper(
            _session,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Novolis", "4D Studio"));
        _render = new FourDStudioRender(this, _session, _surface, _host);
        // The FourD host handles the publication action before it reaches the generic preview surface.
        _host.RenderPublicationAsync = RenderPublicationOnUiAsync;
        _host.RenderGpuPublicationAsync = RenderGpuPublicationOnUiAsync;
        _host.ExportGpuVideoAsync = ExportGpuVideoOnUiAsync;
        _looks = BuildLookCatalog();
        WireLookHandlers();
        _play = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Normal, (_, _) => Advance());
        _playButton = HostButton("Play", TogglePlay, "fourd.play");
        _timeline = new FourDTimelineBar(_host, TogglePlay, message => _surface.StatusBar.SetNotice(message), () => _ = ExportVideoAsync());
        _session.ExportVideoRequested += spec => Dispatcher.UIThread.Post(() => _ = ExportVideoAsync(spec));
        _host.PlayRequested += () => SetPlaying(true);
        _host.PauseRequested += () => SetPlaying(false);

        Content = BuildLayout();
        _session.DumpArtifactsRequested += payload =>
        {
            if (Dispatcher.UIThread.CheckAccess())
                _ = OnDumpAsync(payload);
            else
                Dispatcher.UIThread.Post(() => _ = OnDumpAsync(payload), DispatcherPriority.Send);
        };
        _session.DocumentChanged += () =>
        {
            if (Dispatcher.UIThread.CheckAccess())
                OnDocumentChanged();
            else
                Dispatcher.UIThread.Post(OnDocumentChanged);
        };
        RefreshTitle();
        KeyDown += OnFileHotkeys;
        Opened += (_, _) =>
        {
            _surface.SetShadedPreview(true);
            _surface.StartPresenting();
            _ = OpenLaunchRequestAsync();
            _surface.Fit();
        };
        Closed += (_, _) =>
        {
            _play.Stop();
            _surface.StopPresenting();
        };
        Closing += OnClosing;
    }

    private Control BuildLayout()
    {
        var chrome = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = _surface.CreateChrome(hostTools: BuildFourDCluster(), compactFile: true, staging: true),
            [DockPanel.DockProperty] = Dock.Top,
        };
        GraphicalProfileBinding.Bind(chrome, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        GraphicalProfileBinding.Bind(chrome, Border.BackgroundProperty, GraphicalProfile.SurfaceResourceKey);

        _surface.ObjectManager.Width = double.NaN;
        _surface.ObjectManager.MinWidth = 180;
        var right = new ScrollViewer
        {
            MinWidth = 220,
            Content = new StackPanel
            {
                Children =
                {
                    new FourDScenePanel(_host, Notice),
                    new FourDEnvironmentPanel(_host, Notice),
                    new FourDModelStatePanel(_host, Notice),
                    _surface.Properties,
                },
            },
        };
        var leftSplit = new GridSplitter
        {
            Width = 6,
            ResizeDirection = GridResizeDirection.Columns,
        };
        var rightSplit = new GridSplitter
        {
            Width = 6,
            ResizeDirection = GridResizeDirection.Columns,
        };
        AgentProperties.SetId(leftSplit, "fourd.layout.leftSplit");
        AgentProperties.SetId(rightSplit, "fourd.layout.rightSplit");
        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("320,6,*,6,340") };
        Grid.SetColumn(_surface.ObjectManager, 0);
        Grid.SetColumn(leftSplit, 1);
        var viewportHost = new Panel();
        viewportHost.Children.Add(_surface.Viewport);
        var filmGate = new FourDFilmGateOverlay();
        AgentProperties.SetId(filmGate, "fourd.viewport.filmGate");
        viewportHost.Children.Add(filmGate);
        Grid.SetColumn(viewportHost, 2);
        Grid.SetColumn(rightSplit, 3);
        Grid.SetColumn(right, 4);
        center.Children.Add(_surface.ObjectManager);
        center.Children.Add(leftSplit);
        center.Children.Add(viewportHost);
        center.Children.Add(rightSplit);
        center.Children.Add(right);

        var timeline = new Border
        {
            Child = _timeline,
            [DockPanel.DockProperty] = Dock.Bottom,
        };

        var status = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = _surface.StatusBar,
            [DockPanel.DockProperty] = Dock.Bottom,
        };
        GraphicalProfileBinding.Bind(status, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        GraphicalProfileBinding.Bind(status, Border.BackgroundProperty, GraphicalProfile.SurfaceResourceKey);

        var menu = BuildRenderMenu();
        menu[DockPanel.DockProperty] = Dock.Top;
        return new DockPanel
        {
            Children = { menu, chrome, status, timeline, center },
        };
    }

    private Menu BuildRenderMenu()
    {
        var render = new MenuItem { Header = "Render" };
        render.Items.Add(MenuCmd("Current view", () => _ = _render.RenderToPictureViewerAsync(), "fourd.render.current"));
        render.Items.Add(MenuCmd("Picture Viewer", _render.ShowPictureViewer, "fourd.render.viewer.menu"));
        render.Items.Add(MenuCmd("Settings…", () => _ = _render.OpenSettingsAsync(), "fourd.render.settings.menu"));
        render.Items.Add(MenuCmd("Save current preview…", () => _ = _render.SavePreviewAsync(), "fourd.render.save"));
        render.Items.Add(MenuCmd("Export Video…", () => _ = ExportVideoAsync(), "fourd.render.export"));
        render.Items.Add(MenuCmd("Render GPU Still…", () => _ = SaveGpuPublicationPngFromMenuAsync(), "fourd.render.gpuStill"));
        render.Items.Add(MenuCmd("Export GPU Video…", () => _ = ExportGpuVideoAsync(), "fourd.render.gpuExport"));
        var file = new MenuItem { Header = "File" };
        file.Items.Add(MenuCmd("New", () => _ = NewSceneAsync(), "fourd.file.new"));
        file.Items.Add(MenuCmd("Open…", () => _ = OpenStageAsync(), "fourd.file.open"));
        file.Items.Add(MenuCmd("Save", () => _ = StageFileActions.SaveAsync(_surface, _host, Notice), "fourd.file.save"));
        file.Items.Add(MenuCmd("Save As…", () => _ = StageFileActions.SaveAsAsync(_surface, _host, Notice), "fourd.file.saveAs"));
        file.Items.Add(MenuCmd("Link model…", () => _ = LinkCadAsync(), "fourd.file.linkCad"));
        file.Items.Add(MenuCmd("Refresh models", RefreshCad, "fourd.file.refreshCad"));
        file.Items.Add(MenuCmd("Open Asset Studio", OpenSelectedLook, "fourd.file.openAssetStudio"));
        file.Items.Add(MenuCmd("Dump…", () => SceneFileActions.Dump(_surface, _session, Novolis.Avalonia.Modeling.Session.SceneSessionActionIds.Dump, Notice), "fourd.file.dump"));
        var menu = new Menu { Margin = new Thickness(4, 2, 4, 0) };
        AgentProperties.SetId(menu, "fourd.menu");
        var edit = new MenuItem { Header = "Edit" };
        edit.Items.Add(MenuCmd("Undo", Undo, "fourd.edit.undo"));
        edit.Items.Add(MenuCmd("Redo", Redo, "fourd.edit.redo"));
        menu.Items.Add(file);
        menu.Items.Add(edit);
        menu.Items.Add(render);
        return menu;
    }

    private async Task OnDumpAsync(string payload)
    {
        if (_dumpBusy)
        {
            _pendingDump = payload;
            return;
        }
        _dumpBusy = true;
        try
        {
            var kind = payload;
            var root = _artifacts.DataRoot;
            var exactDumpsDir = false;
            var pipe = payload.IndexOf('|');
            if (pipe >= 0)
            {
                kind = payload[..pipe];
                var overrideRoot = payload[(pipe + 1)..].Trim();
                if (!string.IsNullOrWhiteSpace(overrideRoot))
                {
                    root = overrideRoot;
                    exactDumpsDir = true;
                }
            }

            var dumper = !exactDumpsDir && string.Equals(root, _artifacts.DataRoot, StringComparison.OrdinalIgnoreCase)
                ? _artifacts
                : new SceneArtifactDumper(_session, root, dataRootIsDumpsDirectory: exactDumpsDir);

            var hideGizmos = kind is "viewport" or "dumpviewport";
            var restoreGizmos = _session.RenderSettings.ShowEditorGizmos;
            if (kind is "viewport" or "dumpviewport" or "window" or "dumpwindow" or "dumpui" or "all")
                _surface.Viewport.Camera.ApplyActiveCameraFromDocument();
            if (hideGizmos)
                _session.RenderSettings.ShowEditorGizmos = false;

            try
            {
                var result = await dumper.DumpAsync(kind, this, _surface.Viewport).ConfigureAwait(false);
                if (kind is "all" or "window" or "dumpui" or "dumpwindow" &&
                    !string.IsNullOrWhiteSpace(result.WindowPngPath))
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                        FourDFilmGateOverlay.PaintOntoWindowPng(result.WindowPngPath, this, _surface.Viewport));
                }

                Dispatcher.UIThread.Post(() =>
                {
                    Notice($"dumped {result.Kind} → {result.ManifestPath}");
                    if (exactDumpsDir)
                        SceneFileActions.LastDumpDirectory = root;
                });
            }
            finally
            {
                if (hideGizmos)
                    Dispatcher.UIThread.Post(() => _session.RenderSettings.ShowEditorGizmos = restoreGizmos);
            }
        }
        finally
        {
            _dumpBusy = false;
            if (_pendingDump is { } next)
            {
                _pendingDump = null;
                Dispatcher.UIThread.Post(() => _ = OnDumpAsync(next));
            }
        }
    }

    private void Notice(string message) => _surface.StatusBar.SetNotice(message);

    private Task<bool> RenderPublicationOnUiAsync(string? requestedPath)
    {
        if (Dispatcher.UIThread.CheckAccess())
            return SavePublicationPngAsync(requestedPath);

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                completion.TrySetResult(await SavePublicationPngAsync(requestedPath));
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });
        return completion.Task;
    }

    private async Task<bool> SavePublicationPngAsync(string? requestedPath)
    {
        var path = string.IsNullOrWhiteSpace(requestedPath)
            ? Path.Combine(_render.RenderFolder, $"render-{DateTime.Now:yyyyMMdd-HHmmss}.png")
            : Path.GetFullPath(requestedPath);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? _render.RenderFolder);
            await FourDSceneExport.RenderStillAsync(_host, path, _render.Settings.Width, _render.Settings.Height);
            Notice($"Rendered full Cycles publication → {path}");
            return true;
        }
        catch (Exception exception)
        {
            try
            {
                File.WriteAllText(path + ".error.log", exception.ToString());
            }
            catch (Exception writeException)
            {
                Notice("Publication error log failed: " + writeException.Message);
            }
            Notice("Publication render failed: " + exception.Message);
            return false;
        }
    }

    private Task<bool> RenderGpuPublicationOnUiAsync(string? requestedPath)
    {
        if (Dispatcher.UIThread.CheckAccess())
            return SaveGpuPublicationPngAsync(requestedPath);

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                completion.TrySetResult(await SaveGpuPublicationPngAsync(requestedPath));
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });
        return completion.Task;
    }

    private async Task SaveGpuPublicationPngFromMenuAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Render GPU Still",
            SuggestedFileName = FourDSceneExport.GpuStillSuggestedName,
            DefaultExtension = "png",
            FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;
        await SaveGpuPublicationPngAsync(path);
    }

    private async Task<bool> SaveGpuPublicationPngAsync(string? requestedPath)
    {
        var path = string.IsNullOrWhiteSpace(requestedPath)
            ? Path.Combine(_render.RenderFolder, $"render-gpu-{DateTime.Now:yyyyMMdd-HHmmss}.png")
            : Path.GetFullPath(requestedPath);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? _render.RenderFolder);
            await FourDSceneExport.RenderGpuStillAsync(_host, path, _render.Settings.Width, _render.Settings.Height);
            Notice($"Rendered GPU companion still → {path}");
            return true;
        }
        catch (Exception exception)
        {
            try
            {
                File.WriteAllText(path + ".error.log", exception.ToString());
            }
            catch (Exception writeException)
            {
                Notice("GPU companion error log failed: " + writeException.Message);
            }

            Notice("GPU companion render failed: " + exception.Message);
            return false;
        }
    }

    private async Task NewSceneAsync()
    {
        if (!await ConfirmLeaveAsync())
            return;
        _host.Execute(new Novolis.Agent.Core.AgentCommand { ActionId = FourDStudioSession.NewAction });
        _dirty = false;
        RefreshTitle();
        _surface.Fit();
        Notice("New empty stage.");
    }

    private async Task OpenStageAsync()
    {
        if (!await ConfirmLeaveAsync())
            return;
        if (await StageFileActions.OpenAsync(_surface, _host, Notice))
        {
            _dirty = false;
            RefreshTitle();
        }
    }

    private async Task<bool> ConfirmLeaveAsync()
    {
        if (!_dirty)
            return true;
        var save = await AskSaveAsync();
        if (save == 2)
            return false;
        if (save == 0)
        {
            await StageFileActions.SaveAsync(_surface, _host, Notice);
            return !_dirty;
        }

        return true;
    }

    private void Undo()
    {
        var result = _host.Execute(new Novolis.Agent.Core.AgentCommand { ActionId = FourDStudioSession.UndoAction });
        Notice(result.Ok ? result.Message ?? "Undid the last stage edit." : result.Message ?? "Nothing to undo.");
    }

    private void Redo()
    {
        var result = _host.Execute(new Novolis.Agent.Core.AgentCommand { ActionId = FourDStudioSession.RedoAction });
        Notice(result.Ok ? result.Message ?? "Redid the last stage edit." : result.Message ?? "Nothing to redo.");
    }

    private async Task OpenLaunchRequestAsync()
    {
        var request = FourDStudioLaunch.Parse(Program.Args);
        if (request.Kind == FourDStudioLaunchKind.None || string.IsNullOrWhiteSpace(request.Path))
            return;
        if (!File.Exists(request.Path))
        {
            Notice("Launch path was not found · " + request.Path);
            return;
        }

        try
        {
            if (request.Kind == FourDStudioLaunchKind.LinkCad)
            {
                var linked = await Task.Run(() => _host.Execute(new Novolis.Agent.Core.AgentCommand
                {
                    ActionId = FourDStudioSession.LinkCadAction,
                    Path = request.Path,
                })).ConfigureAwait(true);
                Notice(linked.Ok ? linked.Message : linked.Message ?? "Link failed.");
                return;
            }

            var opened = await Task.Run(() => _host.Execute(new Novolis.Agent.Core.AgentCommand
            {
                ActionId = Novolis.Avalonia.Modeling.Session.SceneSessionActionIds.Open,
                Path = request.Path,
            })).ConfigureAwait(true);
            Notice(opened.Ok ? opened.Message : "Open failed: " + opened.Message);
            if (opened.Ok)
            {
                _dirty = false;
                RefreshTitle();
            }
        }
        catch (Exception exception)
        {
            Notice(exception.Message);
        }
    }

    private static MenuItem MenuCmd(string header, Action action, string id)
    {
        var item = new MenuItem { Header = header };
        AgentProperties.SetId(item, id);
        item.Click += (_, _) => action();
        return item;
    }

    private Control BuildFourDCluster()
    {
        var link = HostButton("Link model", () => _ = LinkCadAsync(), "fourd.linkCad");
        var refresh = HostButton("Refresh models", RefreshCad, "fourd.refreshCad");
        var openLook = HostButton("Open Asset Studio", OpenSelectedLook, "fourd.openAssetStudio");
        var render = HostButton("Render", () => _ = _render.RenderToPictureViewerAsync(), "fourd.render.current.toolbar");
        AgentProperties.SetId(_looks, "fourd.looks");
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { link, refresh, _playButton, _looks, openLook, render },
        };
    }

    private ComboBox BuildLookCatalog()
    {
        var looks = CollectLookChoices();
        var combo = new ComboBox
        {
            MinWidth = 180,
            PlaceholderText = "Looks",
            ItemsSource = looks.Select(look => look.DisplayName).ToList(),
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0 || combo.SelectedIndex >= looks.Count)
                return;
            BindLook(looks[combo.SelectedIndex].RecipeId);
        };
        return combo;
    }

    private void WireLookHandlers()
    {
        _surface.Properties.LookChoices = CollectLookChoices();
        _surface.Properties.BindLookHandler = (meshId, recipeId) => BindLook(recipeId, meshId);
        _surface.Properties.OpenLookEditorHandler = OpenAssetStudio;
        _surface.Properties.SetOverrideHandler = (materialId, key, value) =>
        {
            FourDStudioCommands.SetOverride(_session.Document, materialId, key, value);
            _session.ReplaceDocument(_session.Document, _session.DocumentPath);
            _surface.StatusBar.SetNotice("Override " + key);
        };
    }

    private static Button HostButton(string label, Action action, string id)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(8, 4),
        };
        GraphicalProfileBinding.Bind(button, Button.BackgroundProperty, GraphicalProfile.RaisedResourceKey);
        GraphicalProfileBinding.Bind(button, Button.ForegroundProperty, GraphicalProfile.TextResourceKey);
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => action();
        return button;
    }

    private void OnFileHotkeys(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox)
            return;

        if (HandleTransportKey(e))
            return;

        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return;

        void Notice(string message) => _surface.StatusBar.SetNotice(message);

        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            Redo();
            e.Handled = true;
        }
        else if (e.Key == Key.Z)
        {
            Undo();
            e.Handled = true;
        }
        else if (e.Key == Key.Y)
        {
            Redo();
            e.Handled = true;
        }
        else if (e.Key == Key.O)
        {
            _ = OpenStageAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _ = StageFileActions.SaveAsAsync(_surface, _host, Notice);
            e.Handled = true;
        }
        else if (e.Key == Key.S)
        {
            _ = StageFileActions.SaveAsync(_surface, _host, Notice);
            e.Handled = true;
        }
    }

    private bool HandleTransportKey(KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.Source is not Button)
        {
            TogglePlay();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Home)
        {
            SeekTo(0);
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.End)
        {
            SeekTo(Math.Max(_session.Document.Duration, SceneTimeEvaluator.Duration(_session.Document)));
            e.Handled = true;
            return true;
        }

        if (e.Key is Key.Left or Key.Right)
        {
            SeekTo(_session.CurrentTime + (e.Key == Key.Right ? 1f / 24f : -1f / 24f));
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.F)
        {
            _surface.Fit();
            e.Handled = true;
            return true;
        }

        if (e.Key != Key.Delete)
            return false;

        var deleted = _host.Execute(new Novolis.Agent.Core.AgentCommand { ActionId = SceneSessionActionIds.Delete });
        Notice(deleted.Ok ? deleted.Message ?? "Deleted." : deleted.Message ?? "Nothing deleted.");
        e.Handled = true;
        return true;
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
            var linked = await Task.Run(() => _host.Execute(new Novolis.Agent.Core.AgentCommand
            {
                ActionId = FourDStudioSession.LinkCadAction,
                Path = file.Path.LocalPath,
            })).ConfigureAwait(true);
            _surface.SetShadedPreview(true);
            _surface.Fit();
            _surface.StatusBar.SetNotice(linked.Ok ? linked.Message ?? "Linked" : linked.Message ?? "Link failed.");
        }
        catch (Exception exception)
        {
            _surface.StatusBar.SetNotice(exception.Message);
        }
    }

    private async void RefreshCad()
    {
        try
        {
            var refreshed = await Task.Run(() => _host.Execute(new Novolis.Agent.Core.AgentCommand
            {
                ActionId = FourDStudioSession.RefreshCadAction,
            })).ConfigureAwait(true);
            _surface.StatusBar.SetNotice(refreshed.Ok ? "Models refreshed" : refreshed.Message ?? "Refresh failed.");
        }
        catch (Exception exception)
        {
            _surface.StatusBar.SetNotice(exception.Message);
        }
    }

    private void BindLook(string recipeId, Guid? meshId = null)
    {
        var target = meshId
            ?? _session.Document.SelectionId
            ?? _session.Document.Models?.FirstOrDefault()?.GroupId;
        if (target is not Guid id)
        {
            _surface.StatusBar.SetNotice("Select a model to bind a look.");
            return;
        }

        FourDStudioCommands.BindLook(_session.Document, id, recipeId);
        _session.ReplaceDocument(_session.Document, _session.DocumentPath);
        _surface.StatusBar.SetNotice("Bound " + recipeId);
    }

    private void OpenSelectedLook()
    {
        var recipeId = SelectedRecipeId();
        if (string.IsNullOrWhiteSpace(recipeId))
        {
            _surface.StatusBar.SetNotice("Select a mesh with a bound look.");
            return;
        }

        OpenAssetStudio(recipeId);
    }

    private string? SelectedRecipeId()
    {
        if (_session.Document.SelectionId is not Guid id)
            return null;
        var node = _session.Document.Find(id);
        if (node is MaterialNode material)
            return material.RecipeId;
        if (node is MeshNode mesh && mesh.MaterialId is Guid materialId
            && _session.Document.Find(materialId) is MaterialNode meshMaterial)
            return meshMaterial.RecipeId;
        return null;
    }

    private void OpenAssetStudio(string recipeId)
    {
        var exe = FindAssetStudio();
        if (exe is null)
        {
            _surface.StatusBar.SetNotice("Asset Studio executable was not found.");
            return;
        }

        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var recipePath = FourDStudioCommands.FindRecipePath(recipeId);
        if (recipePath is not null)
        {
            start.ArgumentList.Add("--open");
            start.ArgumentList.Add(recipePath);
        }
        else
        {
            start.ArgumentList.Add("--recipe");
            start.ArgumentList.Add(recipeId);
        }
        Process.Start(start);
        _surface.StatusBar.SetNotice("Opened Asset Studio · " + recipeId);
    }

    private static string? FindAssetStudio()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "AssetStudio.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "debug", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "release", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "Debug", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "Release", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "AssetStudio", "bin", "Debug", "net11.0", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "AssetStudio", "bin", "Release", "net11.0", "AssetStudio.exe")),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static List<SceneLookChoice> CollectLookChoices()
    {
        var looks = CadLookCatalog.CreateDefault()
            .Select(graph => new SceneLookChoice(graph.MaterialId, graph.DisplayName))
            .ToList();
        foreach (var graph in FourDStudioCommands.UserRecipes())
        {
            if (looks.Any(look => string.Equals(look.RecipeId, graph.MaterialId, StringComparison.OrdinalIgnoreCase)))
                continue;
            looks.Add(new SceneLookChoice(graph.MaterialId, graph.DisplayName));
        }

        return looks;
    }

    private void TogglePlay() => SetPlaying(!_playing);

    private void SetPlaying(bool playing)
    {
        if (_playing == playing && playing)
            return;

        _playing = playing;
        if (_playing)
        {
            _time = _session.CurrentTime;
            _playOrigin = _time;
            _playStartedUtc = DateTime.UtcNow;
            _play.Start();
        }
        else
        {
            _play.Stop();
        }

        _playButton.Content = _playing ? "Pause" : "Play";
        _timeline.SetPlaying(_playing);
        _surface.StatusBar.SetNotice(_playing ? "Playing" : "Paused");
    }

    private void Advance()
    {
        if (!_playing)
        {
            _play.Stop();
            return;
        }

        var duration = Math.Max(_session.Document.Duration, SceneTimeEvaluator.Duration(_session.Document));
        if (duration <= 0)
            duration = 6f;
        _time = _playOrigin + (float)(DateTime.UtcNow - _playStartedUtc).TotalSeconds;
        if (_time > duration)
        {
            _time = 0;
            _playOrigin = 0;
            _playStartedUtc = DateTime.UtcNow;
        }

        _host.EvaluateAnimation(_time);
        _timeline.Refresh();
        _surface.StatusBar.SetNotice($"animation = {_time:0.00}s");
    }

    private async Task ExportVideoAsync(string? spec = null)
    {
        var fps = Math.Max(24, _render.Settings.Fps);
        string? path = null;
        if (!string.IsNullOrWhiteSpace(spec))
        {
            var parts = spec.Split('|');
            path = string.IsNullOrWhiteSpace(parts[0]) ? null : parts[0];
            if (parts.Length > 1 && int.TryParse(parts[1], out var parsed) && parsed > 0)
                fps = parsed;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Video",
                SuggestedFileName = "scene.mp4",
                DefaultExtension = "mp4",
                FileTypeChoices = [new FilePickerFileType("MP4 video") { Patterns = ["*.mp4"] }],
            });
            path = file?.TryGetLocalPath();
        }

        if (string.IsNullOrWhiteSpace(path))
            return;

        if (!string.IsNullOrWhiteSpace(spec))
        {
            try
            {
                _surface.StatusBar.SetNotice("Exporting video…");
                var written = await FourDSceneExport.ExportAsync(
                    _host,
                    path,
                    fps,
                    message => Dispatcher.UIThread.Post(() => _surface.StatusBar.SetNotice(message)));
                _surface.StatusBar.SetNotice("Exported " + written);
            }
            catch (Exception exception)
            {
                _surface.StatusBar.SetNotice("Video export failed: " + exception.Message);
            }

            return;
        }

        var dialog = new FourDExportWindow(_host, path, fps, Notice);
        await dialog.ShowDialog(this);
    }

    private Task<string> ExportGpuVideoOnUiAsync(string path, int fps, string? preset)
    {
        if (Dispatcher.UIThread.CheckAccess())
            return ExportGpuVideoHeadlessAsync(path, fps, preset);

        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                completion.TrySetResult(await ExportGpuVideoHeadlessAsync(path, fps, preset));
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });
        return completion.Task;
    }

    private async Task ExportGpuVideoAsync(string? spec = null)
    {
        var fps = Math.Max(24, _render.Settings.Fps);
        string? path = null;
        if (!string.IsNullOrWhiteSpace(spec))
        {
            var parts = spec.Split('|');
            path = string.IsNullOrWhiteSpace(parts[0]) ? null : parts[0];
            if (parts.Length > 1 && int.TryParse(parts[1], out var parsed) && parsed > 0)
                fps = parsed;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export GPU Video",
                SuggestedFileName = FourDSceneExport.GpuVideoSuggestedName,
                DefaultExtension = "mp4",
                FileTypeChoices = [new FilePickerFileType("MP4 video") { Patterns = ["*.mp4"] }],
            });
            path = file?.TryGetLocalPath();
        }

        if (string.IsNullOrWhiteSpace(path))
            return;

        if (!string.IsNullOrWhiteSpace(spec))
        {
            try
            {
                await ExportGpuVideoHeadlessAsync(path, fps, preset: null);
            }
            catch (Exception exception)
            {
                _surface.StatusBar.SetNotice("GPU video export failed: " + exception.Message);
            }

            return;
        }

        var dialog = new FourDExportWindow(_host, path, fps, Notice, FourDPublicationBackend.Gpu);
        await dialog.ShowDialog(this);
    }

    private async Task<string> ExportGpuVideoHeadlessAsync(string path, int fps, string? preset)
    {
        var size = FourDSceneExport.SizeForPreset(preset ?? "final");
        try
        {
            _surface.StatusBar.SetNotice("Exporting GPU companion video…");
            var written = await FourDSceneExport.ExportGpuAsync(
                _host,
                path,
                fps,
                message => Dispatcher.UIThread.Post(() => _surface.StatusBar.SetNotice(message)),
                size.Width,
                size.Height);
            _surface.StatusBar.SetNotice("Exported GPU companion " + written);
            return written;
        }
        catch (Exception exception)
        {
            try
            {
                File.WriteAllText(path + ".error.log", exception.ToString());
            }
            catch (Exception writeException)
            {
                _surface.StatusBar.SetNotice("GPU companion error log failed: " + writeException.Message);
            }

            _surface.StatusBar.SetNotice("GPU video export failed: " + exception.Message);
            throw;
        }
    }

    private void OnDocumentChanged()
    {
        var reason = _session.LastChangeReason;
        if (reason is "save" or "open")
            _dirty = false;
        else if (!_session.IsTimeTick && reason is not "settime")
            _dirty = true;
        RefreshTitle();
    }

    private void SeekTo(float time)
    {
        var duration = Math.Max(_session.Document.Duration, SceneTimeEvaluator.Duration(_session.Document));
        if (duration <= 0)
            duration = 6f;
        _time = Math.Clamp(time, 0, duration);
        _host.EvaluateAnimation(_time);
        _timeline.Refresh();
        _surface.StatusBar.SetNotice($"animation = {_time:0.00}s");
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_forceClose || !_dirty)
            return;
        e.Cancel = true;
        var save = await AskSaveAsync();
        if (save == 2)
            return;
        if (save == 0)
        {
            await StageFileActions.SaveAsync(_surface, _host, Notice);
            if (_dirty)
                return;
        }

        _forceClose = true;
        Close();
    }

    private async Task<int> AskSaveAsync()
    {
        var result = 2;
        var dialog = new Window
        {
            Title = "Save changes?",
            Width = 420,
            Height = 180,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        GraphicalProfileBinding.Bind(dialog, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        var save = HostButton("Save", () => { result = 0; dialog.Close(); }, "fourd.close.save");
        var discard = HostButton("Discard", () => { result = 1; dialog.Close(); }, "fourd.close.discard");
        var cancel = HostButton("Cancel", () => { result = 2; dialog.Close(); }, "fourd.close.cancel");
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "The stage has unsaved changes.", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, discard, save },
                },
            },
        };
        await dialog.ShowDialog(this);
        return result;
    }

    private void RefreshTitle()
    {
        var path = _session.DocumentPath;
        var name = string.IsNullOrWhiteSpace(path)
            ? FourDStudioProductInfo.ApplicationName
            : $"{FourDStudioProductInfo.ApplicationName} · {Path.GetFileName(path)}";
        Title = _dirty ? name + " *" : name;
    }
}
