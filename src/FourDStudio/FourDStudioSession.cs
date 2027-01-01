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

    public AgentHello Hello() => _scene.Hello();

    public AgentSnapshot Snapshot() => _scene.Snapshot();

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
        ];
        return actions;
    }

    public AgentCommandResult Execute(AgentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var id = (command.ActionId ?? string.Empty).Trim().ToLowerInvariant();
        try
        {
            if (ModelingActions.Contains(id))
                return Fail(id, "4D Studio stages and renders models. Edit geometry in CAD Studio.");

            return id switch
            {
                LinkCadAction => LinkCad(command),
                RefreshCadAction => RefreshCad(),
                BindLookAction => BindLook(command),
                NewAction => NewStage(),
                SetModelStateAction => SetModelState(command),
                SetAnimationAction or SceneSessionActionIds.SetTime => SetAnimation(command),
                SceneSessionActionIds.Open => Open(command),
                SceneSessionActionIds.Save => Save(command),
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
        var meshId = ParseMeshId(command);
        FourDStudioCommands.BindLook(_scene.Document, meshId, recipeId);
        _scene.ReplaceDocument(_scene.Document, _scene.DocumentPath);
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
        _scene.ReplaceDocument(_scene.Document, _scene.DocumentPath);
        return Ok(SetModelStateAction, $"{stateId} = {written:0.###}");
    }

    private AgentCommandResult SetAnimation(AgentCommand command)
    {
        if (!TryReadTime(command, out var time))
            return Fail(SetAnimationAction, "time required.");
        var dirty = FourDStudioCommands.ApplyAnimation(_scene.Document, time);
        if (dirty)
            _scene.ReplaceDocument(_scene.Document, _scene.DocumentPath);
        var evaluated = _scene.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.SetTime,
            Distance = time,
        }.With("time", time));
        FourDStudioCommands.ApplyEnvironment(_scene.Document, _scene.RenderSettings);
        return evaluated.Ok
            ? Ok(SetAnimationAction, $"animation = {time:0.###}s")
            : evaluated;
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
        Snapshot = Snapshot(),
    };

    private AgentCommandResult Fail(string actionId, string message) => new()
    {
        Ok = false,
        ActionId = actionId,
        Message = message,
        ErrorCode = "fourd",
        Snapshot = Snapshot(),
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
