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

internal sealed class CadStudioIsolate
{
    private readonly MainWindow _w;
    public CadStudioIsolate(MainWindow window) => _w = window;

    public void SyncWorkingSetUi()
    {
        _w._syncingDraftUi = true;
        var inSet = _w._doc.InWorkingSet;
        var hasSelection = _w._doc.SelectedId is not null || _w._doc.SelectedIds.Count > 0;
        var spaceName = _w._doc.SelectedSpaceName;
        _w._workingSetBanner.IsVisible = inSet && MainWindow.IsDraftWorkspace(_w._workspace);
        if (inSet)
        {
            var mode = CadWorkFrame.IsLocal(_w._doc.Document) ? "Local space" : "Document space";
            var space = CadWorkFrame.SpaceOf(_w._doc.Document);
            var name = string.IsNullOrWhiteSpace(space) ? _w._doc.Document.Name : space;
            _w._workingSetLabel.Text = $"Isolation: {name}  ·  {mode}";
        }

        _w._localSpaceCheck.IsEnabled = inSet;
        _w._localSpaceCheck.IsChecked = !inSet || CadWorkFrame.IsLocal(_w._doc.Document);
        _w._commitWorkingSetBtn.IsEnabled = inSet;
        ToolTip.SetTip(_w._commitWorkingSetBtn, inSet
            ? "Write the isolated edits back into the model"
            : "No isolation is open");

        var subgraphTip = hasSelection ? "Edit the selected assembly in local space" : "Pick an assembly or part to isolate";
        _w._isolateSubgraphBtn.IsEnabled = true;
        _w._toolbarIsolateSubgraphBtn.IsEnabled = true;
        ToolTip.SetTip(_w._isolateSubgraphBtn, subgraphTip);
        ToolTip.SetTip(_w._toolbarIsolateSubgraphBtn, subgraphTip);

        var canIsolateSpace = !inSet && !string.IsNullOrWhiteSpace(spaceName);
        var spaceTip = inSet
            ? "Apply the current isolation first"
            : canIsolateSpace ? $"Isolate space {spaceName}" : "Pick a space or a member of a named space";
        _w._isolateSpaceBtn.IsEnabled = !inSet;
        _w._toolbarIsolateSpaceBtn.IsEnabled = !inSet;
        ToolTip.SetTip(_w._isolateSpaceBtn, spaceTip);
        ToolTip.SetTip(_w._toolbarIsolateSpaceBtn, spaceTip);
        _w._syncingDraftUi = false;
    }

    public void OnIsolateSubgraph()
    {
        if (_w._doc.SelectedId is null && _w._doc.SelectedIds.Count == 0)
        {
            _w.BeginIsolatePick("subgraph", "Pick an object to isolate");
            return;
        }

        _w.ExecuteIsolate(CadSessionActionIds.IsolateSubgraph);
    }

    public void OnIsolateSpace()
    {
        if (!_w._doc.Document.Entities.Any(entity => entity.Kind.Equals("space", StringComparison.OrdinalIgnoreCase)))
        {
            _w._feedback.FlashWarning("This document has no named spaces.");
            _w._feedback.SetStatus("This document has no named spaces.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_w._doc.SelectedSpaceName))
        {
            _w.BeginIsolatePick("space", "Pick a space or a member of a named space");
            return;
        }

        _w.ExecuteIsolate(CadSessionActionIds.IsolateSpace);
    }

    public void BeginIsolatePick(string kind, string hint)
    {
        _w._isolatePick = kind;
        _w.ExecTool("select");
        _w._feedback.Flash(hint);
        _w._commandBar.PromptLabel = hint;
        _w._commandBar.Placeholder = hint;
        _w._feedback.SetStatus(_w.DraftStatusLine());
    }

    public void TryCompleteIsolatePick()
    {
        if (_w._isolatePick is null)
            return;

        if (_w._isolatePick == "subgraph" && (_w._doc.SelectedId is not null || _w._doc.SelectedIds.Count > 0))
        {
            _w._isolatePick = null;
            _w.ExecuteIsolate(CadSessionActionIds.IsolateSubgraph);
            return;
        }

        if (_w._isolatePick == "space" && !string.IsNullOrWhiteSpace(_w._doc.SelectedSpaceName))
        {
            _w._isolatePick = null;
            _w.ExecuteIsolate(CadSessionActionIds.IsolateSpace);
        }
    }

    public void ExecuteIsolate(string actionId)
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = actionId, Mode = "local" });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._feedback.Flash(result.Message);
        }

        _w.RefreshTitle();
    }

    public void OnIncludeSupport()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.IncludeSupport });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._feedback.Flash(result.Message);
        }

        _w.RefreshTitle();
    }

    public void OnCommitWorkingSet()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.CommitWorkingSet });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._feedback.Flash(result.Message);
        }

        _w.RefreshTitle();
    }

    public async void OnLeaveWorkingSet() => await OnLeaveWorkingSetAsync();

    public void OnLeaveWorkingSet(bool confirm) => _ = OnLeaveWorkingSetAsync(confirm);

    public async Task OnLeaveWorkingSetAsync(bool confirm = true)
    {
        if (!_w._doc.InWorkingSet)
            return;
        if (confirm && _w._doc.IsDirty)
        {
            var choice = await _w.AskChoiceAsync(
                "Leave isolation",
                "Unapplied isolation edits will be discarded. This is not a git commit.",
                "Leave isolation",
                "Apply to model",
                "Cancel");
            if (choice == 2)
                return;
            if (choice == 1)
            {
                _w.OnCommitWorkingSet();
                return;
            }
        }

        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.LeaveWorkingSet });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._feedback.Flash(result.Message);
        }

        _w.RefreshTitle();
    }

}
