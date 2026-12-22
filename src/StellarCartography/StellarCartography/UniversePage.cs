using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Novolis.Astro.Abstractions;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.StarMap;

namespace StellarCartography;

/// <summary>Name a star, say what it is, save it, and send that file to the books repository.</summary>
public sealed class UniversePage : UserControl
{
    readonly UniverseStore _store;
    readonly GitHubUniverseSync _sync;
    readonly StarMapControl _map = new() { ShowLabels = true };
    readonly TextBlock _status;
    readonly TextBox _search = new() { PlaceholderText = "Catalog name or id" };
    readonly TextBlock _selected = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox _fiction = new() { PlaceholderText = "What you call it" };
    readonly TextBox _note = new() { PlaceholderText = "Note", AcceptsReturn = true, MinHeight = 64 };
    readonly ComboBox _kind = new();
    readonly ComboBox _catalog = new();
    readonly StackPanel _hits = new() { Spacing = 2 };
    readonly StackPanel _decided = new() { Spacing = 2 };
    readonly Grid _body = new();
    readonly List<Control> _desktopOnlyActions = [];
    readonly StackPanel _insets = new()
    {
        Orientation = Orientation.Vertical,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(12),
        Spacing = 8,
    };
    readonly Expander _mobileActions = new()
    {
        Header = "Sync & import",
        IsExpanded = false,
        HorizontalAlignment = HorizontalAlignment.Left,
    };
    readonly WrapPanel _mobileSync = new() { Orientation = Orientation.Horizontal };
    readonly WrapPanel _desktopViews = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel _mobileViewRow = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
    };
    readonly Expander _mobileMapControls = new()
    {
        Header = "Map controls",
        IsExpanded = false,
        HorizontalAlignment = HorizontalAlignment.Left,
    };
    readonly WrapPanel _mobileMapButtons = new() { Orientation = Orientation.Horizontal };
    readonly ComboBox _mobileViewPicker = new() { MinWidth = 180 };
    readonly CheckBox _multiSelect = new() { Content = "Multi-select" };
    readonly Expander _routesExpander = new() { IsExpanded = false };
    readonly TextBox _routeName = new() { PlaceholderText = "Route name" };
    readonly ComboBox _routeFrom = new() { IsTextSearchEnabled = true, MaxDropDownHeight = 360 };
    readonly ComboBox _routeTo = new() { IsTextSearchEnabled = true, MaxDropDownHeight = 360 };
    readonly NumericUpDown _maximumRouteHop = new()
    {
        Minimum = 1,
        Maximum = 100,
        Increment = 1,
        Value = 10,
        FormatString = "0.0",
    };
    readonly TextBlock _routeReadout = new() { TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _savedRoutes = new() { Spacing = 2 };
    readonly TextBlock _hint;
    readonly Border _mapHost;
    readonly Border _editor;
    readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    readonly UniverseMiniMap _overview = new() { Caption = "Chart", ShowViewport = true, Width = 220, Height = 132 };
    readonly UniverseMiniMap _selectionMap = new() { Caption = "Selection", ShowViewport = false, Width = 220, Height = 132 };
    readonly Button _perspectiveButton;
    readonly Button _isometricButton;
    readonly Button _galacticButton;
    readonly Button _localButton;
    readonly Button _corewardButton;
    readonly Button _spinwardButton;
    Button? _turnLeftButton;
    Button? _turnRightButton;
    Button? _tiltUpButton;
    Button? _tiltDownButton;
    UniverseDocument _document;
    CartographyProject _project;
    string? _selectedId;
    UniverseViewKind _view = UniverseViewKind.Perspective;
    CartographyProjection _projection = CartographyProjection.LocalPlane;
    double _yaw = 0.6;
    double _pitch = 0.55;
    double _cameraDistance = 400;
    bool _draggingOrbit;
    bool _pendingExtend;
    Point _orbitPointer;
    bool _busy;
    bool _wide;
    bool _offeredWideCatalog;
    bool _updatingViewPicker;
    RoutePointOption[] _routeOptions = [];
    CartographyRouteResult? _plannedRoute;
    readonly Dictionary<int, Point> _mapTouches = [];
    double _pinchStartScale;
    double _pinchStartDistance;
    double _pinchAnchorX;
    double _pinchAnchorY;
    bool _touchPinching;
    bool _touchMoved;

    public UniversePage(UniverseStore store, GitHubUniverseSync sync)
    {
        _store = store;
        _sync = sync;
        _document = store.Load();
        _project = UniverseChart.Open(_document);
        _status = new TextBlock
        {
            Text = StatusLine(),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
        };
        GraphicalProfileBinding.Bind(_status, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        _hint = Muted("Drag the map to explore. Pinch to zoom; tap a star to select it.");
        foreach (var view in new[]
        {
            "3D",
            "Isometric",
            "Galactic plane",
            "Local plane",
            "Coreward elevation",
            "Spinward elevation",
        })
            _mobileViewPicker.Items.Add(view);
        _mobileViewPicker.SelectionChanged += (_, _) =>
        {
            if (_updatingViewPicker || _mobileViewPicker.SelectedIndex < 0)
                return;
            SetView((UniverseViewKind)_mobileViewPicker.SelectedIndex);
        };
        foreach (var kind in Enum.GetValues<CartographyStarKind>())
            _kind.Items.Add(kind.ToString());
        _kind.SelectedIndex = 0;
        foreach (var volume in new[] { "150pc", "250pc", "500pc" })
            _catalog.Items.Add(volume);
        _catalog.SelectedItem = _document.Catalog;
        _catalog.SelectionChanged += (_, _) => ChangeCatalog();
        UpdateRouteOptions();
        _perspectiveButton = ViewButton("3D", () => SetView(UniverseViewKind.Perspective));
        _isometricButton = ViewButton("Isometric", () => SetView(UniverseViewKind.Isometric));
        _galacticButton = ViewButton("Galactic plane", () => SetView(UniverseViewKind.GalacticPlane));
        _localButton = ViewButton("Local plane", () => SetView(UniverseViewKind.LocalPlane));
        _corewardButton = ViewButton("Coreward elevation", () => SetView(UniverseViewKind.CorewardElevation));
        _spinwardButton = ViewButton("Spinward elevation", () => SetView(UniverseViewKind.SpinwardElevation));
        MarkViews();
        _map.CameraChanged += (_, _) => SyncOverview();
        _overview.CenterRequested += (x, y) => _map.SetCamera(x, y, _map.Scale);
        _selectionMap.CenterRequested += (x, y) => _map.SetCamera(x, y, _map.Scale);

        var stage = new Grid();
        stage.Children.Add(_map);
        _insets.Children.Add(_overview);
        _insets.Children.Add(_selectionMap);
        stage.Children.Add(_insets);
        _mapHost = new Border
        {
            Margin = new Thickness(8, 0, 8, 8),
            BorderThickness = new Thickness(1),
            Child = stage,
        };
        GraphicalProfileBinding.Bind(_mapHost, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        _editor = new Border
        {
            Child = new ScrollViewer { Content = Form() },
        };
        GraphicalProfileBinding.Bind(_editor, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        FontFamily = GraphicalProfile.BodyFont;
        Content = Build();
        SizeChanged += (_, e) => OnSizeChanged(e.NewSize.Width);
        RefreshMap(fit: true);
        RefreshDecided();
        RefreshSavedRoutes();
    }

    Control Build()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        root.Children.Add(Bar());
        ApplyLayout(wide: true);
        Grid.SetRow(_body, 1);
        root.Children.Add(_body);
        _map.StarSelected += OnStarSelected;
        _map.AddHandler(InputElement.PointerPressedEvent, OnMapPressed, RoutingStrategies.Tunnel);
        _map.AddHandler(InputElement.PointerMovedEvent, OnMapMoved, RoutingStrategies.Tunnel);
        _map.AddHandler(InputElement.PointerReleasedEvent, OnMapReleased, RoutingStrategies.Tunnel);
        return root;
    }

    void OnSizeChanged(double width)
    {
        if (width <= 0)
            return;
        var wide = width >= 960;
        ApplyLayout(wide);
        if (wide && !_offeredWideCatalog && _document.Places.Count == 0 && _document.Catalog == "150pc")
        {
            _offeredWideCatalog = true;
            _catalog.SelectedItem = "500pc";
        }
    }

    void ApplyLayout(bool wide)
    {
        if (_body.Children.Count > 0 && _wide == wide)
            return;
        _wide = wide;
        _body.Children.Clear();
        _body.RowDefinitions.Clear();
        _body.ColumnDefinitions.Clear();
        if (wide)
        {
            _body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(320)));
            _mapHost.Margin = new Thickness(8, 0, 8, 8);
            _editor.Margin = new Thickness(0, 0, 8, 8);
            _editor.BorderThickness = new Thickness(1, 0, 0, 0);
            Grid.SetColumn(_mapHost, 0);
            Grid.SetRow(_mapHost, 0);
            Grid.SetColumn(_editor, 1);
            Grid.SetRow(_editor, 0);
        }
        else
        {
            _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star), MinHeight = 300 });
            _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star), MinHeight = 260 });
            _mapHost.Margin = new Thickness(8, 0, 8, 8);
            _editor.Margin = new Thickness(0);
            _editor.BorderThickness = new Thickness(0, 1, 0, 0);
            Grid.SetColumn(_mapHost, 0);
            Grid.SetRow(_mapHost, 0);
            Grid.SetColumn(_editor, 0);
            Grid.SetRow(_editor, 1);
        }

        _body.Children.Add(_mapHost);
        _body.Children.Add(_editor);
        ApplyResponsiveChrome(wide);
    }

    Control Bar()
    {
        var bar = new StackPanel { Spacing = 8, Margin = new Thickness(12, 8) };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Title("Universe"));
        row.Children.Add(_catalog);
        row.Children.Add(Action("Save", _ => Save()));
        AddDesktopAction(row, Action("Sign in", async _ => await Run(() => _sync.SignInAsync(CancellationToken.None), "Signed in.")));
        AddDesktopAction(row, Action("Pull", async _ => await Pull()));
        AddDesktopAction(row, Action("Push", async _ => await Push()));
        AddDesktopAction(row, Action("Import books", _ => ImportBooks()));
        bar.Children.Add(row);
        _desktopViews.Children.Add(_perspectiveButton);
        _desktopViews.Children.Add(_isometricButton);
        _desktopViews.Children.Add(_galacticButton);
        _desktopViews.Children.Add(_localButton);
        _desktopViews.Children.Add(_corewardButton);
        _desktopViews.Children.Add(_spinwardButton);
        bar.Children.Add(_desktopViews);

        _mobileSync.Children.Add(Action("Sign in", async _ => await Run(() => _sync.SignInAsync(CancellationToken.None), "Signed in.")));
        _mobileSync.Children.Add(Action("Pull", async _ => await Pull()));
        _mobileSync.Children.Add(Action("Push", async _ => await Push()));
        _mobileSync.Children.Add(Action("Import books", _ => ImportBooks()));
        _mobileActions.Content = _mobileSync;
        bar.Children.Add(_mobileActions);

        _mobileViewRow.Children.Add(Label("View"));
        _mobileViewRow.Children.Add(_mobileViewPicker);
        bar.Children.Add(_mobileViewRow);
        bar.Children.Add(MapControls());
        bar.Children.Add(_hint);
        bar.Children.Add(_status);
        return bar;
    }

    Control MapControls()
    {
        _mobileMapButtons.Children.Add(TouchAction("Zoom −", _ => ZoomMap(1 / 1.25)));
        _mobileMapButtons.Children.Add(TouchAction("Zoom +", _ => ZoomMap(1.25)));
        _mobileMapButtons.Children.Add(TouchAction("Fit", _ => FitMap()));
        _turnLeftButton = TouchAction("Turn ◀", _ => TurnMap(-0.25));
        _turnRightButton = TouchAction("Turn ▶", _ => TurnMap(0.25));
        _tiltUpButton = TouchAction("Tilt ▲", _ => TiltMap(0.18));
        _tiltDownButton = TouchAction("Tilt ▼", _ => TiltMap(-0.18));
        _mobileMapButtons.Children.Add(_turnLeftButton);
        _mobileMapButtons.Children.Add(_turnRightButton);
        _mobileMapButtons.Children.Add(_tiltUpButton);
        _mobileMapButtons.Children.Add(_tiltDownButton);
        _mobileMapControls.Content = _mobileMapButtons;
        return _mobileMapControls;
    }

    static Button TouchAction(string label, Action<KeyModifiers> click)
    {
        var button = Action(label, click);
        button.MinHeight = 44;
        button.MinWidth = 82;
        return button;
    }

    void AddDesktopAction(WrapPanel row, Control action)
    {
        _desktopOnlyActions.Add(action);
        row.Children.Add(action);
    }

    void ApplyResponsiveChrome(bool wide)
    {
        foreach (var action in _desktopOnlyActions)
            action.IsVisible = wide;
        _desktopViews.IsVisible = wide;
        _mobileActions.IsVisible = !wide;
        _mobileViewRow.IsVisible = !wide;
        _mobileMapControls.IsVisible = !wide;
        _insets.IsVisible = wide;
        _hint.Text = wide
            ? "Right-drag turns the view. 3D also tilts, and nearer stars grow. Ctrl+click adds a star."
            : "Drag the map to explore. Pinch to zoom; use the map controls for a precise view.";
        UpdateMapControls();
    }

    void UpdateMapControls()
    {
        if (_turnLeftButton is null
            || _turnRightButton is null
            || _tiltUpButton is null
            || _tiltDownButton is null)
            return;

        var spatial = Spatial;
        _turnLeftButton.IsVisible = spatial;
        _turnRightButton.IsVisible = spatial;
        var perspective = _view == UniverseViewKind.Perspective;
        _tiltUpButton.IsVisible = perspective;
        _tiltDownButton.IsVisible = perspective;
    }

    StackPanel Form()
    {
        var form = new StackPanel { Margin = new Thickness(12), Spacing = 8 };
        form.Children.Add(Label("Find a star"));
        var searchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _search.Width = 200;
        searchRow.Children.Add(_search);
        searchRow.Children.Add(Action("Search", _ => Search()));
        form.Children.Add(searchRow);
        form.Children.Add(_hits);
        var selectionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        selectionRow.Children.Add(_multiSelect);
        selectionRow.Children.Add(Action("Clear selection", _ => ClearSelection()));
        form.Children.Add(selectionRow);
        form.Children.Add(Label("This place"));
        form.Children.Add(_selected);
        form.Children.Add(_fiction);
        form.Children.Add(_kind);
        form.Children.Add(_note);
        form.Children.Add(Action("Remember this", _ => Remember()));
        form.Children.Add(RoutesForm());
        form.Children.Add(Label("Decided"));
        form.Children.Add(_decided);
        return form;
    }

    Control RoutesForm()
    {
        var body = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(12, 0, 12, 8),
        };
        body.Children.Add(Muted("Plan a shortest path between two stars. Select two stars with Multi-select to seed the endpoints."));
        body.Children.Add(Label("Route name (optional)"));
        body.Children.Add(_routeName);
        body.Children.Add(Label("From"));
        body.Children.Add(_routeFrom);
        body.Children.Add(Label("To"));
        body.Children.Add(_routeTo);
        body.Children.Add(Label("Maximum hop (ly)"));
        body.Children.Add(_maximumRouteHop);
        var routeButtons = new WrapPanel { Orientation = Orientation.Horizontal };
        routeButtons.Children.Add(Action("Plan route", _ => PlanRoute()));
        routeButtons.Children.Add(Action("Save route", _ => SaveRoute()));
        routeButtons.Children.Add(Action("Clear", _ => ClearRoute()));
        body.Children.Add(routeButtons);
        GraphicalProfileBinding.Bind(_routeReadout, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _routeReadout.FontSize = 12;
        _routeReadout.Text = "No route selected.";
        body.Children.Add(_routeReadout);
        body.Children.Add(Label("Saved routes"));
        body.Children.Add(_savedRoutes);
        _routesExpander.Content = body;
        UpdateRoutesHeader();
        return _routesExpander;
    }

    void Search()
    {
        _hits.Children.Clear();
        var query = (_search.Text ?? "").Trim();
        if (query.Length == 0)
            return;
        var matches = _project.Stars
            .Where(star => star.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || star.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(12)
            .ToArray();
        if (matches.Length == 0)
        {
            _hits.Children.Add(Muted("No catalog star matches."));
            return;
        }

        foreach (var star in matches)
        {
            var id = star.Id;
            _hits.Children.Add(Action(star.Name + "  " + star.Id, modifiers => Select(id, modifiers)));
        }

        RefreshMap(fit: false);
    }

    void Select(string id, KeyModifiers modifiers)
    {
        var extend = _multiSelect.IsChecked == true
            || modifiers.HasFlag(KeyModifiers.Control)
            || modifiers.HasFlag(KeyModifiers.Shift);
        UniverseSelection.Apply(_selectedIds, id, extend);
        if (!_selectedIds.Contains(id))
            id = _selectedIds.FirstOrDefault() ?? "";
        if (id.Length == 0)
        {
            _selectedId = null;
            _selected.Text = "Nothing selected.";
            _map.SelectedId = null;
            RefreshMap(fit: false);
            return;
        }

        _selectedId = id;
        var star = _project.Stars.FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        if (star is null)
            return;
        var place = _document.Find(id);
        _selected.Text = _selectedIds.Count > 1
            ? star.Name + "\n" + _selectedIds.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " selected. Kind and note apply to all."
            : star.Name + "\nCatalog id " + star.Id;
        if (_selectedIds.Count == 1)
        {
            _fiction.Text = place?.FictionName ?? "";
            _note.Text = place?.Note ?? "";
            _kind.SelectedItem = place?.Kind ?? star.Kind.ToString();
        }

        _map.SelectedId = id;
        RefreshMap(fit: false);
    }

    void OnStarSelected(string id)
    {
        var extend = _pendingExtend;
        _pendingExtend = false;
        Dispatcher.UIThread.Post(() => Select(id, extend ? KeyModifiers.Control : KeyModifiers.None));
    }

    void Remember()
    {
        if (_selectedIds.Count == 0)
        {
            SetStatus("Select a star first.");
            return;
        }

        if (_selectedIds.Count == 1)
            RememberOne(_selectedIds.First());
        else
            RememberMany();
    }

    void ClearSelection()
    {
        _selectedIds.Clear();
        _selectedId = null;
        _map.SelectedId = null;
        _selected.Text = "Nothing selected.";
        RefreshMap(fit: false);
        SetStatus("Selection cleared. " + StatusLine());
    }

    void RememberOne(string id)
    {
        var star = _project.Stars.First(candidate => string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        var kind = ChosenKind();
        var place = UniverseChart.Capture(star, _fiction.Text ?? "", kind, _note.Text ?? "", waypoint: _document.Find(star.Id)?.Waypoint == true);
        if (string.IsNullOrWhiteSpace(place.FictionName) && kind == CartographyStarKind.Star && string.IsNullOrWhiteSpace(place.Note))
        {
            SetStatus("Give it a name, a kind, or a note.");
            return;
        }

        _document.Upsert(place);
        UniverseChart.Apply(_project, place);
        Save();
        RefreshDecided();
        RefreshMap(fit: false);
        Select(star.Id, KeyModifiers.None);
    }

    void RememberMany()
    {
        var kind = ChosenKind();
        var note = _note.Text ?? "";
        var remembered = 0;
        foreach (var id in _selectedIds.ToArray())
        {
            var star = _project.Stars.FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
            if (star is null)
                continue;
            var existing = _document.Find(star.Id);
            var fiction = existing?.FictionName ?? "";
            if (string.IsNullOrWhiteSpace(fiction) && kind == CartographyStarKind.Star && string.IsNullOrWhiteSpace(note))
                continue;
            var place = UniverseChart.Capture(star, fiction, kind, note, waypoint: existing?.Waypoint == true);
            _document.Upsert(place);
            UniverseChart.Apply(_project, place);
            remembered++;
        }

        if (remembered == 0)
        {
            SetStatus("Give the selection a kind or a note. Names stay as they are.");
            return;
        }

        Save();
        RefreshDecided();
        RefreshMap(fit: false);
        SetStatus("Remembered " + remembered.ToString(System.Globalization.CultureInfo.InvariantCulture) + " stars. " + StatusLine());
    }

    CartographyStarKind ChosenKind() =>
        Enum.TryParse<CartographyStarKind>(_kind.SelectedItem as string, out var parsed)
            ? parsed
            : CartographyStarKind.Star;

    void UpdateRouteOptions()
    {
        var oldFrom = SelectedRouteId(_routeFrom);
        var oldTo = SelectedRouteId(_routeTo);
        _routeOptions = _project.Stars
            .Select(star => new RoutePointOption(star.Id, star.Name))
            .ToArray();
        _routeFrom.ItemsSource = _routeOptions;
        _routeTo.ItemsSource = _routeOptions;
        _routeFrom.SelectedItem = _routeOptions.FirstOrDefault(option => option.Id == oldFrom)
            ?? _routeOptions.FirstOrDefault();
        _routeTo.SelectedItem = _routeOptions.FirstOrDefault(option => option.Id == oldTo)
            ?? _routeOptions.Skip(1).FirstOrDefault()
            ?? _routeOptions.FirstOrDefault();
    }

    string? SelectedRouteId(ComboBox box) => (box.SelectedItem as RoutePointOption)?.Id;

    void UseSelectedRouteEndpoints()
    {
        if (_selectedIds.Count < 2)
            return;

        var selected = _project.Stars
            .Where(star => _selectedIds.Contains(star.Id))
            .Take(2)
            .ToArray();
        if (selected.Length < 2)
            return;

        _routeFrom.SelectedItem = _routeOptions.FirstOrDefault(option => option.Id == selected[0].Id);
        _routeTo.SelectedItem = _routeOptions.FirstOrDefault(option => option.Id == selected[1].Id);
    }

    double MaximumRouteHop() => Math.Clamp((double)(_maximumRouteHop.Value ?? 10), 1, 100);

    void PlanRoute()
    {
        UseSelectedRouteEndpoints();
        var from = SelectedRouteId(_routeFrom);
        var to = SelectedRouteId(_routeTo);
        if (from is null || to is null)
        {
            _plannedRoute = null;
            _routeReadout.Text = "Choose both route endpoints.";
            RefreshMap(fit: false);
            return;
        }

        var result = CartographyRoutePlanner.FindRoute(_project, from, to, MaximumRouteHop());
        if (result is null)
        {
            _plannedRoute = null;
            _routeReadout.Text = "No path exists within the current maximum-hop limit.";
            RefreshMap(fit: false);
            return;
        }

        _plannedRoute = result;
        _routeReadout.Text = FormatRoute(result);
        RefreshMap(fit: false);
    }

    void SaveRoute()
    {
        PlanRoute();
        if (_plannedRoute is not { } result)
            return;

        var from = SelectedRouteId(_routeFrom);
        var to = SelectedRouteId(_routeTo);
        if (from is null || to is null)
            return;

        var name = (_routeName.Text ?? "").Trim();
        if (name.Length == 0)
            name = PointName(from) + " → " + PointName(to);
        _routeName.Text = name;
        var route = _document.Routes.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
        if (route is null)
        {
            route = new UniverseRoute { Name = name };
            _document.Routes.Add(route);
        }

        route.FromId = from;
        route.ToId = to;
        route.MaximumHopLy = MaximumRouteHop();
        route.PointIds = result.Points.Select(point => point.Id).ToList();
        route.DistanceLy = result.DistanceLy;
        route.UpdatedUtc = DateTime.UtcNow;
        _document.UpdatedUtc = route.UpdatedUtc;
        _store.Save(_document);
        RefreshSavedRoutes();
        _routesExpander.IsExpanded = true;
        SetStatus("Saved route " + name + ". " + StatusLine());
    }

    void ShowRoute(UniverseRoute route)
    {
        _routesExpander.IsExpanded = true;
        _routeName.Text = route.Name;
        _routeFrom.SelectedItem = _routeOptions.FirstOrDefault(option => option.Id == route.FromId);
        _routeTo.SelectedItem = _routeOptions.FirstOrDefault(option => option.Id == route.ToId);
        _maximumRouteHop.Value = (decimal)Math.Clamp(route.MaximumHopLy, 1, 100);
        PlanRoute();
        if (_plannedRoute is not null)
            SetStatus("Showing route " + route.Name + ".");
    }

    void ClearRoute()
    {
        _plannedRoute = null;
        _routeReadout.Text = "No route selected.";
        _map.SetRoute(null);
        SetStatus("Route cleared.");
    }

    void RefreshSavedRoutes()
    {
        _savedRoutes.Children.Clear();
        if (_document.Routes.Count == 0)
        {
            _savedRoutes.Children.Add(Muted("No saved routes yet."));
            UpdateRoutesHeader();
            return;
        }

        foreach (var route in _document.Routes.OrderBy(route => route.Name, StringComparer.OrdinalIgnoreCase))
        {
            var saved = route;
            var hops = Math.Max(0, route.PointIds.Count - 1);
            var label = route.Name
                + " · "
                + PointName(route.FromId)
                + " → "
                + PointName(route.ToId)
                + " · "
                + hops.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " hops";
            _savedRoutes.Children.Add(Action(label, _ => ShowRoute(saved)));
        }

        UpdateRoutesHeader();
    }

    void UpdateRoutesHeader() => _routesExpander.Header = _document.Routes.Count == 0
        ? "Routes"
        : "Routes (" + _document.Routes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";

    string PointName(string id) => _project.Stars.FirstOrDefault(star =>
        string.Equals(star.Id, id, StringComparison.OrdinalIgnoreCase))?.Name ?? id;

    string FormatRoute(CartographyRouteResult result) =>
        string.Join(" → ", result.Points.Select(point => point.Name))
        + "\n"
        + result.Edges.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " hops · "
        + result.DistanceLy.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
        + " ly total · max hop "
        + MaximumRouteHop().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
        + " ly";

    void ImportBooks()
    {
        var result = UniverseBookImport.Import(_document, _project, _store.Settings.RepositoryRoot);
        if (result.Error is not null)
        {
            SetStatus(result.Error);
            return;
        }

        foreach (var place in _document.Places)
            UniverseChart.Apply(_project, place);
        UpdateRouteOptions();
        Save();
        RefreshDecided();
        RefreshMap(fit: true);
        SetStatus(
            "Imported "
            + result.Imported.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ". Kept "
            + result.Kept.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ". "
            + result.Missing.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " sit outside this catalog.");
    }

    void SetView(UniverseViewKind view)
    {
        _view = view;
        if (view == UniverseViewKind.Isometric)
        {
            _yaw = Math.PI / 4;
            _pitch = CartographyProjectionMath.IsometricPitch;
        }
        else if (view == UniverseViewKind.Perspective && Math.Abs(_pitch - CartographyProjectionMath.IsometricPitch) < 0.02)
            _pitch = 0.55;

        _projection = view switch
        {
            UniverseViewKind.GalacticPlane => CartographyProjection.GalacticPlane,
            UniverseViewKind.CorewardElevation => CartographyProjection.CorewardElevation,
            UniverseViewKind.SpinwardElevation => CartographyProjection.SpinwardElevation,
            _ => CartographyProjection.LocalPlane,
        };
        MarkViews();
        RefreshMap(fit: true);
    }

    void ZoomMap(double factor)
    {
        _map.ZoomBy(factor);
        SetStatus("Zoom " + _map.Scale.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ". " + StatusLine());
    }

    void FitMap()
    {
        _map.FitToPoints();
        SyncOverview();
        SetStatus("Map fitted. " + StatusLine());
    }

    void TurnMap(double amount)
    {
        if (!Spatial)
            return;
        _yaw += amount;
        RefreshMap(fit: false);
    }

    void TiltMap(double amount)
    {
        if (_view != UniverseViewKind.Perspective)
            return;
        _pitch = ClampPitch(_pitch + amount);
        RefreshMap(fit: false);
    }

    void MarkViews()
    {
        Mark(_perspectiveButton, _view == UniverseViewKind.Perspective);
        Mark(_isometricButton, _view == UniverseViewKind.Isometric);
        Mark(_galacticButton, _view == UniverseViewKind.GalacticPlane);
        Mark(_localButton, _view == UniverseViewKind.LocalPlane);
        Mark(_corewardButton, _view == UniverseViewKind.CorewardElevation);
        Mark(_spinwardButton, _view == UniverseViewKind.SpinwardElevation);
        _updatingViewPicker = true;
        _mobileViewPicker.SelectedIndex = (int)_view;
        _updatingViewPicker = false;
        UpdateMapControls();
    }

    static void Mark(Button button, bool active) =>
        button.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;

    Button ViewButton(string label, Action choose) => Action(label, _ => choose());

    void OnMapPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsTouch(e))
        {
            OnTouchPressed(e);
            return;
        }

        var point = e.GetCurrentPoint(_map);
        if (point.Properties.IsRightButtonPressed && Spatial)
        {
            _draggingOrbit = true;
            _orbitPointer = e.GetPosition(_map);
            e.Pointer.Capture(_map);
            e.Handled = true;
            return;
        }

        if (point.Properties.IsLeftButtonPressed)
            _pendingExtend = _multiSelect.IsChecked == true
                || e.KeyModifiers.HasFlag(KeyModifiers.Control)
                || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
    }

    void OnMapMoved(object? sender, PointerEventArgs e)
    {
        if (IsTouch(e))
        {
            OnTouchMoved(e);
            return;
        }

        if (!_draggingOrbit)
            return;
        var point = e.GetPosition(_map);
        _yaw += (point.X - _orbitPointer.X) * 0.008;
        if (_view == UniverseViewKind.Perspective)
            _pitch = ClampPitch(_pitch + ((_orbitPointer.Y - point.Y) * 0.008));
        _orbitPointer = point;
        RefreshMap(fit: false);
        e.Handled = true;
    }

    void OnMapReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (IsTouch(e))
        {
            OnTouchReleased(e);
            return;
        }

        if (!_draggingOrbit)
            return;
        _draggingOrbit = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    static bool IsTouch(PointerEventArgs e) =>
        e.Pointer.Type is PointerType.Touch or PointerType.Pen;

    void OnTouchPressed(PointerPressedEventArgs e)
    {
        var point = e.GetPosition(_map);
        _mapTouches[e.Pointer.Id] = point;
        if (_mapTouches.Count >= 2)
        {
            e.PreventGestureRecognition();
            e.Pointer.Capture(_map);
            BeginTouchPinch();
            e.Handled = true;
        }
    }

    void OnTouchMoved(PointerEventArgs e)
    {
        if (!_mapTouches.TryGetValue(e.Pointer.Id, out var previous))
            return;

        var current = e.GetPosition(_map);
        _mapTouches[e.Pointer.Id] = current;
        if (_mapTouches.Count >= 2)
        {
            if (!_touchPinching)
                BeginTouchPinch();
            ApplyTouchPinch();
            _touchMoved = true;
            e.Handled = true;
            return;
        }

        var delta = current - previous;
        if (!_touchMoved && (delta.X * delta.X) + (delta.Y * delta.Y) < 9)
            return;

        _touchMoved = true;
        var scale = Math.Max(_map.Scale, 0.5);
        _map.SetCamera(
            _map.WorldCenterX - (delta.X / scale),
            _map.WorldCenterY + (delta.Y / scale),
            _map.Scale);
        e.Handled = true;
    }

    void OnTouchReleased(PointerReleasedEventArgs e)
    {
        if (!_mapTouches.Remove(e.Pointer.Id))
            return;

        e.Pointer.Capture(null);
        if (_mapTouches.Count >= 2)
            return;

        if (_touchPinching)
            _touchPinching = false;
        if (_mapTouches.Count == 0)
            _touchMoved = false;
    }

    void BeginTouchPinch()
    {
        if (!TryGetTouchPair(out var first, out var second))
            return;

        _touchPinching = true;
        _touchMoved = true;
        var midpoint = Midpoint(first, second);
        _pinchStartDistance = Math.Max(1, Distance(first, second));
        _pinchStartScale = _map.Scale;
        var width = Math.Max(1, _map.Bounds.Width);
        var height = Math.Max(1, _map.Bounds.Height);
        _pinchAnchorX = _map.WorldCenterX + ((midpoint.X - (width / 2)) / _pinchStartScale);
        _pinchAnchorY = _map.WorldCenterY - ((midpoint.Y - (height / 2)) / _pinchStartScale);
    }

    void ApplyTouchPinch()
    {
        if (!_touchPinching || !TryGetTouchPair(out var first, out var second))
            return;

        var midpoint = Midpoint(first, second);
        var scale = Math.Clamp(
            _pinchStartScale * (Distance(first, second) / _pinchStartDistance),
            0.5,
            200);
        var width = Math.Max(1, _map.Bounds.Width);
        var height = Math.Max(1, _map.Bounds.Height);
        var centerX = _pinchAnchorX - ((midpoint.X - (width / 2)) / scale);
        var centerY = _pinchAnchorY + ((midpoint.Y - (height / 2)) / scale);
        _map.SetCamera(centerX, centerY, scale);
    }

    bool TryGetTouchPair(out Point first, out Point second)
    {
        first = default;
        second = default;
        if (_mapTouches.Count < 2)
            return false;

        using var enumerator = _mapTouches.Values.GetEnumerator();
        if (!enumerator.MoveNext())
            return false;
        first = enumerator.Current;
        if (!enumerator.MoveNext())
            return false;
        second = enumerator.Current;
        return true;
    }

    static double Distance(Point first, Point second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    static Point Midpoint(Point first, Point second) =>
        new((first.X + second.X) / 2, (first.Y + second.Y) / 2);

    void Save()
    {
        _store.Save(_document);
        SetStatus("Saved. " + StatusLine());
    }

    async Task Pull()
    {
        await Run(async () =>
        {
            var remote = await _sync.PullAsync(CancellationToken.None).ConfigureAwait(true);
            if (remote is null)
            {
                SetStatus("Nothing is on GitHub yet. Push this universe to create it.");
                return;
            }

            _document = remote;
            _project = UniverseChart.Open(_document);
            _catalog.SelectedItem = _document.Catalog;
            _store.Save(_document);
            _plannedRoute = null;
            _routeReadout.Text = "No route selected.";
            UpdateRouteOptions();
            RefreshDecided();
            RefreshSavedRoutes();
            RefreshMap(fit: true);
            SetStatus("Pulled " + _document.Places.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " places. " + StatusLine());
        }, null);
    }

    async Task Push()
    {
        await Run(async () =>
        {
            _store.Save(_document);
            await _sync.PushAsync(_document, CancellationToken.None).ConfigureAwait(true);
            SetStatus("Pushed to " + _store.Settings.Owner + "/" + _store.Settings.Repo + ". " + StatusLine());
        }, null);
    }

    void ChangeCatalog()
    {
        if (_catalog.SelectedItem is not string catalog || catalog == _document.Catalog)
            return;
        _document.Catalog = catalog;
        _document.UpdatedUtc = DateTime.UtcNow;
        _project = UniverseChart.Open(_document);
        _selectedId = null;
        _plannedRoute = null;
        _routeReadout.Text = "No route selected.";
        UpdateRouteOptions();
        RefreshMap(fit: true);
        SetStatus("Catalog is " + catalog + ". Save or push when the decisions should travel.");
    }

    void RefreshDecided()
    {
        _decided.Children.Clear();
        if (_document.Places.Count == 0)
        {
            _decided.Children.Add(Muted("Nothing decided yet."));
            return;
        }

        foreach (var place in _document.Places.OrderBy(place => place.FictionName, StringComparer.OrdinalIgnoreCase))
        {
            var id = place.Id;
            var label = string.IsNullOrWhiteSpace(place.FictionName) ? place.Id : place.FictionName;
            _decided.Children.Add(Action(label + " · " + place.Kind, modifiers => Select(id, modifiers)));
        }
    }

    void RefreshMap(bool fit)
    {
        var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault();
        if (anchor is null)
        {
            _map.SetMap([]);
            _map.SetRoute(null);
            return;
        }

        if (Spatial)
            _cameraDistance = FieldSpan(anchor) * 1.65;
        var labels = LabelIds();
        var points = new List<StarMapPoint>(_project.Stars.Count);
        foreach (var star in _project.Stars)
            points.Add(PointFor(star, anchor, labels));

        _map.SetMap(points);
        _map.SetRoute(_plannedRoute is { } route ? ToMapEdges(route.Edges) : null);
        _map.SetShipMarker(0, 0, visible: false);
        if (fit && points.Count > 0)
            _map.FitToPoints();
        _overview.SetPoints(points, _selectedIds);
        _selectionMap.SetPoints(SelectedPoints(points), _selectedIds);
        SyncOverview();
    }

    bool Spatial => _view is UniverseViewKind.Perspective or UniverseViewKind.Isometric;

    void SyncOverview() =>
        _overview.SetViewport(_map.WorldCenterX, _map.WorldCenterY, _map.Scale, _map.Bounds.Size);

    List<StarMapPoint> SelectedPoints(List<StarMapPoint> points)
    {
        var selected = new List<StarMapPoint>();
        foreach (var point in points)
        {
            if (_selectedIds.Contains(point.Id))
                selected.Add(point);
        }

        return selected;
    }

    static IReadOnlyList<StarMapEdge> ToMapEdges(IReadOnlyList<CartographyRouteEdge> edges) =>
        edges.Select(edge => new StarMapEdge
        {
            Id = edge.Id,
            FromId = edge.FromId,
            ToId = edge.ToId,
            BandTag = edge.BandTag,
            Width = 3,
        }).ToArray();

    double FieldSpan(CartographyStar anchor)
    {
        var pitch = _view == UniverseViewKind.Isometric ? CartographyProjectionMath.IsometricPitch : _pitch;
        var span = 1.0;
        foreach (var star in _project.Stars)
        {
            var oriented = CartographyProjectionMath.Orient(star, anchor, _yaw, pitch);
            var reach = Math.Abs(oriented.X);
            if (Math.Abs(oriented.Y) > reach)
                reach = Math.Abs(oriented.Y);
            if (reach > span)
                span = reach;
        }

        return span;
    }

    HashSet<string> LabelIds()
    {
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault();
        if (anchor is not null)
            labels.Add(anchor.Id);
        foreach (var place in _document.Places)
            labels.Add(place.Id);
        foreach (var id in _selectedIds)
            labels.Add(id);
        var query = (_search.Text ?? "").Trim();
        if (query.Length == 0)
            return labels;
        foreach (var star in _project.Stars.Where(star =>
            star.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || star.Id.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(12))
            labels.Add(star.Id);
        return labels;
    }

    StarMapPoint PointFor(CartographyStar star, CartographyStar anchor, HashSet<string> labels)
    {
        var radius = Radius(star);
        if (_selectedIds.Contains(star.Id))
            radius += 2.4;
        var placed = Place(star, anchor);
        return new StarMapPoint
        {
            Id = star.Id,
            Label = labels.Contains(star.Id) ? star.Name : null,
            X = placed.X,
            Y = placed.Y,
            Radius = radius,
            Brush = BrushFor(star.SpectralClass),
        };
    }

    (double X, double Y) Place(CartographyStar star, CartographyStar anchor)
    {
        if (!Spatial)
        {
            var flat = CartographyProjectionMath.Project(star, anchor, _projection);
            return (flat.X, flat.Y);
        }

        var pitch = _view == UniverseViewKind.Isometric ? CartographyProjectionMath.IsometricPitch : _pitch;
        var oriented = CartographyProjectionMath.Orient(star, anchor, _yaw, pitch);
        if (_view != UniverseViewKind.Perspective)
            return (oriented.X, oriented.Y);
        return CartographyProjectionMath.Perspective(oriented.X, oriented.Y, oriented.Depth, _cameraDistance);
    }

    static double ClampPitch(double pitch)
    {
        if (pitch > 1.4)
            return 1.4;
        if (pitch < -1.4)
            return -1.4;
        return pitch;
    }

    static double Radius(CartographyStar star) => star.Kind switch
    {
        CartographyStarKind.Capital => 6,
        CartographyStarKind.Hub => 4.5,
        CartographyStarKind.Relay => 3.5,
        _ => 2.2,
    };

    static IBrush BrushFor(SpectralClass spectralClass) => spectralClass switch
    {
        SpectralClass.O or SpectralClass.B => HotBlue,
        SpectralClass.A or SpectralClass.F => BlueWhite,
        SpectralClass.G => Solar,
        SpectralClass.K => Amber,
        SpectralClass.M => RedOrange,
        SpectralClass.L or SpectralClass.T or SpectralClass.Y => CoolDwarf,
        SpectralClass.WD => WhiteDwarf,
        _ => UnknownStar,
    };

    static readonly IBrush HotBlue = Solid("#8ea9d8");
    static readonly IBrush BlueWhite = Solid("#b9c8df");
    static readonly IBrush Solar = Solid("#d7c98b");
    static readonly IBrush Amber = Solid("#d6ad78");
    static readonly IBrush RedOrange = Solid("#cf8e7d");
    static readonly IBrush CoolDwarf = Solid("#b28fb8");
    static readonly IBrush WhiteDwarf = Solid("#adbfdf");
    static readonly IBrush UnknownStar = Solid("#9aa3b2");

    static SolidColorBrush Solid(string hex) => new(Color.Parse(hex));

    async Task Run(Func<Task> work, string? done)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await work().ConfigureAwait(true);
            if (done is not null)
                SetStatus(done);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    void SetStatus(string text) => _status.Text = text;

    string StatusLine()
    {
        var when = UniverseChart.Stamp(_document.UpdatedUtc);
        var mirror = _store.Settings.WorkingCopyPath();
        var where = mirror is null
            ? _store.Settings.Owner + "/" + _store.Settings.Repo
            : mirror;
        return _document.Places.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " places · "
            + _document.Routes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " routes · "
            + when
            + " · "
            + where;
    }

    static TextBlock Title(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 18,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        GraphicalProfileBinding.Bind(block, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        return block;
    }

    static TextBlock Label(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 13,
        };
        GraphicalProfileBinding.Bind(block, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        return block;
    }

    static TextBlock Muted(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        GraphicalProfileBinding.Bind(block, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        return block;
    }

    static Button Action(string label, Action<KeyModifiers> click)
    {
        var button = new Button
        {
            Content = label,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 4),
            Margin = new Thickness(0, 0, 6, 0),
        };
        GraphicalProfileBinding.Bind(button, Button.ForegroundProperty, GraphicalProfile.TextResourceKey);
        GraphicalProfileBinding.Bind(button, Button.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        var modifiers = KeyModifiers.None;
        button.AddHandler(InputElement.PointerPressedEvent, (_, e) => modifiers = e.KeyModifiers, RoutingStrategies.Tunnel);
        button.Click += (_, _) => click(modifiers);
        return button;
    }
}
