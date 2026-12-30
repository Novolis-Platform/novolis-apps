using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Raylib;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;

namespace CadStudio;

/// <summary>Raylib walkabout rendering in its own window.</summary>
internal sealed class CadStudioWalkaboutWindow : Window
{
    public const string AgentPipe = "novolis-avalonia-agent-cad-walkabout";

    readonly CadDocumentSession _session;
    readonly CadModelEvaluator _evaluator = new();
    AgentHost? _agent;
    Point? _pointer;

    public CadStudioWalkaboutWindow(CadDocumentSession session, CadEditorSettings settings)
    {
        _session = session;
        Title = "Walkabout";
        Width = 1280;
        Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);

        Renderer = new CadModelRenderer(session, settings)
        {
            Workspace = CadWorkspace.Preview,
            Walkabout = true,
            Evaluator = _evaluator,
        };
        Renderer.Walk.PlaceAtOrigin();
        Host = new RaylibHostControl { Focusable = true };
        Renderer.Bind(Host);
        AgentProperties.SetId(Host, "cad.studio.walkabout.viewport");
        Content = Host;
        BindInput();
        session.Changed += OnDocumentChanged;
        Opened += OnOpened;
        Closed += OnClosed;
    }

    public RaylibHostControl Host { get; }

    public CadModelRenderer Renderer { get; }

    public void ReleaseHost() => Host.SetHostActive(false);

    public void RestoreHost()
    {
        Host.SetHostActive(true);
        Host.EnsureHostStarted();
        Host.Focus();
    }

    void OnOpened(object? sender, EventArgs e)
    {
        Host.SetHostActive(true);
        Host.EnsureHostStarted();
        Host.Focus();
        if (AgentHost.IsEnabledByEnvironment())
            _agent = AgentHost.Attach(this, AgentPipe);
    }

    void OnClosed(object? sender, EventArgs e)
    {
        _session.Changed -= OnDocumentChanged;
        Host.SetHostActive(false);
        if (_agent is not null)
            _ = _agent.DisposeAsync();
        _agent = null;
    }

    void OnDocumentChanged()
    {
        if (!_session.LastChangeWasSelection)
            _evaluator.Invalidate();
        Host.RequestFrame();
    }

    void BindInput()
    {
        KeyDown += OnWalkKeyDown;
        KeyUp += OnWalkKeyUp;
        Host.PointerPressed += OnPointerPressed;
        Host.PointerMoved += OnPointerMoved;
        Host.PointerReleased += OnPointerReleased;
        Host.PointerWheelChanged += OnWheel;
        Host.KeyDown += OnWalkKeyDown;
        Host.KeyUp += OnWalkKeyUp;
        Host.LostFocus += (_, _) => Renderer.Walk.ClearKeys();
    }

    void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pointer = e.GetPosition(Host);
        Host.Focus();
        e.Pointer.Capture(Host);
    }

    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pointer is null)
            return;
        var point = e.GetPosition(Host);
        Renderer.Walk.Look((float)(point.X - _pointer.Value.X), (float)(point.Y - _pointer.Value.Y));
        _pointer = point;
    }

    void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pointer = null;
        e.Pointer.Capture(null);
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        Renderer.Zoom((float)e.Delta.Y);
        e.Handled = true;
    }

    void OnWalkKeyDown(object? sender, KeyEventArgs e) => SetWalkKey(e, down: true);

    void OnWalkKeyUp(object? sender, KeyEventArgs e) => SetWalkKey(e, down: false);

    void SetWalkKey(KeyEventArgs e, bool down)
    {
        if (e.Key == Key.Escape && down)
        {
            Close();
            e.Handled = true;
            return;
        }

        var key = WalkKey(e);
        if (key is null)
            return;
        Renderer.Walk.SetKey(key, down);
        e.Handled = true;
    }

    static string? WalkKey(KeyEventArgs e) =>
        e.Key switch
        {
            Key.W => "W",
            Key.A => "A",
            Key.S => "S",
            Key.D => "D",
            Key.Q => "Q",
            Key.E => "E",
            Key.C => "C",
            Key.Space => "Space",
            Key.LeftShift or Key.RightShift => "Shift",
            _ => null,
        };
}
