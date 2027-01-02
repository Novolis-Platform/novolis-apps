namespace FourDStudio;

/// <summary>Bounded undo stack of slim stage snapshots.</summary>
internal sealed class FourDStudioHistory
{
    const int Limit = 24;
    readonly List<string> _undo = [];
    readonly List<string> _redo = [];

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    public void Push(string snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshot);
        _undo.Add(snapshot);
        if (_undo.Count > Limit)
            _undo.RemoveAt(0);
        _redo.Clear();
    }

    public void DiscardLast()
    {
        if (_undo.Count > 0)
            _undo.RemoveAt(_undo.Count - 1);
    }

    public string? Undo(string current)
    {
        if (_undo.Count == 0)
            return null;
        _redo.Add(current);
        var previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        return previous;
    }

    public string? Redo(string current)
    {
        if (_redo.Count == 0)
            return null;
        _undo.Add(current);
        var next = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        return next;
    }
}
