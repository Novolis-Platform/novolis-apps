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

internal sealed class CadStudioKeys
{
    private readonly MainWindow _w;
    public CadStudioKeys(MainWindow window) => _w = window;

    public bool TryHandleTypedToolKey(KeyEventArgs e)
    {
        if (!_w._tools.IsDrawingTool)
            return false;
        if (e.Key == Key.Enter)
        {
            if (_w._tools.TryCommitActive())
            {
                _w.SyncCommandHint();
                _w._feedback.SetStatus(_w.DraftStatusLine());
                _w.InvalidateDraftViews();
                e.Handled = true;
                return true;
            }

            return TryApplyTypedTool(e);
        }
        if (e.Key == Key.Back)
            return TryBackspaceTypedTool(e);
        return TryAppendTypedTool(e);
    }

    bool TryApplyTypedTool(KeyEventArgs e)
    {
        if (!_w._tools.HasTypedInput)
            return false;
        if (!_w._tools.TryApplyTyped())
            _w._feedback.FlashError("Type a length, x,z, or width x depth.");
        RefreshTypedPrompt();
        _w.InvalidateDraftViews();
        e.Handled = true;
        return true;
    }

    bool TryBackspaceTypedTool(KeyEventArgs e)
    {
        if (!_w._tools.TryBackspaceTyped())
            return false;
        RefreshTypedPrompt();
        e.Handled = true;
        return true;
    }

    bool TryAppendTypedTool(KeyEventArgs e)
    {
        var ch = MainWindow.TypedChar(e);
        if (ch is null || !_w._tools.TryAppendTyped(ch.Value))
            return false;
        RefreshTypedPrompt();
        e.Handled = true;
        return true;
    }

    void RefreshTypedPrompt()
    {
        _w.SyncCommandHint();
        _w._feedback.SetStatus(_w.DraftStatusLine());
    }

    public static char? TypedChar(KeyEventArgs e)
    {
        if (e.Key == Key.D2 && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            return '@';
        if (e.Key is >= Key.D0 and <= Key.D9 && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
            return e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? null : (char)('0' + (e.Key - Key.D0));
        if (e.Key is >= Key.NumPad0 and <= Key.NumPad9)
            return (char)('0' + (e.Key - Key.NumPad0));
        return e.Key switch
        {
            Key.OemPeriod or Key.Decimal => '.',
            Key.OemComma => ',',
            Key.OemMinus or Key.Subtract => '-',
            Key.X => 'x',
            _ => null,
        };
    }

    public void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox or NumericUpDown)
            return;
        if (_w._walkabout && e.Key == Key.Escape)
        {
            _w.SetWalkabout(false);
            e.Handled = true;
            return;
        }

        if (_w.TryHandleDraftEscape(e))
            return;
        if (MainWindow.IsDraftWorkspace(_w._workspace) && _w.TryHandleTypedToolKey(e))
            return;
        if (_w.TryHandleDraftEditKeys(e))
            return;
        if (_w.TryHandleDraft3dViewKeys(e))
            return;
        if (_w.TryHandleDraftToolKeys(e))
            return;
        if (_w.TryHandleFileKeys(e))
            return;
        _w.TryHandleAxisLockKeys(e);
    }

    public bool TryHandleDraftEscape(KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !MainWindow.IsDraftWorkspace(_w._workspace))
            return false;
        if (_w._isolatePick is not null)
        {
            _w._isolatePick = null;
            _w._feedback.Flash("Isolate cancelled");
        }
        else
            _w._tools.Cancel();
        _w.SyncCommandHint();
        _w._feedback.SetStatus(_w.DraftStatusLine());
        e.Handled = true;
        return true;
    }

    public bool TryHandleDraftEditKeys(KeyEventArgs e)
    {
        if (_w._workspace == StudioWorkspace.Ship)
            return false;
        if (e.Key == Key.Delete)
        {
            _w.OnDelete();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                _w.OnRedo();
            else
                _w.OnUndo();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Y && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _w.OnRedo();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.D && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _w.ExecCad(CadSessionActionIds.Copy);
            e.Handled = true;
            return true;
        }

        return false;
    }

    public bool TryHandleDraft3dViewKeys(KeyEventArgs e)
    {
        if (_w._workspace != StudioWorkspace.Draft3D || e.KeyModifiers != KeyModifiers.None || _w._tools.HasTypedInput)
            return false;
        var view = MainWindow.StandardViewFromKey(e.Key);
        if (view is null)
            return false;
        _w.SetStandardView(view.Value);
        e.Handled = true;
        return true;
    }

    public static CadStandardView? StandardViewFromKey(Key key) =>
        key switch
        {
            Key.D1 or Key.NumPad1 => CadStandardView.Front,
            Key.D2 or Key.NumPad2 => CadStandardView.Back,
            Key.D3 or Key.NumPad3 => CadStandardView.Left,
            Key.D4 or Key.NumPad4 => CadStandardView.Right,
            Key.D5 or Key.NumPad5 => CadStandardView.Top,
            Key.D6 or Key.NumPad6 => CadStandardView.Bottom,
            Key.D0 or Key.NumPad0 => CadStandardView.Iso,
            _ => null,
        };

    public bool TryHandleDraftToolKeys(KeyEventArgs e)
    {
        if (!MainWindow.IsDraftWorkspace(_w._workspace) || e.KeyModifiers != KeyModifiers.None || _w._tools.HasTypedInput)
            return false;
        var tool = _w.DraftToolFromKey(e.Key);
        if (tool is null)
            return false;
        _w.ExecTool(tool);
        _w.StyleActiveTool();
        e.Handled = true;
        return true;
    }

    public string? DraftToolFromKey(Key key) =>
        key switch
        {
            Key.V => "select",
            Key.E => "move",
            Key.L when _w._workspace == StudioWorkspace.Draft2D => "line",
            Key.C when _w._workspace == StudioWorkspace.Draft2D => "circle",
            Key.A when _w._workspace == StudioWorkspace.Draft2D => "arc",
            Key.R when _w._workspace == StudioWorkspace.Draft2D => "rect",
            Key.P when _w._workspace == StudioWorkspace.Draft2D => "polyline",
            Key.S when _w._workspace == StudioWorkspace.Draft2D => "spline",
            Key.W when _w._workspace == StudioWorkspace.Draft2D => "wall",
            _ => null,
        };

    public bool TryHandleFileKeys(KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _ = _w.OnSaveAsAsync();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _w.OnSave();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _ = _w.OnNewAsync();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.O && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _ = _w.OnOpenAsync();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.F5)
        {
            _w.OnReload();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.F && !e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _w.FitActiveView();
            e.Handled = true;
            return true;
        }

        return false;
    }

    public void TryHandleAxisLockKeys(KeyEventArgs e)
    {
        if (!MainWindow.IsDraftWorkspace(_w._workspace) || e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return;
        var axis = MainWindow.AxisFromKey(e);
        if (axis is null)
            return;
        _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.SetAxisLock, Kind = axis });
        _w.SyncDraftOptionsUi();
        _w.InvalidateDraftViews();
        e.Handled = true;
    }

    public static string? AxisFromKey(KeyEventArgs e)
    {
        if (e.Key == Key.X)
            return "x";
        if (e.Key == Key.Y)
            return "y";
        if (e.Key == Key.Z && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            return "z";
        return null;
    }

}
