using Avalonia;
using Avalonia.Threading;
using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Stage session plus CAD-link, look-bind, and model-state commands for 4D Studio.</summary>
internal sealed class FourDStudioSession : IAgentHost
{
    public const string LinkCadAction = "linkcad";
    public const string RefreshCadAction = "refreshcad";
    public const string BindLookAction = "bindlook";
    public const string NewAction = "new";
    public const string SetModelStateAction = "setmodelstate";
    public const string SetAnimationAction = "setanimation";
    public const string AddShotAction = "addshot";
    public const string AddRailAction = "addrail";
    public const string SetDurationAction = "setduration";
    public const string PlayAction = "play";
    public const string PauseAction = "pause";
    public const string SetEnvironmentAction = "setenvironment";
    public const string AttachEngineBurnsAction = "attachengineburns";
    public const string UndoAction = "undo";
    public const string RedoAction = "redo";
    public const string SaveGpuRenderPngAction = "saverendergpupng";
    public const string ExportGpuVideoAction = "exportgpuvideo";

    private static readonly HashSet<string> ModelingActions = new(StringComparer.OrdinalIgnoreCase)
    {
        SceneSessionActionIds.ImportMesh,
        SceneSessionActionIds.ImportTriangles,
        SceneSessionActionIds.AddMesh,
        SceneSessionActionIds.AddGenerator,
        SceneSessionActionIds.AddBoole,
        SceneSessionActionIds.SetBoole,
        SceneSessionActionIds.AddModifier,
        SceneSessionActionIds.SetEditMode,
        SceneSessionActionIds.MakeEditable,
        SceneSessionActionIds.SelectComponents,
        SceneSessionActionIds.MoveSelection,
        SceneSessionActionIds.MeshEdit,
        SceneSessionActionIds.AddEffector,
        SceneSessionActionIds.SetEffector,
        SceneSessionActionIds.AddMaterial,
    };

    private readonly SceneSessionService _scene;
    private readonly FourDStudioHistory _history = new();
    private bool _restoring;
    private int _cadRefreshGate;
    private int _cadRefreshPending;

    public FourDStudioSession(SceneSessionService scene)
    {
        _scene = scene;
    }

    public SceneSessionService Scene => _scene;

    public event Action? PlayRequested;
    public event Action? PauseRequested;
    /// <summary>Runs a full publication PNG on the UI composition host and completes only after the file exists.</summary>
    public Func<string?, Task<bool>>? RenderPublicationAsync { get; set; }
    /// <summary>Runs a GPU companion PNG on the UI composition host and completes only after the file exists.</summary>
    public Func<string?, Task<bool>>? RenderGpuPublicationAsync { get; set; }
    /// <summary>Runs a GPU companion MP4 on the UI composition host and completes only after the file exists.</summary>
    public Func<string, int, string?, Task<string>>? ExportGpuVideoAsync { get; set; }

    public AgentHello Hello() => _scene.Hello();

    public AgentSnapshot Snapshot() => _scene.Snapshot();

    public void EvaluateAnimation(float time, bool refreshModels = true, bool present = true)
    {
        var dirty = FourDStudioCommands.ApplyAnimation(_scene.Document, time, refreshModels: false);
        if (dirty && refreshModels)
            RequestCadRefresh();

        if (!present)
        {
            _scene.Evaluator.InvalidateWorlds();
            return;
        }

        _scene.CommitTime(time);
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        ApplyShotCamera(time);
    }

    public AgentActionsResponse Actions()
    {
        var actions = _scene.Actions();
        actions.Actions =
        [
            .. actions.Actions.Where(action =>
                !ModelingActions.Contains(action.Id) &&
                action.Id != SceneSessionActionIds.SaveRenderPng),
            Action(LinkCadAction, "Link a .cadjson model onto the stage", "path"),
            Action(RefreshCadAction, "Refresh linked CAD models"),
            Action(BindLookAction, "Bind a Visual recipe id to a mesh", "nodeId?; recipeId"),
            Action(SetModelStateAction, "Set a linked model state such as hatch open or lamp intensity", "nodeId?; stateId; value"),
            Action(SetAnimationAction, "Evaluate stage animation at time", "time"),
            Action(AddShotAction, "Add a camera cut or multicam shot to the scene program", "time?; cameras"),
            Action(AddRailAction, "Put a camera or model on a path rail, with an optional bank rail and camera look-at", "nodeId?; targetId?; rail?; lookAt?"),
            Action(SetDurationAction, "Set stage duration and keep rail cameras traveling for the full length", "time"),
            Action(PlayAction, "Play the stage animation from the current time"),
            Action(PauseAction, "Pause stage animation playback"),
            Action(SetEnvironmentAction, "Set stage skybox, sun, or ambient", "skybox?; sun?; ambient?"),
            Action(AttachEngineBurnsAction, "Attach engine burn emitters to linked model nozzles", "nodeId?"),
            Action(SceneSessionActionIds.SaveRenderPng, "Render the current full Cycles publication PNG", "path?"),
            Action(SaveGpuRenderPngAction, "Render the current rasterized GPU companion PNG", "path?"),
            Action(ExportGpuVideoAction, "Export a rasterized GPU companion MP4", "path; count?=fps; preset?=draft|final"),
            Action(UndoAction, "Undo the last stage edit"),
            Action(RedoAction, "Redo the last undone stage edit"),
        ];
        return actions;
    }

    public AgentCommandResult Execute(AgentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var id = (command.ActionId ?? string.Empty).Trim().ToLowerInvariant();
        if (NeedsUi() && IsHeavy(id))
            return ExecuteHeavy(command, id);
        if (NeedsUi())
            return OnUi(() => Execute(command));
        try
        {
            if (ModelingActions.Contains(id))
                return Fail(id, "4D Studio stages and renders models. Edit geometry in CAD Studio.");

            RemapModelObject(command, id);
            var capture = !_restoring && IsUndoable(id);
            if (capture)
                _history.Push(FourDStudioCommands.SnapshotStage(_scene.Document));
            var result = id switch
            {
                LinkCadAction => LinkCad(command),
                RefreshCadAction => RefreshCad(),
                BindLookAction => BindLook(command),
                NewAction => NewStage(),
                SetModelStateAction => SetModelState(command),
                SetAnimationAction or SceneSessionActionIds.SetTime => SetAnimation(command),
                AddShotAction => AddShot(command),
                AddRailAction => AddRail(command),
                SetDurationAction => SetDuration(command),
                PlayAction => Play(),
                PauseAction => Pause(),
                SetEnvironmentAction => SetEnvironment(command),
                AttachEngineBurnsAction => AttachEngineBurns(command),
                SceneSessionActionIds.SaveRenderPng => RenderPublication(command),
                SaveGpuRenderPngAction => RenderGpuPublication(command),
                ExportGpuVideoAction => ExportGpuVideo(command),
                UndoAction => Undo(),
                RedoAction => Redo(),
                SceneSessionActionIds.Open => Open(command),
                SceneSessionActionIds.Save => Save(command),
                SceneSessionActionIds.Delete => DeleteSelection(),
                _ => AfterStageMutation(_scene.Execute(command)),
            };
            if (capture && !result.Ok)
                _history.DiscardLast();
            if (result.Ok && id is NewAction or SceneSessionActionIds.Open)
                _history.Clear();
            return result;
        }
        catch (Exception exception)
        {
            if (!_restoring && IsUndoable(id))
                _history.DiscardLast();
            return Fail(id, exception.Message);
        }
    }

    public AgentCommandResult Continue() => _scene.Continue();

    public void Subscribe() => _scene.Subscribe();

    public event Action<AgentDecisionEvent>? Decision
    {
        add => _scene.Decision += value;
        remove => _scene.Decision -= value;
    }

    public event Action<AgentChangedEvent>? Changed
    {
        add => _scene.Changed += value;
        remove => _scene.Changed -= value;
    }

    public event Action<AgentActionResultEvent>? ActionResult
    {
        add => _scene.ActionResult += value;
        remove => _scene.ActionResult -= value;
    }

    private AgentCommandResult NewStage()
    {
        _scene.ReplaceDocument(SceneDocument.CreateStage(), path: null);
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        _scene.NotifyChanged("open");
        return Ok(NewAction, "New empty stage.");
    }

    private AgentCommandResult Open(AgentCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Path))
            return Fail(SceneSessionActionIds.Open, "path required.");
        var doc = LoadStage(command.Path);
        _scene.ReplaceDocument(doc, command.Path);
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        _scene.NotifyChanged("open");
        return Ok(SceneSessionActionIds.Open, $"Opened {Path.GetFileName(command.Path)}.");
    }

    private AgentCommandResult RenderPublication(AgentCommand command)
    {
        if (RenderPublicationAsync is not { } render)
            return Fail(SceneSessionActionIds.SaveRenderPng, "Full publication rendering is not attached.");
        var saved = render(command.Path).GetAwaiter().GetResult();
        return saved
            ? Ok(SceneSessionActionIds.SaveRenderPng, command.Path ?? "Rendered full Cycles publication PNG.")
            : Fail(SceneSessionActionIds.SaveRenderPng, "Full Cycles publication rendering failed.");
    }

    private AgentCommandResult RenderGpuPublication(AgentCommand command)
    {
        if (RenderGpuPublicationAsync is not { } render)
            return Fail(SaveGpuRenderPngAction, "GPU companion rendering is not attached.");
        var saved = render(command.Path).GetAwaiter().GetResult();
        return saved
            ? Ok(SaveGpuRenderPngAction, command.Path ?? "Rendered GPU companion PNG.")
            : Fail(SaveGpuRenderPngAction, "GPU companion rendering failed.");
    }

    private AgentCommandResult ExportGpuVideo(AgentCommand command)
    {
        if (ExportGpuVideoAsync is not { } export)
            return Fail(ExportGpuVideoAction, "GPU companion video export is not attached.");
        var path = command.Path ?? command.Get("path");
        if (string.IsNullOrWhiteSpace(path))
            return Fail(ExportGpuVideoAction, "path required.");
        var fps = command.Count is > 0 ? command.Count.Value : 24;
        if (command.TryGetInt("fps", out var parsedFps) && parsedFps > 0)
            fps = parsedFps;
        var preset = command.Get("preset");
        try
        {
            var written = export(path, fps, preset).GetAwaiter().GetResult();
            return Ok(ExportGpuVideoAction, "Exported GPU companion " + written);
        }
        catch (Exception exception)
        {
            return Fail(ExportGpuVideoAction, exception.Message);
        }
    }

    private AgentCommandResult Save(AgentCommand command)
    {
        var path = command.Path ?? _scene.DocumentPath;
        if (string.IsNullOrWhiteSpace(path))
            return Fail(SceneSessionActionIds.Save, "path required.");
        SceneDocument.EnsureStage(_scene.Document);
        FourDStudioCommands.SaveStage(_scene.Document, path);
        _scene.RememberPath(path);
        _scene.NotifyChanged("save");
        return Ok(SceneSessionActionIds.Save, $"Saved {Path.GetFileName(path)}.");
    }

    private AgentCommandResult LinkCad(AgentCommand command)
    {
        var path = command.Path ?? command.Get("path");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return Fail(LinkCadAction, "linkcad requires an existing .cadjson path.");
        var linked = FourDStudioCommands.LinkCad(_scene.Document, path);
        _scene.ReplaceDocument(linked, _scene.DocumentPath);
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        return Ok(LinkCadAction, "Linked " + Path.GetFileName(path));
    }

    private AgentCommandResult RefreshCad()
    {
        var refreshed = FourDStudioCommands.RefreshCad(_scene.Document);
        _scene.ReplaceDocument(refreshed, _scene.DocumentPath);
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        return Ok(RefreshCadAction, "CAD models refreshed");
    }

    private AgentCommandResult BindLook(AgentCommand command)
    {
        var recipeId = command.Get("recipeId") ?? command.Value ?? command.Name;
        if (string.IsNullOrWhiteSpace(recipeId))
            return Fail(BindLookAction, "bindlook requires recipeId.");
        var targetId = ParseMeshId(command);
        FourDStudioCommands.BindLook(_scene.Document, targetId, recipeId);
        _scene.Evaluator.InvalidateLook();
        _scene.NotifyChanged("look");
        return Ok(BindLookAction, "Bound " + recipeId);
    }

    private AgentCommandResult SetModelState(AgentCommand command)
    {
        var stateId = command.Get("stateId") ?? command.Name;
        if (string.IsNullOrWhiteSpace(stateId))
            return Fail(SetModelStateAction, "stateId required.");
        if (!TryReadValue(command, out var value))
            return Fail(SetModelStateAction, "value required.");
        var nodeId = ParseNodeId(command);
        var model = _scene.Document.FindModel(nodeId) ?? _scene.Document.FindModelForNode(nodeId)
            ?? throw new InvalidOperationException("Select a linked model before setting state.");
        model.States ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        model.States[stateId] = value;
        RequestCadRefresh();
        _scene.CommitTime(_scene.CurrentTime);
        return Ok(SetModelStateAction, $"{stateId} = {value:0.###}");
    }

    private AgentCommandResult SetAnimation(AgentCommand command)
    {
        if (!TryReadTime(command, out var time))
            return Fail(SetAnimationAction, "time required.");
        EvaluateAnimation(time);
        return Ok(SetAnimationAction, $"animation = {time:0.###}s");
    }

    private AgentCommandResult AddShot(AgentCommand command)
    {
        if (!TryReadTime(command, out var time))
            time = _scene.CurrentTime;
        var cameras = ParseCameraIds(command);
        var shot = FourDStudioCommands.AddShot(_scene.Document, time, cameras);
        _scene.NotifyChanged("shot");
        return Ok(AddShotAction, shot.CameraIds.Count == 1
            ? $"Time segment at {shot.Time:0.00}s"
            : $"Multicam {shot.Layout} at {shot.Time:0.00}s");
    }

    private AgentCommandResult AddRail(AgentCommand command)
    {
        var nodeId = ParseRailNodeId(command);
        Guid? splineId = Guid.TryParse(command.TargetId ?? command.Get("targetId"), out var parsed) ? parsed : null;
        Guid? railId = Guid.TryParse(command.Get("rail") ?? command.SourceId, out var rail) ? rail : null;
        Guid? lookAtId = Guid.TryParse(command.Get("lookAt"), out var lookAt) ? lookAt : null;
        var align = command.TryGetBool("align", out var alignValue) ? alignValue : (bool?)null;
        FourDStudioCommands.PutNodeOnRail(_scene.Document, nodeId, splineId, railId, align, lookAtId);
        _scene.Evaluator.InvalidateWorlds();
        _scene.NotifyChanged("rail");
        return Ok(AddRailAction, railId is null ? "Node is on the rail." : "Node is on the path and bank rail.");
    }

    private AgentCommandResult Play()
    {
        PlayRequested?.Invoke();
        return Ok(PlayAction, $"playing from {_scene.CurrentTime:0.###}s");
    }

    private AgentCommandResult Pause()
    {
        PauseRequested?.Invoke();
        return Ok(PauseAction, $"paused at {_scene.CurrentTime:0.###}s");
    }

    private AgentCommandResult SetEnvironment(AgentCommand command)
    {
        var document = _scene.Document;
        document.Environment ??= new StageEnvironment();
        var skybox = command.Get("skybox") ?? command.Name ?? command.Value;
        if (!string.IsNullOrWhiteSpace(skybox))
            document.Environment.Skybox = skybox.Trim();
        if (float.TryParse(command.Get("sun"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sun))
            document.Environment.SunIntensity = sun;
        if (float.TryParse(command.Get("ambient"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ambient))
            document.Environment.AmbientIntensity = ambient;
        FourDStudioCommands.ApplyEnvironment(document, _scene.RenderSettings);
        _scene.NotifyChanged("environment");
        return Ok(SetEnvironmentAction, "Environment " + (document.Environment.Skybox ?? StageSkybox.Space));
    }

    private AgentCommandResult AttachEngineBurns(AgentCommand command)
    {
        Guid? modelId = Guid.TryParse(command.NodeId ?? command.Get("nodeId"), out var parsed) ? parsed : null;
        var added = FourDStudioCommands.AttachEngineBurns(_scene.Document, _scene.Evaluator, modelId);
        _scene.Evaluator.InvalidateWorlds();
        _scene.NotifyChanged("attachengineburns");
        return Ok(AttachEngineBurnsAction, $"Attached {added} engine burns.");
    }

    private AgentCommandResult SetDuration(AgentCommand command)
    {
        if (!TryReadTime(command, out var duration) && !TryReadValue(command, out duration))
            return Fail(SetDurationAction, "time required.");
        FourDStudioCommands.SetDuration(_scene.Document, duration);
        _scene.NotifyChanged("duration");
        return Ok(SetDurationAction, $"Duration {duration:0.00}s");
    }

    private void ApplyShotCamera(float time)
    {
        var frame = StageProgramResolver.Resolve(_scene.Document, time);
        if (frame.Cameras.Count == 0)
            return;
        var cameraId = frame.Cameras[0].Id;
        if (_scene.Document.ActiveCameraId != cameraId)
        {
            _scene.Document.ActiveCameraId = cameraId;
            _scene.NotifyChanged("setactivecamera");
        }

        _scene.RequestLookThrough();
    }

    private List<Guid> ParseCameraIds(AgentCommand command)
    {
        var raw = command.Get("cameras") ?? command.Value ?? command.Name;
        var ids = new List<Guid>();
        if (!string.IsNullOrWhiteSpace(raw))
        {
            foreach (var part in raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Guid.TryParse(part, out var id))
                    ids.Add(id);
            }
        }

        if (ids.Count == 0 && Guid.TryParse(command.NodeId, out var nodeId) && _scene.Document.Find(nodeId) is CameraNode)
            ids.Add(nodeId);
        if (ids.Count == 0 && _scene.Document.SelectionId is Guid selected && _scene.Document.Find(selected) is CameraNode)
            ids.Add(selected);
        if (ids.Count == 0 && _scene.Document.ActiveCameraId is Guid active)
            ids.Add(active);
        return ids;
    }

    private void RemapModelObject(AgentCommand command, string actionId)
    {
        if (actionId is not (
            SceneSessionActionIds.SetTransform
            or SceneSessionActionIds.SetVisible
            or SceneSessionActionIds.SetKeyframe
            or SceneSessionActionIds.SetFollow
            or SceneSessionActionIds.MoveSelection))
            return;

        Guid? id = Guid.TryParse(command.NodeId ?? command.Get("nodeId"), out var parsed) ? parsed : _scene.Document.SelectionId;
        if (id is not Guid nodeId)
            return;
        if (_scene.Document.Find(nodeId) is EmitterNode)
            return;
        var model = _scene.Document.FindModel(nodeId) ?? _scene.Document.FindModelForNode(nodeId);
        if (model is null)
            return;
        command.NodeId = model.GroupId.ToString();
    }

    private AgentCommandResult DeleteSelection()
    {
        if (_scene.Document.SelectionId is not Guid id)
            return Fail(SceneSessionActionIds.Delete, "Nothing selected.");
        var model = _scene.Document.FindModel(id);
        if (model is not null)
        {
            FourDStudioCommands.UnlinkModel(_scene.Document, model);
            _scene.Evaluator.InvalidateAll();
            _scene.NotifyChanged("unlink");
            return Ok(SceneSessionActionIds.Delete, "Removed " + model.Name + ".");
        }

        if (_scene.Document.Find(id) is not EmitterNode
            && _scene.Document.FindModelForNode(id) is not null)
            return Fail(SceneSessionActionIds.Delete, "Linked model parts stay in the CAD file. Delete the model to unlink it.");

        return AfterStageMutation(_scene.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Delete,
            NodeId = id.ToString(),
        }));
    }

    private AgentCommandResult AfterStageMutation(AgentCommandResult result)
    {
        if (result.Ok)
        {
            SceneDocument.EnsureStage(_scene.Document);
            StageFolders.Apply(_scene.Document);
        }

        return result;
    }

    private Guid ParseMeshId(AgentCommand command)
    {
        var raw = command.NodeId ?? command.Get("nodeId");
        if (Guid.TryParse(raw, out var id))
            return id;
        if (_scene.Document.SelectionId is Guid selected)
            return selected;
        var mesh = _scene.Document.Nodes.OfType<MeshNode>().FirstOrDefault()
            ?? throw new InvalidOperationException("Select a mesh before binding a look.");
        return mesh.Id;
    }

    private Guid ParseNodeId(AgentCommand command)
    {
        var raw = command.NodeId ?? command.Get("nodeId");
        if (Guid.TryParse(raw, out var id))
            return id;
        if (_scene.Document.SelectionId is Guid selected)
            return selected;
        throw new InvalidOperationException("Select a linked model.");
    }

    private Guid ParseCameraId(AgentCommand command)
    {
        var raw = command.NodeId ?? command.Get("nodeId");
        if (Guid.TryParse(raw, out var id) && _scene.Document.Find(id) is CameraNode)
            return id;
        if (_scene.Document.SelectionId is Guid selected && _scene.Document.Find(selected) is CameraNode)
            return selected;
        if (_scene.Document.ActiveCameraId is Guid active && _scene.Document.Find(active) is CameraNode)
            return active;
        throw new InvalidOperationException("Select a stage camera.");
    }

    private Guid ParseRailNodeId(AgentCommand command)
    {
        var raw = command.NodeId ?? command.Get("nodeId");
        if (Guid.TryParse(raw, out var id) && _scene.Document.Find(id) is not null)
        {
            var model = _scene.Document.FindModel(id) ?? _scene.Document.FindModelForNode(id);
            return model?.GroupId ?? id;
        }

        if (_scene.Document.SelectionId is Guid selected)
        {
            var model = _scene.Document.FindModel(selected) ?? _scene.Document.FindModelForNode(selected);
            return model?.GroupId ?? selected;
        }

        return ParseCameraId(command);
    }

    private static bool TryReadTime(AgentCommand command, out float time)
    {
        if (command.Distance is float distance)
        {
            time = distance;
            return true;
        }

        return float.TryParse(command.Get("time"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out time);
    }

    private static bool TryReadValue(AgentCommand command, out float value)
    {
        if (command.Distance is float distance)
        {
            value = distance;
            return true;
        }

        var raw = command.Value ?? command.Get("value");
        return float.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    static bool IsHeavy(string id) =>
        id is SceneSessionActionIds.Open
            or LinkCadAction
            or RefreshCadAction
            or SetModelStateAction
            or SceneSessionActionIds.SaveRenderPng
            or SaveGpuRenderPngAction
            or ExportGpuVideoAction;

    AgentCommandResult ExecuteHeavy(AgentCommand command, string id)
    {
        try
        {
            var capture = IsUndoable(id);
            if (capture)
                OnUi(() => _history.Push(FourDStudioCommands.SnapshotStage(_scene.Document)));
            var result = id switch
            {
                SceneSessionActionIds.Open => OpenOffUi(command),
                LinkCadAction => LinkCadOffUi(command),
                RefreshCadAction => RefreshCadOffUi(),
                SetModelStateAction => SetModelStateOffUi(command),
                SceneSessionActionIds.SaveRenderPng => RenderPublication(command),
                SaveGpuRenderPngAction => RenderGpuPublication(command),
                ExportGpuVideoAction => ExportGpuVideo(command),
                _ => OnUi(() => Execute(command)),
            };
            if (capture && !result.Ok)
                OnUi(_history.DiscardLast);
            if (result.Ok && id is SceneSessionActionIds.Open)
                OnUi(_history.Clear);
            return result;
        }
        catch (Exception exception)
        {
            if (IsUndoable(id))
                OnUi(_history.DiscardLast);
            return Fail(id, exception.Message);
        }
    }

    AgentCommandResult Undo()
    {
        var previous = _history.Undo(FourDStudioCommands.SnapshotStage(_scene.Document));
        if (previous is null)
            return Fail(UndoAction, "Nothing to undo.");
        return RestoreSnapshot(previous, UndoAction, "Undid the last stage edit.");
    }

    AgentCommandResult Redo()
    {
        var next = _history.Redo(FourDStudioCommands.SnapshotStage(_scene.Document));
        if (next is null)
            return Fail(RedoAction, "Nothing to redo.");
        return RestoreSnapshot(next, RedoAction, "Redid the last stage edit.");
    }

    AgentCommandResult RestoreSnapshot(string json, string action, string message)
    {
        _restoring = true;
        try
        {
            var restored = FourDStudioCommands.RestoreStage(json, _scene.Document);
            var evaluator = new SceneEvaluator();
            evaluator.Bind(restored);
            evaluator.Warm();
            _scene.ReplacePrepared(restored, _scene.DocumentPath, evaluator);
            FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
            return Ok(action, message);
        }
        finally
        {
            _restoring = false;
        }
    }

    static bool IsUndoable(string id) =>
        id is not (
            SceneSessionActionIds.SetTime
            or SetAnimationAction
            or PlayAction
            or PauseAction
            or SceneSessionActionIds.Save
            or SceneSessionActionIds.Open
            or NewAction
            or SceneSessionActionIds.Select
            or SceneSessionActionIds.SetActiveCamera
            or SceneSessionActionIds.DescribeScene
            or SceneSessionActionIds.Dump
            or SceneSessionActionIds.DumpAll
            or SceneSessionActionIds.DumpViewport
            or SceneSessionActionIds.DumpScene
            or SceneSessionActionIds.DumpMesh
            or SceneSessionActionIds.DumpWindow
            or SceneSessionActionIds.ExportVideo
            or SceneSessionActionIds.SaveRenderPng
            or SaveGpuRenderPngAction
            or ExportGpuVideoAction
            or SceneSessionActionIds.Fit
            or SceneSessionActionIds.Isolate
            or SceneSessionActionIds.ShowAll
            or UndoAction
            or RedoAction);

    static SceneDocument LoadStage(string path)
    {
        var doc = SceneSerializer.Load(path);
        SceneDocument.EnsureStage(doc);
        FourDStudioCommands.HydrateLinkedModels(doc);
        return doc;
    }

    AgentCommandResult OpenOffUi(AgentCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Path))
            return Fail(SceneSessionActionIds.Open, "path required.");
        var doc = LoadStage(command.Path);
        var evaluator = new SceneEvaluator();
        evaluator.Bind(doc);
        evaluator.Warm();
        return OnUi(() =>
        {
            _scene.ReplacePrepared(doc, command.Path, evaluator);
            FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
            _scene.NotifyChanged("open");
            return Ok(SceneSessionActionIds.Open, $"Opened {Path.GetFileName(command.Path)}.");
        });
    }

    AgentCommandResult LinkCadOffUi(AgentCommand command)
    {
        var path = command.Path ?? command.Get("path");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return Fail(LinkCadAction, "linkcad requires an existing .cadjson path.");
        var model = new StageModel
        {
            Name = Path.GetFileNameWithoutExtension(path),
            Path = Path.GetFullPath(path),
        };
        var prepared = FourDStudioCommands.PrepareModel(model);
        OnUi(() =>
        {
            var scene = _scene.Document;
            SceneDocument.EnsureStage(scene);
            var existing = scene.Models!.FirstOrDefault(candidate =>
                string.Equals(Path.GetFullPath(candidate.Path), model.Path, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                FourDStudioCommands.ApplyPreparedModel(scene, prepared with { Model = existing });
            }
            else
            {
                scene.Models.Add(prepared.Model);
                FourDStudioCommands.ApplyPreparedModel(scene, prepared);
            }

            FourDStudioCommands.FinishModelMutation(scene);
        });
        return InstallWarmed(LinkCadAction, "Linked " + Path.GetFileName(path));
    }

    AgentCommandResult InstallWarmed(string actionId, string message)
    {
        var document = OnUi(() => _scene.Document);
        var path = OnUi(() => _scene.DocumentPath);
        var evaluator = new SceneEvaluator();
        evaluator.Bind(document);
        evaluator.Warm();
        return OnUi(() =>
        {
            _scene.ReplacePrepared(document, path, evaluator);
            FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
            return Ok(actionId, message);
        });
    }

    AgentCommandResult RefreshCadOffUi()
    {
        var models = OnUi(() =>
            (_scene.Document.Models ?? []).Select(CloneModel).ToList());
        var prepared = new List<FourDStudioCommands.PreparedModel>();
        foreach (var model in models.Where(model => !string.IsNullOrWhiteSpace(model.Path) && File.Exists(model.Path)))
        {
            try
            {
                prepared.Add(FourDStudioCommands.PrepareModel(model));
            }
            catch (InvalidDataException)
            {
                // Keep the live meshes when a linked definition needs a fresh approval pin.
            }
        }

        OnUi(() => ApplyPreparedModels(prepared));
        return InstallWarmed(RefreshCadAction, "CAD models refreshed");
    }

    AgentCommandResult SetModelStateOffUi(AgentCommand command)
    {
        OnUi(() =>
        {
            var stateId = command.Get("stateId") ?? command.Name;
            if (string.IsNullOrWhiteSpace(stateId))
                throw new InvalidOperationException("stateId required.");
            if (!TryReadValue(command, out var value))
                throw new InvalidOperationException("value required.");
            var nodeId = ParseNodeId(command);
            var model = _scene.Document.FindModel(nodeId) ?? _scene.Document.FindModelForNode(nodeId)
                ?? throw new InvalidOperationException("Select a linked model before setting state.");
            model.States ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            model.States[stateId] = value;
        });
        RefreshCadOffUi();
        var stateName = command.Get("stateId") ?? command.Name ?? "state";
        var written = command.Get("value") ?? command.Value ?? "";
        return Ok(SetModelStateAction, $"{stateName} = {written}");
    }

    void RequestCadRefresh()
    {
        if (Interlocked.CompareExchange(ref _cadRefreshGate, 1, 0) != 0)
        {
            Interlocked.Exchange(ref _cadRefreshPending, 1);
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                do
                {
                    Interlocked.Exchange(ref _cadRefreshPending, 0);
                    RefreshCadOffUi();
                }
                while (Interlocked.Exchange(ref _cadRefreshPending, 0) == 1);
            }
            finally
            {
                Interlocked.Exchange(ref _cadRefreshGate, 0);
                if (Interlocked.Exchange(ref _cadRefreshPending, 0) == 1)
                    RequestCadRefresh();
            }
        });
    }

    void ApplyPreparedModels(IReadOnlyList<FourDStudioCommands.PreparedModel> prepared)
    {
        foreach (var item in prepared)
        {
            var live = _scene.Document.FindModel(item.Model.Id) ?? _scene.Document.Models?.FirstOrDefault(model => model.GroupId == item.Model.GroupId);
            if (live is null)
                continue;
            var placement = _scene.Document.Find(live.GroupId);
            FourDStudioCommands.ApplyPreparedModel(_scene.Document, item with
            {
                Model = live,
                Transform = placement?.Transform,
                Visible = placement?.Visible ?? true,
            });
        }

        FourDStudioCommands.FinishModelMutation(_scene.Document);
    }

    static StageModel CloneModel(StageModel model) => new()
    {
        Id = model.Id,
        Name = model.Name,
        Path = model.Path,
        GroupId = model.GroupId,
        Stamp = model.Stamp,
        EntityIds = [.. model.EntityIds],
        States = model.States is null ? null : new Dictionary<string, float>(model.States, StringComparer.OrdinalIgnoreCase),
    };

    private AgentCommandResult Ok(string actionId, string message) => new()
    {
        Ok = true,
        ActionId = actionId,
        Message = message,
        Snapshot = _scene.Snapshot(includeDocument: false),
    };

    private AgentCommandResult Fail(string actionId, string message) => new()
    {
        Ok = false,
        ActionId = actionId,
        Message = message,
        ErrorCode = "fourd",
        Snapshot = _scene.Snapshot(includeDocument: false),
    };

    private static AgentAction Action(string id, string summary, string parameters = "") => new()
    {
        Id = id,
        Label = summary,
        Summary = summary,
        Params = parameters,
        Enabled = true,
        SafetyClass = AgentSafetyClass.Mutate,
    };

    static bool NeedsUi() =>
        Application.Current is not null && !Dispatcher.UIThread.CheckAccess();

    static T OnUi<T>(Func<T> work)
    {
        if (!NeedsUi())
            return work();
        return Dispatcher.UIThread.Invoke(work);
    }

    static void OnUi(Action work) => OnUi(() =>
    {
        work();
        return 0;
    });
}
