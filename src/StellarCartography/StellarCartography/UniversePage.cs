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
    readonly ComboBox _mobileViewPicker = new() { MinWidth = 180 };
    readonly CheckBox _multiSelect = new() { Content = "Multi-select" };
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

    public UniversePage(UniverseStore store, GitHubUniverseSync sync)
    {
        _store = store;
        _sync = sync;
        _document = store.Load();
        _project = UniverseChart.Open(_document);
        _status = new TextBlock
        {
            Text = StatusLine(),
            Foreground = GraphicalProfile.MutedBrush,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
        };
        _hint = Muted("Right-drag turns the view. 3D also tilts, and nearer stars grow. Ctrl+click adds a star.");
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
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Child = stage,
        };
        _editor = new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            Child = new ScrollViewer { Content = Form() },
        };
        Background = GraphicalProfile.BackgroundBrush;
        FontFamily = GraphicalProfile.BodyFont;
        Content = Build();
        SizeChanged += (_, e) => OnSizeChanged(e.NewSize.Width);
        RefreshMap(fit: true);
        RefreshDecided();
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
        bar.Children.Add(_hint);
        bar.Children.Add(_status);
        return bar;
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
        _insets.IsVisible = wide;
        _hint.Text = wide
            ? "Right-drag turns the view. 3D also tilts, and nearer stars grow. Ctrl+click adds a star."
            : "Drag the map to explore. Tap a star to select it; use View to change projection.";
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
        form.Children.Add(Label("Decided"));
        form.Children.Add(_decided);
        return form;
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
    }

    static void Mark(Button button, bool active) =>
        button.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;

    Button ViewButton(string label, Action choose) => Action(label, _ => choose());

    void OnMapPressed(object? sender, PointerPressedEventArgs e)
    {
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
        if (!_draggingOrbit)
            return;
        _draggingOrbit = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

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
            RefreshDecided();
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
            return;
        }

        if (Spatial)
            _cameraDistance = FieldSpan(anchor) * 1.65;
        var labels = LabelIds();
        var points = new List<StarMapPoint>(_project.Stars.Count);
        foreach (var star in _project.Stars)
            points.Add(PointFor(star, anchor, labels));

        _map.SetMap(points);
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
            + when
            + " · "
            + where;
    }

    static TextBlock Title(string text) => new()
    {
        Text = text,
        FontSize = 18,
        Foreground = GraphicalProfile.TextBrush,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 12, 0),
    };

    static TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = GraphicalProfile.TextBrush,
        FontSize = 13,
    };

    static TextBlock Muted(string text) => new()
    {
        Text = text,
        Foreground = GraphicalProfile.MutedBrush,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
    };

    static Button Action(string label, Action<KeyModifiers> click)
    {
        var button = new Button
        {
            Content = label,
            Background = Brushes.Transparent,
            Foreground = GraphicalProfile.TextBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 4),
            Margin = new Thickness(0, 0, 6, 0),
        };
        var modifiers = KeyModifiers.None;
        button.AddHandler(InputElement.PointerPressedEvent, (_, e) => modifiers = e.KeyModifiers, RoutingStrategies.Tunnel);
        button.Click += (_, _) => click(modifiers);
        return button;
    }
}
