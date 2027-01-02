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

    public FourDStudioSession(SceneSessionService scene)
    {
        _scene = scene;
    }

    public SceneSessionService Scene => _scene;

    public event Action? PlayRequested;
    public event Action? PauseRequested;

    public AgentHello Hello() => _scene.Hello();

    public AgentSnapshot Snapshot() => _scene.Snapshot();

    public void EvaluateAnimation(float time, bool refreshModels = true, bool present = true)
    {
        var dirty = FourDStudioCommands.ApplyAnimation(_scene.Document, time, refreshModels);
        if (dirty && refreshModels)
        {
            _scene.Evaluator.InvalidateAll();
            _scene.NotifyChanged("state");
        }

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
            .. actions.Actions.Where(action => !ModelingActions.Contains(action.Id)),
            Action(LinkCadAction, "Link a .cadjson model onto the stage", "path"),
            Action(RefreshCadAction, "Refresh linked CAD models"),
            Action(BindLookAction, "Bind a Visual recipe id to a mesh", "nodeId?; recipeId"),
            Action(SetModelStateAction, "Set a linked model state such as hatch open or lamp intensity", "nodeId?; stateId; value"),
            Action(SetAnimationAction, "Evaluate stage animation at time", "time"),
            Action(AddShotAction, "Add a camera cut or multicam shot to the scene program", "time?; cameras"),
            Action(AddRailAction, "Put a camera on a path rail that keeps moving", "nodeId?; targetId?"),
            Action(SetDurationAction, "Set stage duration and keep rail cameras traveling for the full length", "time"),
            Action(PlayAction, "Play the stage animation from the current time"),
            Action(PauseAction, "Pause stage animation playback"),
        ];
        return actions;
    }

    public AgentCommandResult Execute(AgentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Dispatcher.UIThread.CheckAccess())
            return Dispatcher.UIThread.Invoke(() => Execute(command));
        var id = (command.ActionId ?? string.Empty).Trim().ToLowerInvariant();
        try
        {
            if (ModelingActions.Contains(id))
                return Fail(id, "4D Studio stages and renders models. Edit geometry in CAD Studio.");

            RemapModelObject(command, id);
            return id switch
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
                SceneSessionActionIds.Open => Open(command),
                SceneSessionActionIds.Save => Save(command),
                SceneSessionActionIds.Delete => DeleteSelection(),
                _ => AfterStageMutation(_scene.Execute(command)),
            };
        }
        catch (Exception exception)
        {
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
        return Ok(NewAction, "New empty stage.");
    }

    private AgentCommandResult Open(AgentCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Path))
            return Fail(SceneSessionActionIds.Open, "path required.");
        var doc = SceneSerializer.Load(command.Path);
        SceneDocument.EnsureStage(doc);
        _scene.ReplaceDocument(doc, command.Path);
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        return Ok(SceneSessionActionIds.Open, $"Opened {Path.GetFileName(command.Path)}.");
    }

    private AgentCommandResult Save(AgentCommand command)
    {
        var path = command.Path ?? _scene.DocumentPath;
        if (string.IsNullOrWhiteSpace(path))
            return Fail(SceneSessionActionIds.Save, "path required.");
        SceneDocument.EnsureStage(_scene.Document);
        return _scene.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Save,
            Path = path,
        });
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
        var written = FourDStudioCommands.SetModelState(_scene.Document, nodeId, stateId, value);
        var time = _scene.CurrentTime;
        _scene.Evaluator.InvalidateAll();
        _scene.NotifyChanged("state");
        _scene.CommitTime(time);
        return Ok(SetModelStateAction, $"{stateId} = {written:0.###}");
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
        var cameraId = ParseCameraId(command);
        Guid? splineId = Guid.TryParse(command.TargetId ?? command.Get("targetId"), out var parsed) ? parsed : null;
        FourDStudioCommands.PutCameraOnRail(_scene.Document, cameraId, splineId);
        _scene.Evaluator.InvalidateWorlds();
        _scene.NotifyChanged("rail");
        return Ok(AddRailAction, "Camera is on the rail.");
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
            or SceneSessionActionIds.MoveSelection))
            return;

        Guid? id = Guid.TryParse(command.NodeId ?? command.Get("nodeId"), out var parsed) ? parsed : _scene.Document.SelectionId;
        if (id is not Guid nodeId)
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

        if (_scene.Document.FindModelForNode(id) is not null)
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
}
