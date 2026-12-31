using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.Cad.Session;
using Novolis.Avalonia.Cad.Ui;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Rendering;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Math.Geometry;

namespace CadStudio;

/// <summary>Raylib walkabout rendering in its own window.</summary>
internal sealed class CadStudioWalkaboutWindow : Window
{
    public const string AgentPipe = "novolis-avalonia-agent-cad-walkabout";

    readonly CadDocumentSession _session;
    readonly CadSessionService _cad;
    readonly CadDraft3DViewport _preview;
    readonly CadStudioRenderSettings _render;
    readonly Image _image;
    readonly TextBlock _hud;
    readonly object _gate = new();
    AgentHost? _agent;
    Point? _pointer;
    Point? _press;
    bool _dragged;
    Thread? _thread;
    volatile bool _running;
    volatile bool _reload = true;
    volatile bool _sceneDirty = true;
    bool _placed;
    CadGpuRenderer? _renderer;
    CadCyclesResources? _resources;
    CadAreaLight[]? _lights;
    AmbientVolume[]? _volumes;
    string? _folder;
    IReadOnlyList<CadTourSolid> _solids = [];
    WriteableBitmap? _bitmap;
    byte[]? _pixels;
    Rgba32[]? _rgba;
    Rgba32[]? _present;
    Rgba32[]? _spare;
    int _uiBusy;
    volatile int _width = 1280;
    volatile int _height = 720;
    DateTime _lastTick = DateTime.UtcNow;
    DateTime _lastPreviewSync = DateTime.MinValue;
    Vector3 _postedEye;
    Vector3 _postedTarget;

    public CadStudioWalkaboutWindow(
        CadDocumentSession session,
        CadEditorSettings settings,
        CadSessionService cad,
        CadDraft3DViewport preview,
        CadStudioRenderSettings render)
    {
        _ = settings;
        _session = session;
        _cad = cad;
        _preview = preview;
        _render = render;
        Walk = new CadWalkCamera
        {
            FieldOfViewDegrees = render.CameraFov,
            EyeHeight = render.EyeHeight,
        };
        CadPreviewCamera.SeedWalk(Walk, preview.Orbit, render.CameraFov);
        Title = "Walkabout";
        Width = 1280;
        Height = 800;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);

        _image = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Focusable = true,
        };
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.None);
        AgentProperties.SetId(_image, "cad.studio.walkabout.viewport");
        _hud = new TextBlock
        {
            Margin = new Thickness(10, 8),
            Foreground = GraphicalProfile.TextBrush,
            Text = "Walkabout · click to select · drag to look · WASD walk · Space/C up/down · Shift faster · wheel speed",
        };
        AgentProperties.SetId(_hud, "cad.studio.walkabout.hud");
        Content = new DockPanel
        {
            LastChildFill = true,
            Children =
            {
                _hud,
                _image,
            },
        };
        DockPanel.SetDock(_hud, Dock.Top);
        BindInput();
        session.Changed += OnDocumentChanged;
        Opened += OnOpened;
        Closed += OnClosed;
        SizeChanged += (_, _) => RequestSize();
        _image.SizeChanged += (_, _) => RequestSize();
        LayoutUpdated += (_, _) => RequestSize();
    }

    public CadWalkCamera Walk { get; }

    public Size ViewportSize => new(Math.Max(2, _image.Bounds.Width), Math.Max(2, _image.Bounds.Height));

    public void ReleaseHost()
    {
        Walk.ClearKeys();
        StopLoop();
    }

    public void RestoreHost()
    {
        if (!IsVisible)
            return;
        Walk.ClearKeys();
        StartLoop();
        Activate();
        _image.Focus();
    }

    public void PlaceClear()
    {
        if (_solids.Count == 0)
            _solids = CadTourSolids.Remaining(_session.Document, clipY: _session.SliceTopY);
        Walk.PlaceClear(_solids);
    }

    void OnOpened(object? sender, EventArgs e)
    {
        PlaceBesideOwner();
        RequestSize();
        Dispatcher.UIThread.Post(RequestSize, DispatcherPriority.Loaded);
        _hud.Text = "Walkabout · preparing renderer";
        StartLoop();
        Activate();
        _image.Focus();
        if (AgentHost.IsEnabledByEnvironment())
            _agent = AgentHost.Attach(this, AgentPipe);
    }

    void OnClosed(object? sender, EventArgs e)
    {
        _session.Changed -= OnDocumentChanged;
        StopLoop();
        if (_agent is not null)
            _ = _agent.DisposeAsync();
        _agent = null;
    }

    void OnDocumentChanged()
    {
        if (!_session.LastChangeWasSelection)
        {
            _sceneDirty = true;
            _reload = true;
        }
    }

    void RequestSize()
    {
        if (_image.Bounds.Width < 2 || _image.Bounds.Height < 2)
            return;
        var scaling = RenderScaling;
        var width = Math.Max(64, (int)Math.Ceiling(_image.Bounds.Width * scaling));
        var height = Math.Max(64, (int)Math.Ceiling(_image.Bounds.Height * scaling));
        if (width == _width && height == _height)
            return;
        _width = width;
        _height = height;
        _reload = true;
    }

    void StartLoop()
    {
        if (_running)
            return;
        _running = true;
        _lastTick = DateTime.UtcNow;
        _thread = new Thread(RenderLoop)
        {
            IsBackground = true,
            Name = "CadStudioWalkabout",
        };
        _thread.Start();
    }

    void StopLoop()
    {
        _running = false;
        _thread?.Join();
        _thread = null;
    }

    void RenderLoop()
    {
        try
        {
            while (_running)
            {
                var now = DateTime.UtcNow;
                try
                {
                    DrawFrame();
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() => _hud.Text = "Walkabout render failed: " + ex.Message);
                    Thread.Sleep(250);
                }

                var remain = 16 - (int)(DateTime.UtcNow - now).TotalMilliseconds;
                if (remain > 0)
                    Thread.Sleep(remain);
            }
        }
        finally
        {
            DisposeRenderer();
        }
    }

    void DrawFrame()
    {
        var now = DateTime.UtcNow;
        var dt = (float)Math.Clamp((now - _lastTick).TotalSeconds, 0.001, 0.05);
        _lastTick = now;
        Walk.Tick(dt);

        EnsureRenderer();
        if (!_running)
            return;
        var renderer = _renderer;
        if (renderer is null || _pixels is null || _rgba is null || _present is null || _spare is null)
            return;

        var aspect = renderer.Width / (float)Math.Max(1, renderer.Height);
        var view = CadStudioCapture.CurrentViewCamera(Walk.Eye, Walk.Target, Walk.FieldOfViewDegrees, aspect, _solids);
        renderer.Draw(view, _pixels);
        CopyBottomUp(_pixels, _rgba, renderer.Width, renderer.Height);
        var width = renderer.Width;
        var height = renderer.Height;
        var eye = Walk.Eye;
        var lightingReady = renderer.LightingReady;
        if (Interlocked.CompareExchange(ref _uiBusy, 1, 0) == 0)
        {
            var rgba = _rgba;
            (_rgba, _present, _spare) = (_present, _spare, _rgba);
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    Present(rgba, width, height);
                    if ((Vector3.DistanceSquared(eye, _postedEye) > 1e-8f
                        || Vector3.DistanceSquared(Walk.Target, _postedTarget) > 1e-8f)
                        && (DateTime.UtcNow - _lastPreviewSync).TotalMilliseconds >= 200)
                    {
                        _postedEye = eye;
                        _postedTarget = Walk.Target;
                        _lastPreviewSync = DateTime.UtcNow;
                        _preview.ApplyWalkCamera(Walk);
                    }
                    _hud.Text = lightingReady
                        ? $"Walkabout · {width}×{height} · {eye.X:0.00}, {eye.Y:0.00}, {eye.Z:0.00} · click select · drag look · WASD walk"
                        : $"Walkabout · {width}×{height} · {eye.X:0.00}, {eye.Y:0.00}, {eye.Z:0.00} · lighting";
                }
                finally
                {
                    Volatile.Write(ref _uiBusy, 0);
                }
            }, DispatcherPriority.Render);
        }

        if (!lightingReady)
            renderer.CompleteLighting();
    }

    void EnsureRenderer()
    {
        var width = _width;
        var height = _height;
        if (!_reload && _renderer is { } live && live.Width == width && live.Height == height)
            return;

        if (!_running)
            return;
        DisposeRenderer();
        if (_sceneDirty || _resources is null || _lights is null || _folder is null || _volumes is null)
        {
            Dispatcher.UIThread.Post(() => _hud.Text = "Walkabout · preparing renderer");
            var prepared = CadStudioCapture.PrepareRaylib(_session.Document, solidIds: null, clipY: _session.SliceTopY);
            if (!_running)
                return;
            _resources = prepared.Resources;
            _lights = prepared.Lights;
            _folder = prepared.Folder;
            _volumes = prepared.Volumes;
            _solids = prepared.Resources.Solids;
            _sceneDirty = false;
        }

        if (!_running || _resources is null || _lights is null || _folder is null || _volumes is null)
            return;
        if (!_placed)
            _placed = true;
        var renderer = new CadGpuRenderer(_resources, _lights, _folder, width, height, _volumes, scale: 1, interactive: true);
        if (!_running)
        {
            renderer.Dispose();
            return;
        }

        _renderer = renderer;
        _pixels = new byte[checked(width * height * 4)];
        _rgba = new Rgba32[checked(width * height)];
        _present = new Rgba32[checked(width * height)];
        _spare = new Rgba32[checked(width * height)];
        _reload = false;
        var eye = Walk.Eye;
        Dispatcher.UIThread.Post(() =>
            _hud.Text = $"Walkabout · {eye.X:0.00}, {eye.Y:0.00}, {eye.Z:0.00} · WASD walk · mouse look · Space/C up/down · Shift faster · wheel speed");
    }

    void PlaceBesideOwner()
    {
        if (Owner is not Window owner)
            return;
        var screen = Screens.ScreenFromWindow(owner) ?? Screens.Primary;
        if (screen is null)
            return;
        var work = screen.WorkingArea;
        var x = owner.Position.X + (int)owner.Bounds.Width + 16;
        if (x + (int)Width > work.X + work.Width)
            x = owner.Position.X - (int)Width - 16;
        if (x < work.X)
            x = work.X + Math.Max(0, work.Width - (int)Width);
        var y = Math.Clamp(owner.Position.Y, work.Y, work.Y + Math.Max(0, work.Height - (int)Height));
        Position = new PixelPoint(x, y);
    }

    void DisposeRenderer()
    {
        lock (_gate)
        {
            _renderer?.Dispose();
            _renderer = null;
        }
    }

    void Present(Rgba32[] rgba, int width, int height)
    {
        if (!_running)
            return;
        RequestSize();
        if (_bitmap is null || _bitmap.PixelSize.Width != width || _bitmap.PixelSize.Height != height)
        {
            _bitmap = Rgba32Bitmap.CreateBitmap(width, height);
            _image.Source = _bitmap;
        }

        Rgba32Bitmap.CopyPixels(_bitmap, rgba, width, height);
        _image.InvalidateVisual();
    }

    static void CopyBottomUp(byte[] pixels, Rgba32[] rgba, int width, int height)
    {
        var dst = MemoryMarshal.AsBytes(rgba.AsSpan(0, width * height));
        var stride = width * 4;
        for (var y = 0; y < height; y++)
            pixels.AsSpan((height - 1 - y) * stride, stride).CopyTo(dst.Slice(y * stride, stride));
    }

    void BindInput()
    {
        AddHandler(KeyDownEvent, OnWalkKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnWalkKeyUp, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerWheelChanged += OnWheel;
        Deactivated += (_, _) => Walk.ClearKeys();
    }

    void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pointer = e.GetPosition(this);
        _press = _pointer;
        _dragged = false;
        Activate();
        _image.Focus();
        e.Pointer.Capture(this);
    }

    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pointer is null)
            return;
        var point = e.GetPosition(this);
        if (_press is { } press && (Math.Abs(point.X - press.X) > 3 || Math.Abs(point.Y - press.Y) > 3))
            _dragged = true;
        if (_dragged)
            Walk.Look((float)(point.X - _pointer.Value.X), (float)(point.Y - _pointer.Value.Y));
        _pointer = point;
    }

    void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var point = e.GetPosition(_image);
        var dragged = _dragged;
        _pointer = null;
        _press = null;
        _dragged = false;
        e.Pointer.Capture(null);
        if (!dragged)
            PickAt(point);
    }

    void PickAt(Point screen)
    {
        var size = ViewportSize;
        if (size.Width < 2 || size.Height < 2)
            return;
        var hit = CadPreviewPick.Hit(
            _session.Document,
            Walk.Eye,
            Walk.Target,
            Walk.FieldOfViewDegrees,
            size,
            screen,
            _session.SliceTopY);
        if (hit is null)
            return;
        _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Select,
            EntityId = hit.Id,
        });
        _hud.Text = $"Walkabout · selected {hit.Name ?? hit.Kind} · manipulate in Draft 3D";
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        Walk.Speed = Math.Clamp(Walk.Speed * (e.Delta.Y > 0 ? 1.12f : 0.89f), 0.6f, 40f);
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
        Walk.SetKey(key, down);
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
