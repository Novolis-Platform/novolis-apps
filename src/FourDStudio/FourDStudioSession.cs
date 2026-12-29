using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Scene session plus CAD-link and look-bind commands for 4D Studio.</summary>
internal sealed class FourDStudioSession : IAgentHost
{
    public const string LinkCadAction = "linkcad";
    public const string RefreshCadAction = "refreshcad";
    public const string BindLookAction = "bindlook";
    public const string NewAction = "new";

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
            .. actions.Actions,
            Action(LinkCadAction, "Link a .cadjson document", "path"),
            Action(RefreshCadAction, "Refresh linked CAD tessellation"),
            Action(BindLookAction, "Bind a Visual recipe id to a mesh", "nodeId?; recipeId"),
        ];
        return actions;
    }

    public AgentCommandResult Execute(AgentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var id = (command.ActionId ?? string.Empty).Trim().ToLowerInvariant();
        try
        {
            return id switch
            {
                LinkCadAction => LinkCad(command),
                RefreshCadAction => RefreshCad(),
                BindLookAction => BindLook(command),
                NewAction => NewScene(),
                _ => _scene.Execute(command),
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

    private AgentCommandResult NewScene()
    {
        _scene.ReplaceDocument(SceneDocument.CreateEmpty(), path: null);
        return Ok(NewAction, "New empty scene.");
    }

    private AgentCommandResult LinkCad(AgentCommand command)
    {
        var path = command.Path ?? command.Get("path");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return Fail(LinkCadAction, "linkcad requires an existing .cadjson path.");
        var linked = FourDStudioCommands.LinkCad(_scene.Document, path);
        _scene.ReplaceDocument(linked, _scene.DocumentPath);
        return Ok(LinkCadAction, "Linked " + Path.GetFileName(path));
    }

    private AgentCommandResult RefreshCad()
    {
        var refreshed = FourDStudioCommands.RefreshCad(_scene.Document);
        _scene.ReplaceDocument(refreshed, _scene.DocumentPath);
        return Ok(RefreshCadAction, "CAD link refreshed");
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
