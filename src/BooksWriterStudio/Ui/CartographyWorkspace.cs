using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Astro.Abstractions;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.StarMap;

namespace BooksWriterStudio.Ui;

/// <summary>Independent, session-only stellar cartography page.</summary>
internal sealed class CartographyWorkspace : UserControl
{
    const string GalacticViewportLeftId = "__galactic-viewport-left";
    const string GalacticViewportRightId = "__galactic-viewport-right";
    const string SolSectorFramePrefix = "__sol-sector-frame";

    readonly CartographyProject _project;
    readonly StarMapControl _map = new();
    readonly CartographyMiniMap _miniMap = new();
    readonly Grid _mapFrame = new();
    readonly Border _coreDirectionHost = new();
    readonly TextBlock _coreDirection = new();
    readonly TextBlock _fieldReadout = new();
    readonly TextBlock _scaleReadout = new();
    readonly TextBlock _selectionReadout = new();
    readonly TextBlock _routeReadout = new();
    readonly ComboBox _catalogVolumeSelector = new()
    {
        IsTextSearchEnabled = false,
        MaxDropDownHeight = 240,
    };
    readonly TextBox _name = new() { Text = "New waypoint" };
    readonly TextBox _coreward = new() { Text = "0" };
    readonly TextBox _spinward = new() { Text = "0" };
    readonly TextBox _north = new() { Text = "0" };
    readonly ComboBox _from = new() { IsTextSearchEnabled = true, MaxDropDownHeight = 360 };
    readonly ComboBox _to = new() { IsTextSearchEnabled = true, MaxDropDownHeight = 360 };
    readonly TextBox _filterSearch = new() { PlaceholderText = "name or catalog id" };
    readonly ComboBox _spectralFilter = new()
    {
        IsTextSearchEnabled = true,
        MaxDropDownHeight = 360,
        ItemsSource = SpectralFilterChoices,
        SelectedIndex = 0,
    };
    readonly TextBox _sectorFilter = new() { PlaceholderText = "e.g. AZ02-R26 or AZ02" };
    readonly NumericUpDown _maximumLocalDistance = OptionalNumber(0, 100_000, 10, "0.##");
    readonly NumericUpDown _minimumRadialDistance = OptionalNumber(0, 100_000, 100, "0");
    readonly NumericUpDown _maximumRadialDistance = OptionalNumber(0, 100_000, 100, "0");
    readonly NumericUpDown _minimumNorth = OptionalNumber(-100_000, 100_000, 100, "0");
    readonly NumericUpDown _maximumNorth = OptionalNumber(-100_000, 100_000, 100, "0");
    readonly NumericUpDown _minimumLuminosity = OptionalNumber(0, 1_000_000, 0.1, "0.###");
    readonly NumericUpDown _maximumAbsoluteMagnitude = OptionalNumber(-20, 30, 0.5, "0.##");
    readonly CheckBox _namedOnly = new() { Content = "Named systems only" };
    readonly CheckBox _solSectorOnly = new() { Content = $"Only Sol's {CartographySectors.SolSectorCode} slice" };
    readonly TextBlock _filterReadout = new();
    Button? _galacticPlaneButton;
    Button? _solSectorButton;
    Button? _localPlaneButton;
    Button? _corewardElevationButton;
    Button? _spinwardElevationButton;
    Button? _expandMapButton;
    ColumnDefinition? _toolsColumn;
    Control? _toolsPanel;
    readonly NumericUpDown _maximumHop = new()
    {
        Minimum = 1,
        Maximum = 100,
        Increment = 1,
        Value = 10,
        FormatString = "0.0",
    };
    readonly CheckBox _showNetwork = new() { Content = "Show route network", IsChecked = false };
    readonly CheckBox _showLabels = new() { Content = "Show labels", IsChecked = false };
    static readonly IBrush HotBlueBrush = new SolidColorBrush(Color.Parse("#8ea9d8"));
    static readonly IBrush BlueWhiteBrush = new SolidColorBrush(Color.Parse("#b9c8df"));
    static readonly IBrush SolarBrush = new SolidColorBrush(Color.Parse("#d7c98b"));
    static readonly IBrush AmberBrush = new SolidColorBrush(Color.Parse("#d6ad78"));
    static readonly IBrush RedOrangeBrush = new SolidColorBrush(Color.Parse("#cf8e7d"));
    static readonly IBrush CoolDwarfBrush = new SolidColorBrush(Color.Parse("#b28fb8"));
    static readonly IBrush WhiteDwarfBrush = new SolidColorBrush(Color.Parse("#adbfdf"));
    static readonly IBrush UnknownStarBrush = new SolidColorBrush(Color.Parse("#c5c9d1"));

    CartographyProjection _projection = CartographyProjection.GalacticPlane;
    IReadOnlyList<CartographyRouteEdge> _networkEdges = [];
    IReadOnlyList<CartographyRouteEdge> _highlightedEdges = [];
    string? _selectedId;
    bool _solSectorView;
    bool _fitted;
    bool _suppressFilterEvents;
    double _fitMinimumScale = 0.5;
    readonly CartographyCatalogVolume _catalogVolume;

    static readonly FilterChoice[] SpectralFilterChoices =
    [
        new("All spectral classes", CartographySpectralFilter.All),
        new("Hot / blue-white · O/B/A/F", CartographySpectralFilter.HotAndBlueWhite),
        new("G-type · solar-like", CartographySpectralFilter.G),
        new("K-type · orange", CartographySpectralFilter.K),
        new("M-type · red", CartographySpectralFilter.M),
        new("Cool dwarfs · L/T/Y", CartographySpectralFilter.CoolDwarfs),
        new("Compact objects · WD/NS/BH", CartographySpectralFilter.CompactObjects),
        new("Unknown / unclassified", CartographySpectralFilter.Unknown),
    ];

    static readonly CatalogVolumeChoice[] CatalogVolumeChoices =
    [
        new(CartographyCatalogVolume.HygFull150pc),
        new(CartographyCatalogVolume.HygFull250pc),
        new(CartographyCatalogVolume.HygFull500pc),
    ];

    public CartographyWorkspace(
        CartographyProject project,
        CartographyCatalogVolume catalogVolume = CartographyCatalogVolume.HygFull500pc)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _catalogVolume = catalogVolume;
        _catalogVolumeSelector.ItemsSource = CatalogVolumeChoices;
        _catalogVolumeSelector.SelectedItem = CatalogVolumeChoices
            .Single(choice => choice.Volume == catalogVolume);
        _map.ShowLabels = true;
        _map.ShowChartGrid = true;
        _map.WorldSpaceGrid = true;
        _map.WorldGridStep = 10;
        _map.StarSelected += OnStarSelected;
        _map.EdgeSelected += OnEdgeSelected;
        _map.CameraChanged += (_, _) => UpdateMiniMapCamera();
        _miniMap.CenterRequested += (globalX, globalY) =>
        {
            var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault();
            if (anchor is null)
                return;

            var target = CartographyProjectionMath.Project(
                new CartographyStar("__overview-target", "Overview target", globalX, globalY, anchor.Z),
                anchor,
                _projection);
            _map.SetCamera(target.X, target.Y, _map.Scale);
            _fitted = true;
        };
        _showNetwork.IsCheckedChanged += (_, _) => RefreshMap();
        _showLabels.IsCheckedChanged += (_, _) => RefreshMap();
        _maximumHop.ValueChanged += (_, _) => RefreshMap();
        _catalogVolumeSelector.SelectionChanged += (_, _) =>
        {
            if (_catalogVolumeSelector.SelectedItem is CatalogVolumeChoice choice
                && choice.Volume != _catalogVolume)
            {
                CatalogVolumeRequested?.Invoke(this, choice.Volume);
            }
        };
        _filterSearch.TextChanged += (_, _) => FilterChanged();
        _spectralFilter.SelectionChanged += (_, _) => FilterChanged();
        _sectorFilter.TextChanged += (_, _) => FilterChanged();
        _maximumLocalDistance.ValueChanged += (_, _) => FilterChanged();
        _minimumRadialDistance.ValueChanged += (_, _) => FilterChanged();
        _maximumRadialDistance.ValueChanged += (_, _) => FilterChanged();
        _minimumNorth.ValueChanged += (_, _) => FilterChanged();
        _maximumNorth.ValueChanged += (_, _) => FilterChanged();
        _minimumLuminosity.ValueChanged += (_, _) => FilterChanged();
        _maximumAbsoluteMagnitude.ValueChanged += (_, _) => FilterChanged();
        _namedOnly.IsCheckedChanged += (_, _) => FilterChanged();
        _solSectorOnly.IsCheckedChanged += (_, _) => FilterChanged();
        _map.SizeChanged += (_, _) =>
        {
            if (!_fitted && _map.Points is { Count: > 0 } && _map.Bounds.Width > 1 && _map.Bounds.Height > 1)
                FitMap();
            UpdateMiniMapCamera();
        };

        Content = Build();
        RefreshMap();
    }

    public event EventHandler? BackRequested;
    public event EventHandler<CartographyExportKind>? ExportRequested;
    public event EventHandler<CartographyCatalogVolume>? CatalogVolumeRequested;

    public bool TryExportPng(string path) => CartographyPngExporter.TryWrite(_mapFrame, path);

    public bool TryExportSvg(string path)
    {
        var exportProject = FilteredProjectForExport();
        var visibleIds = exportProject.Stars
            .Select(star => star.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return CartographySvgExporter.TryWrite(
            exportProject,
            _projection,
            _networkEdges.Where(edge => visibleIds.Contains(edge.FromId) && visibleIds.Contains(edge.ToId)).ToArray(),
            _highlightedEdges.Where(edge => visibleIds.Contains(edge.FromId) && visibleIds.Contains(edge.ToId)).ToArray(),
            path,
            _showLabels.IsChecked == true,
            _solSectorView);
    }

    /// <summary>Switches the session map to the actual galactocentric sector containing Sol.</summary>
    internal void ShowSolSector()
    {
        _solSectorView = true;
        _projection = CartographyProjection.GalacticPlane;
        UpdateToolbarState();
        _fitted = false;
        RefreshMap();
        FitMap();
    }

    Control Build()
    {
        var root = new DockPanel
        {
            LastChildFill = true,
        };
        GraphicalProfileBinding.Bind(root, DockPanel.BackgroundProperty, GraphicalProfile.BackgroundResourceKey);

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Margin = new Thickness(10, 6),
            VerticalAlignment = VerticalAlignment.Center,
        };
        toolbar.Children.Add(QuietButton("Books", (_, _) => BackRequested?.Invoke(this, EventArgs.Empty)));
        toolbar.Children.Add(new TextBlock
        {
            Text = "Cartography",
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            Foreground = GraphicalProfile.TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 12, 0),
        });
        _galacticPlaneButton = ChoiceButton("Galactic plane", _projection == CartographyProjection.GalacticPlane, (_, _) => SetProjection(CartographyProjection.GalacticPlane));
        _solSectorButton = ChoiceButton("Sol sector", _solSectorView, (_, _) => ShowSolSector());
        _localPlaneButton = ChoiceButton("Local plane", _projection == CartographyProjection.LocalPlane, (_, _) => SetProjection(CartographyProjection.LocalPlane));
        _corewardElevationButton = ChoiceButton("Coreward elevation", _projection == CartographyProjection.CorewardElevation, (_, _) => SetProjection(CartographyProjection.CorewardElevation));
        _spinwardElevationButton = ChoiceButton("Spinward elevation", _projection == CartographyProjection.SpinwardElevation, (_, _) => SetProjection(CartographyProjection.SpinwardElevation));
        toolbar.Children.Add(_galacticPlaneButton);
        toolbar.Children.Add(_solSectorButton);
        toolbar.Children.Add(_localPlaneButton);
        toolbar.Children.Add(_corewardElevationButton);
        toolbar.Children.Add(_spinwardElevationButton);
        toolbar.Children.Add(QuietButton("Fit", (_, _) => FitMap()));
        toolbar.Children.Add(QuietButton("Export SVG", (_, _) => ExportRequested?.Invoke(this, CartographyExportKind.Svg)));
        toolbar.Children.Add(QuietButton("Export PNG", (_, _) => ExportRequested?.Invoke(this, CartographyExportKind.Png)));
        var toolbarHost = new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = GraphicalProfile.SurfaceBrush,
            Child = toolbar,
        };
        DockPanel.SetDock(toolbarHost, Dock.Top);
        root.Children.Add(toolbarHost);

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("320,*") };
        _toolsColumn = columns.ColumnDefinitions[0];
        var tools = Tools();
        _toolsPanel = tools;
        Grid.SetColumn(tools, 0);
        columns.Children.Add(tools);
        var mapHost = new Border
        {
            Margin = new Thickness(12),
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Child = MapFrame(),
        };
        Grid.SetColumn(mapHost, 1);
        columns.Children.Add(mapHost);
        root.Children.Add(columns);
        return root;
    }

    Control MapFrame()
    {
        _coreDirection.Text = "↑  Galactic coreward  ·  Galactic core is beyond this local-scale view";
        _coreDirection.Foreground = GraphicalProfile.TextBrush;
        _coreDirection.FontSize = 12;
        _coreDirection.HorizontalAlignment = HorizontalAlignment.Center;
        _coreDirection.Margin = new Thickness(12, 8);
        _coreDirectionHost.Background = new SolidColorBrush(Color.FromArgb(210, 11, 16, 32));
        _coreDirectionHost.BorderBrush = GraphicalProfile.BorderBrush;
        _coreDirectionHost.BorderThickness = new Thickness(1);
        _coreDirectionHost.Padding = new Thickness(8, 4);
        _coreDirectionHost.HorizontalAlignment = HorizontalAlignment.Center;
        _coreDirectionHost.VerticalAlignment = VerticalAlignment.Top;
        _coreDirectionHost.Child = _coreDirection;
        _coreDirectionHost.IsHitTestVisible = false;

        _mapFrame.Children.Add(_map);
        _mapFrame.Children.Add(_coreDirectionHost);

        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
        };
        navigation.Children.Add(MapButton("−", (_, _) => ZoomMap(1 / 1.25), "Zoom out"));
        navigation.Children.Add(MapButton("+", (_, _) => ZoomMap(1.25), "Zoom in"));
        navigation.Children.Add(MapButton("Fit", (_, _) => FitMap(), "Fit plotted points"));
        _expandMapButton = MapButton("Expand map", (_, _) => ToggleMapExpanded(), "Collapse or restore the tools panel");
        navigation.Children.Add(_expandMapButton);
        navigation.Children.Add(new TextBlock
        {
            Text = "Drag to pan · wheel to zoom",
            FontSize = 11,
            Foreground = GraphicalProfile.TextBrush,
            Opacity = 0.72,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        });
        var navigationHost = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(220, 11, 16, 32)),
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(5, 4),
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = navigation,
        };
        navigationHost.IsHitTestVisible = true;
        _mapFrame.Children.Add(navigationHost);

        _miniMap.Width = 236;
        _miniMap.Height = 164;
        var miniMapHost = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(220, 11, 16, 32)),
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = _miniMap,
        };
        _mapFrame.Children.Add(miniMapHost);
        return _mapFrame;
    }

    Control Tools()
    {
        var stack = new StackPanel
        {
            Margin = new Thickness(16, 14, 12, 18),
            Spacing = 8,
        };
        stack.Children.Add(new TextBlock
        {
            Text = _project.Title,
            FontSize = 18,
            Foreground = GraphicalProfile.TextBrush,
        });
        _fieldReadout.TextWrapping = TextWrapping.Wrap;
        _fieldReadout.FontSize = 12;
        _fieldReadout.Foreground = GraphicalProfile.TextBrush;
        stack.Children.Add(_fieldReadout);
        stack.Children.Add(Muted("+X rimward · +Y spinward · +Z galactic north. Local views use the selected anchor as origin."));
        stack.Children.Add(new Border { Height = 6 });

        stack.Children.Add(Section("Directionality"));
        stack.Children.Add(Muted($"Prime reference: {_project.PrimeReferenceLabel}"));
        stack.Children.Add(Muted("Sector: AZ00-AZ99 × R00-R49; 3.6° slices × 1,000 ly radial bands."));
        var anchor = _project.Anchor;
        var anchorSector = anchor is null ? "unknown" : CartographySectors.Describe(anchor, _project).Code;
        stack.Children.Add(Muted($"AZ00-R00 is the zero-based innermost cell; {_project.Anchor?.Name ?? "the anchor"} sits in {anchorSector}."));
        _scaleReadout.TextWrapping = TextWrapping.Wrap;
        _scaleReadout.FontSize = 12;
        _scaleReadout.Foreground = GraphicalProfile.TextBrush;
        _scaleReadout.Opacity = 0.68;
        stack.Children.Add(_scaleReadout);
        _selectionReadout.TextWrapping = TextWrapping.Wrap;
        _selectionReadout.Foreground = GraphicalProfile.TextBrush;
        _selectionReadout.FontSize = 12;
        _selectionReadout.Text = "Select a point to inspect its coordinate and sector.";
        stack.Children.Add(_selectionReadout);

        stack.Children.Add(Section("Map display"));
        stack.Children.Add(_showNetwork);
        stack.Children.Add(_showLabels);

        stack.Children.Add(Section("Catalog source"));
        stack.Children.Add(Muted("Choose the code-generated HYG radius. Full volume means no directional quadrant filter; the selected pack remains Sol-centered and is transformed for this map."));
        stack.Children.Add(Labeled("HYG volume", _catalogVolumeSelector));

        stack.Children.Add(Section("Catalog filters"));
        stack.Children.Add(Muted("Filters affect plotted dots only. Sol stays visible as the map anchor; route planning still uses the full catalog."));
        stack.Children.Add(Labeled("Name or catalog id", _filterSearch));
        stack.Children.Add(Labeled("Spectral group", _spectralFilter));
        stack.Children.Add(Labeled("Sector code", _sectorFilter));
        stack.Children.Add(RangeLabeled("Distance from Sol (ly)", null, _maximumLocalDistance));
        stack.Children.Add(RangeLabeled("Galactocentric radius (ly)", _minimumRadialDistance, _maximumRadialDistance));
        stack.Children.Add(RangeLabeled("Galactic north Z (ly)", _minimumNorth, _maximumNorth));
        stack.Children.Add(RangeLabeled("Luminosity (L☉)", _minimumLuminosity, null));
        stack.Children.Add(RangeLabeled("Absolute magnitude (brighter than)", _maximumAbsoluteMagnitude, null));
        stack.Children.Add(_namedOnly);
        stack.Children.Add(_solSectorOnly);
        var filterButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        filterButtons.Children.Add(QuietButton("All", (_, _) => ClearFilters()));
        filterButtons.Children.Add(QuietButton("Near Sol", (_, _) => SetFilterPreset(FilterPreset.NearSol)));
        filterButtons.Children.Add(QuietButton("Sol slice", (_, _) => SetFilterPreset(FilterPreset.SolSlice)));
        filterButtons.Children.Add(QuietButton("Bright", (_, _) => SetFilterPreset(FilterPreset.Bright)));
        stack.Children.Add(filterButtons);
        _filterReadout.TextWrapping = TextWrapping.Wrap;
        _filterReadout.FontSize = 12;
        _filterReadout.Foreground = GraphicalProfile.TextBrush;
        _filterReadout.Opacity = 0.78;
        stack.Children.Add(_filterReadout);

        stack.Children.Add(Section("Add waypoint"));
        stack.Children.Add(Muted("Coordinates are local to the anchor: coreward, spinward, north; all distances are light-years."));
        stack.Children.Add(Labeled("Name", _name));
        stack.Children.Add(Labeled("Coreward Δ", _coreward));
        stack.Children.Add(Labeled("Spinward Δ", _spinward));
        stack.Children.Add(Labeled("North Δ", _north));
        stack.Children.Add(PrimaryButton("Add waypoint", (_, _) => AddWaypoint()));

        stack.Children.Add(Section("Route planning"));
        stack.Children.Add(Labeled("From", _from));
        stack.Children.Add(Labeled("To", _to));
        stack.Children.Add(Labeled("Maximum hop (ly)", _maximumHop));
        var routeButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        routeButtons.Children.Add(PrimaryButton("Plan route", (_, _) => PlanRoute()));
        routeButtons.Children.Add(QuietButton("Clear", (_, _) => ClearRoute()));
        stack.Children.Add(routeButtons);
        _routeReadout.TextWrapping = TextWrapping.Wrap;
        _routeReadout.Foreground = GraphicalProfile.TextBrush;
        _routeReadout.FontSize = 12;
        _routeReadout.Text = "No route selected.";
        stack.Children.Add(_routeReadout);

        stack.Children.Add(Section("Legend"));
        stack.Children.Add(Muted("Dot size follows catalog luminosity with the existing visibility floor. Color is spectral: blue-white O/B/A/F · pale yellow G · amber K · red-orange M · violet cool dwarfs · orange ring = Sol/anchor."));
        return new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
    }

    void RefreshMap()
    {
        var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault();
        if (anchor is null)
        {
            _map.SetMap([]);
            _map.SetShipMarker(0, 0, visible: false);
            _networkEdges = [];
            UpdateRouteOptions();
            return;
        }

        var candidateStars = CandidateStars();
        var filter = CurrentFilter();
        var matchedStars = candidateStars
            .Where(star => filter.Matches(star, anchor, _project))
            .ToArray();
        var visibleStars = matchedStars.ToList();
        if (!visibleStars.Any(star => string.Equals(star.Id, anchor.Id, StringComparison.OrdinalIgnoreCase)))
            visibleStars.Insert(0, anchor);
        var points = visibleStars.Select(star =>
        {
            var projected = CartographyProjectionMath.Project(star, anchor, _projection);
            return new StarMapPoint
            {
                Id = star.Id,
                Label = _showLabels.IsChecked == true
                    || string.Equals(star.Id, anchor.Id, StringComparison.OrdinalIgnoreCase)
                    ? star.Name
                    : null,
                X = projected.X,
                Y = projected.Y,
                Radius = Radius(star),
                Brush = SpectralBrush(star.SpectralClass),
            };
        }).ToList();
        var mapEdges = new List<StarMapEdge>();
        if (_solSectorView)
        {
            var frame = BuildSolSectorFrame(anchor);
            points.AddRange(frame.Points);
            mapEdges.AddRange(frame.Edges);
        }
        if (_projection == CartographyProjection.GalacticPlane)
        {
            var horizontalExtent = points.Max(point => Math.Abs(point.X));
            points.Add(new StarMapPoint { Id = GalacticViewportLeftId, X = -horizontalExtent, Y = 0, Radius = 0 });
            points.Add(new StarMapPoint { Id = GalacticViewportRightId, X = horizontalExtent, Y = 0, Radius = 0 });
        }

        var plottedSpan = Span(points);
        _fitMinimumScale = _projection == CartographyProjection.GalacticPlane && plottedSpan > 2_000
            ? 0.01
            : 0.5;
        _map.WorldGridStep = GridStep(points);
        _coreDirectionHost.IsVisible = _projection == CartographyProjection.GalacticPlane;
        _coreDirection.Text = _solSectorView
            ? $"↑  Galactic coreward  ·  {CartographySectors.SolSectorCode}  ·  3.6° sector slice  ·  Sol is inside, not at the boundary"
            : "↑  Galactic coreward  ·  Galactic core is beyond this local-scale view";
        var radialStart = CartographySectors.SolRadialBand * _project.SectorBandLy;
        var radialEnd = (CartographySectors.SolRadialBand + 1) * _project.SectorBandLy;
        _fieldReadout.Text = _solSectorView
            ? $"Session-only map. It does not read or write books. Sol sector: {matchedStars.Length.ToString("N0", CultureInfo.InvariantCulture)} matches of {candidateStars.Count.ToString("N0", CultureInfo.InvariantCulture)} systems · {radialStart:0}-{radialEnd:0} ly radial band · 3.6° azimuth slice."
            : $"Session-only map. It does not read or write books. Plotted field: {matchedStars.Length.ToString("N0", CultureInfo.InvariantCulture)} of {candidateStars.Count.ToString("N0", CultureInfo.InvariantCulture)} systems.";
        _filterReadout.Text = filter.IsActive
            ? $"{matchedStars.Length.ToString("N0", CultureInfo.InvariantCulture)} filter matches · Sol anchor retained for orientation."
            : $"{candidateStars.Count.ToString("N0", CultureInfo.InvariantCulture)} systems visible · no filters active.";
        _scaleReadout.Text = _solSectorView
            ? "The Sol-sector view uses the full radial/azimuth frame; stars remain at their actual galactocentric positions."
            : "Galactic plane fits the plotted field at local scale; the top indicator keeps coreward visible without collapsing the catalog.";

        var visibleIds = visibleStars
            .Select(star => star.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var maximumHop = MaximumHopLy();
        _networkEdges = _showNetwork.IsChecked == true
            ? CartographyRoutePlanner.BuildNetwork(_project, maximumHop)
                .Where(edge => visibleIds.Contains(edge.FromId) && visibleIds.Contains(edge.ToId))
                .ToArray()
            : [];
        if (_showNetwork.IsChecked == true)
            mapEdges.AddRange(ToMapEdges(_networkEdges, 1.2));
        var visibleEdges = mapEdges;
        _map.SetMap(points, visibleEdges);
        var projectedAnchor = CartographyProjectionMath.Project(anchor, anchor, _projection);
        _map.SetShipMarker(projectedAnchor.X, projectedAnchor.Y);
        _map.SetRoute(ToMapEdges(
            _highlightedEdges.Where(edge => visibleIds.Contains(edge.FromId) && visibleIds.Contains(edge.ToId)).ToArray(),
            3.0));
        _miniMap.SetScene(
            points,
            visibleEdges,
            anchor.Id,
            projectedAnchor.X,
            projectedAnchor.Y,
            _map.WorldCenterX,
            _map.WorldCenterY,
            _map.Scale,
            _map.Bounds.Size);
        var (sectorStart, sectorEnd) = CartographySectors.GlobalAngularBounds(
            _project,
            CartographySectors.SolAngularSlice);
        _miniMap.SetGalaxyOverview(
            _project.GalaxyRadiusLy,
            anchor.X,
            anchor.Y,
            CartographySectors.SolRadialBand * _project.SectorBandLy,
            (CartographySectors.SolRadialBand + 1) * _project.SectorBandLy,
            sectorStart,
            sectorEnd,
            CartographySectors.SolGalactocentricAzimuthDegrees,
            CartographySectors.SolSectorCode,
            _solSectorView);
        UpdateRouteOptions();
        UpdateSelectionReadout();
        if (!_fitted)
            FitMap();
        UpdateMiniMapCamera();
    }

    void AddWaypoint()
    {
        if (!TryNumber(_coreward.Text, out var coreward)
            || !TryNumber(_spinward.Text, out var spinward)
            || !TryNumber(_north.Text, out var north)
            || string.IsNullOrWhiteSpace(_name.Text))
        {
            _routeReadout.Text = "Enter a name and numeric local coordinates.";
            return;
        }

        var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault();
        if (anchor is null)
        {
            _routeReadout.Text = "Add an anchor point before adding local waypoints.";
            return;
        }

        var name = _name.Text.Trim();
        _project.AddStar(new CartographyStar(
            _project.AllocateId(name),
            name,
            anchor.X - coreward,
            anchor.Y + spinward,
            anchor.Z + north));
        _name.Text = "New waypoint";
        _coreward.Text = "0";
        _spinward.Text = "0";
        _north.Text = "0";
        _fitted = false;
        RefreshMap();
        FitMap();
    }

    void PlanRoute()
    {
        var from = SelectedId(_from);
        var to = SelectedId(_to);
        if (from is null || to is null)
        {
            _routeReadout.Text = "Choose both route endpoints.";
            return;
        }

        var result = CartographyRoutePlanner.FindRoute(_project, from, to, MaximumHopLy());
        if (result is null)
        {
            _highlightedEdges = [];
            _routeReadout.Text = "No path exists within the current maximum-hop limit.";
            RefreshMap();
            return;
        }

        _highlightedEdges = result.Edges;
        var names = string.Join(" → ", result.Points.Select(point => point.Name));
        _routeReadout.Text = $"{names}\n{result.Edges.Count} hops · {result.DistanceLy:0.0} ly total · max hop {MaximumHopLy():0.0} ly";
        RefreshMap();
    }

    void ClearRoute()
    {
        _highlightedEdges = [];
        _routeReadout.Text = "No route selected.";
        RefreshMap();
    }

    void OnStarSelected(string id)
    {
        if (string.Equals(id, GalacticViewportLeftId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, GalacticViewportRightId, StringComparison.OrdinalIgnoreCase)
            || id.StartsWith(SolSectorFramePrefix, StringComparison.OrdinalIgnoreCase))
        {
            _map.SelectedId = null;
            return;
        }
        _selectedId = id;
        UpdateSelectionReadout();
    }

    void OnEdgeSelected(string id)
    {
        var edge = _highlightedEdges.Concat(_networkEdges).FirstOrDefault(candidate =>
            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        if (edge is null)
            return;
        var from = _project.Stars.FirstOrDefault(star => star.Id == edge.FromId)?.Name ?? edge.FromId;
        var to = _project.Stars.FirstOrDefault(star => star.Id == edge.ToId)?.Name ?? edge.ToId;
        _routeReadout.Text = $"{from} → {to}\n{edge.DistanceLy:0.0} ly · {edge.BandTag} edge";
    }

    void UpdateSelectionReadout()
    {
        if (_selectedId is null)
            return;
        var star = _project.Stars.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, _selectedId, StringComparison.OrdinalIgnoreCase));
        var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault();
        if (star is null || anchor is null)
            return;

        var local = CartographyProjectionMath.Project(star, anchor, CartographyProjection.LocalPlane);
        var sector = CartographySectors.Describe(star, _project);
        _selectionReadout.Text = $"{star.Name}\nGlobal: X {star.X:0.0} ly · Y {star.Y:0.0} ly · Z {star.Z:0.0} ly\nLocal: coreward {local.X:0.0} ly · spinward {local.Y:0.0} ly · north {star.Z - anchor.Z:0.0} ly\nSector {sector.Detail}";
    }

    void UpdateRouteOptions()
    {
        var options = _project.Stars
            .Select(star => new PointOption(star.Id, star.Name))
            .ToArray();
        var oldFrom = SelectedId(_from);
        var oldTo = SelectedId(_to);
        _from.ItemsSource = options;
        _to.ItemsSource = options;
        _from.SelectedItem = options.FirstOrDefault(option => option.Id == oldFrom) ?? options.FirstOrDefault();
        _to.SelectedItem = options.FirstOrDefault(option => option.Id == oldTo) ?? options.Skip(1).FirstOrDefault() ?? options.FirstOrDefault();
    }

    void SetProjection(CartographyProjection projection)
    {
        _solSectorView = false;
        _projection = projection;
        UpdateToolbarState();
        _fitted = false;
        RefreshMap();
        FitMap();
    }

    void UpdateToolbarState()
    {
        SetChoiceState(_galacticPlaneButton, !_solSectorView && _projection == CartographyProjection.GalacticPlane);
        SetChoiceState(_solSectorButton, _solSectorView);
        SetChoiceState(_localPlaneButton, !_solSectorView && _projection == CartographyProjection.LocalPlane);
        SetChoiceState(_corewardElevationButton, !_solSectorView && _projection == CartographyProjection.CorewardElevation);
        SetChoiceState(_spinwardElevationButton, !_solSectorView && _projection == CartographyProjection.SpinwardElevation);
    }

    static void SetChoiceState(Button? button, bool active)
    {
        if (button is not null)
            button.BorderThickness = new Thickness(0, 0, 0, active ? 1 : 0);
    }

    IReadOnlyList<CartographyStar> CandidateStars() => _solSectorView
        ? _project.Stars.Where(star => CartographySectors.IsSolSector(star, _project)).ToArray()
        : _project.Stars;

    CartographyFilter CurrentFilter() => new(
        _filterSearch.Text ?? string.Empty,
        (_spectralFilter.SelectedItem as FilterChoice)?.Value ?? CartographySpectralFilter.All,
        NumberValue(_maximumLocalDistance.Value),
        NumberValue(_minimumRadialDistance.Value),
        NumberValue(_maximumRadialDistance.Value),
        NumberValue(_minimumNorth.Value),
        NumberValue(_maximumNorth.Value),
        NumberValue(_minimumLuminosity.Value),
        NumberValue(_maximumAbsoluteMagnitude.Value),
        _sectorFilter.Text ?? string.Empty,
        _namedOnly.IsChecked == true,
        _solSectorOnly.IsChecked == true);

    CartographyProject FilteredProjectForExport()
    {
        var anchor = _project.Anchor ?? _project.Stars.FirstOrDefault()
            ?? throw new InvalidOperationException("A cartography map needs at least one point.");
        var filter = CurrentFilter();
        var stars = CandidateStars()
            .Where(star => filter.Matches(star, anchor, _project))
            .ToList();
        if (!stars.Any(star => string.Equals(star.Id, anchor.Id, StringComparison.OrdinalIgnoreCase)))
            stars.Insert(0, anchor);

        var exportProject = new CartographyProject
        {
            Title = filter.IsActive ? $"{_project.Title} · filtered" : _project.Title,
            AnchorId = _project.AnchorId,
            PrimeReferenceDegrees = _project.PrimeReferenceDegrees,
            PrimeReferenceLabel = _project.PrimeReferenceLabel,
            GalaxyRadiusLy = _project.GalaxyRadiusLy,
            SectorBandLy = _project.SectorBandLy,
            SectorAngularSlices = _project.SectorAngularSlices,
        };
        foreach (var star in stars)
            exportProject.AddStar(star);
        return exportProject;
    }

    void FilterChanged()
    {
        if (_suppressFilterEvents)
            return;

        _selectedId = null;
        _map.SelectedId = null;
        _fitted = false;
        RefreshMap();
    }

    void ClearFilters() => SetFilterPreset(null);

    void SetFilterPreset(FilterPreset? preset)
    {
        _suppressFilterEvents = true;
        _filterSearch.Text = string.Empty;
        _spectralFilter.SelectedIndex = 0;
        _sectorFilter.Text = string.Empty;
        _maximumLocalDistance.Value = null;
        _minimumRadialDistance.Value = null;
        _maximumRadialDistance.Value = null;
        _minimumNorth.Value = null;
        _maximumNorth.Value = null;
        _minimumLuminosity.Value = null;
        _maximumAbsoluteMagnitude.Value = null;
        _namedOnly.IsChecked = false;
        _solSectorOnly.IsChecked = false;

        switch (preset)
        {
            case FilterPreset.NearSol:
                _maximumLocalDistance.Value = 100;
                break;
            case FilterPreset.SolSlice:
                _solSectorOnly.IsChecked = true;
                break;
            case FilterPreset.Bright:
                _minimumLuminosity.Value = 1;
                break;
        }

        _suppressFilterEvents = false;
        FilterChanged();
    }

    (IReadOnlyList<StarMapPoint> Points, IReadOnlyList<StarMapEdge> Edges) BuildSolSectorFrame(CartographyStar anchor)
    {
        var corners = CartographySectors.SectorCorners(
            _project,
            CartographySectors.SolAngularSlice,
            CartographySectors.SolRadialBand);
        var ids = Enumerable.Range(0, corners.Count)
            .Select(index => $"{SolSectorFramePrefix}-{index}")
            .ToArray();
        var points = corners.Select((corner, index) =>
        {
            var global = CartographySectors.PolarToCartesian(corner.RadiusLy, corner.AngleDegrees);
            var frameStar = new CartographyStar(ids[index], string.Empty, global.X, global.Y, 0);
            var projected = CartographyProjectionMath.Project(
                frameStar,
                anchor,
                CartographyProjection.GalacticPlane);
            return new StarMapPoint
            {
                Id = ids[index],
                X = projected.X,
                Y = projected.Y,
                Radius = 0,
            };
        }).ToList();
        var (startAngle, endAngle) = CartographySectors.GlobalAngularBounds(
            _project,
            CartographySectors.SolAngularSlice);
        var centerAngle = (startAngle + endAngle) / 2;
        var centerIds = new[]
        {
            $"{SolSectorFramePrefix}-inner-center",
            $"{SolSectorFramePrefix}-outer-center",
        };
        foreach (var (id, radius) in centerIds.Zip(
                     new[]
                     {
                         CartographySectors.SolRadialBand * _project.SectorBandLy,
                         (CartographySectors.SolRadialBand + 1) * _project.SectorBandLy,
                     }))
        {
            var global = CartographySectors.PolarToCartesian(radius, centerAngle);
            var frameStar = new CartographyStar(id, string.Empty, global.X, global.Y, 0);
            var projected = CartographyProjectionMath.Project(
                frameStar,
                anchor,
                CartographyProjection.GalacticPlane);
            points.Add(new StarMapPoint
            {
                Id = id,
                X = projected.X,
                Y = projected.Y,
                Radius = 0,
            });
        }

        var edges = new List<StarMapEdge>();
        for (var index = 0; index < ids.Length; index++)
        {
            edges.Add(new StarMapEdge
            {
                FromId = ids[index],
                ToId = ids[(index + 1) % ids.Length],
                BandTag = "primary",
                Width = 1.5,
            });
        }
        edges.Add(new StarMapEdge
        {
            FromId = centerIds[0],
            ToId = centerIds[1],
            BandTag = "secondary",
            Width = 1.1,
        });
        return (points, edges);
    }

    void FitMap()
    {
        if (_map.Points is not { Count: > 0 } || _map.Bounds.Width <= 1 || _map.Bounds.Height <= 1)
            return;
        _map.UpdateLayout();
        _map.FitToPoints(minScale: _fitMinimumScale);
        _fitted = true;
        UpdateMiniMapCamera();
    }

    void ZoomMap(double factor)
    {
        _map.ZoomBy(factor);
        _fitted = true;
        UpdateMiniMapCamera();
    }

    void ToggleMapExpanded()
    {
        if (_toolsColumn is null || _toolsPanel is null)
            return;

        var expanded = _toolsColumn.Width.IsAbsolute && _toolsColumn.Width.Value <= 1;
        _toolsColumn.Width = expanded ? new GridLength(320) : new GridLength(0);
        _toolsPanel.IsVisible = expanded;
        if (_expandMapButton is not null)
            _expandMapButton.Content = expanded ? "Expand map" : "Show tools";
        UpdateMiniMapCamera();
    }

    void UpdateMiniMapCamera() => _miniMap.SetCamera(
        _map.WorldCenterX,
        _map.WorldCenterY,
        _map.Scale,
        _map.Bounds.Size);

    static double GridStep(IReadOnlyList<StarMapPoint> points)
    {
        var span = Span(points);
        return span switch
        {
            > 5_000 => 1_000,
            > 1_000 => 250,
            > 300 => 50,
            _ => 10,
        };
    }

    static double Span(IReadOnlyList<StarMapPoint> points)
    {
        if (points.Count == 0)
            return 0;

        var minX = points.Min(point => point.X);
        var maxX = points.Max(point => point.X);
        var minY = points.Min(point => point.Y);
        var maxY = points.Max(point => point.Y);
        return Math.Max(maxX - minX, maxY - minY);
    }

    double MaximumHopLy() => (double)(_maximumHop.Value ?? 10);

    string? SelectedId(ComboBox box) => (box.SelectedItem as PointOption)?.Id;

    static bool TryNumber(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value);

    static double? NumberValue(decimal? value) => value is { } number ? (double)number : null;

    static NumericUpDown OptionalNumber(double minimum, double maximum, double increment, string format) => new()
    {
        Minimum = (decimal)minimum,
        Maximum = (decimal)maximum,
        Increment = (decimal)increment,
        FormatString = format,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    static double Radius(CartographyStar star) => CartographyVisuals.Radius(star);

    static IBrush SpectralBrush(SpectralClass spectralClass) => spectralClass switch
    {
        SpectralClass.O or SpectralClass.B => HotBlueBrush,
        SpectralClass.A or SpectralClass.F => BlueWhiteBrush,
        SpectralClass.G => SolarBrush,
        SpectralClass.K => AmberBrush,
        SpectralClass.M => RedOrangeBrush,
        SpectralClass.L or SpectralClass.T or SpectralClass.Y => CoolDwarfBrush,
        SpectralClass.WD => WhiteDwarfBrush,
        _ => UnknownStarBrush,
    };

    static IReadOnlyList<StarMapEdge> ToMapEdges(IReadOnlyList<CartographyRouteEdge> edges, double width) =>
        edges.Select(edge => new StarMapEdge
        {
            Id = edge.Id,
            FromId = edge.FromId,
            ToId = edge.ToId,
            BandTag = edge.BandTag,
            Width = width,
        }).ToArray();

    static TextBlock Section(string text) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeight.SemiBold,
        Foreground = GraphicalProfile.TextBrush,
        Margin = new Thickness(0, 7, 0, 0),
    };

    static TextBlock Muted(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
        Foreground = GraphicalProfile.TextBrush,
        Opacity = 0.68,
    };

    static Control Labeled(string label, Control input)
    {
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = label, FontSize = 11, Foreground = GraphicalProfile.TextBrush, Opacity = 0.72 },
                input,
            },
        };
    }

    static Control RangeLabeled(string label, NumericUpDown? minimum, NumericUpDown? maximum)
    {
        var range = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 6,
        };
        if (minimum is not null)
        {
            var minimumControl = Labeled("Min", minimum);
            Grid.SetColumn(minimumControl, 0);
            range.Children.Add(minimumControl);
        }

        if (maximum is not null)
        {
            var maximumControl = Labeled(minimum is null ? "Max" : "Max", maximum);
            Grid.SetColumn(maximumControl, minimum is null ? 0 : 1);
            range.Children.Add(maximumControl);
        }

        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = label, FontSize = 11, Foreground = GraphicalProfile.TextBrush, Opacity = 0.72 },
                range,
            },
        };
    }

    static Button PrimaryButton(string text, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var button = new Button
        {
            Content = text,
            Background = GraphicalProfile.ActionBrush,
            Foreground = GraphicalProfile.OnActionBrush,
            Padding = new Thickness(10, 5),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        button.Click += click;
        return button;
    }

    static Button QuietButton(string text, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var button = new Button
        {
            Content = text,
            Background = Brushes.Transparent,
            Foreground = GraphicalProfile.TextBrush,
            Padding = new Thickness(8, 5),
        };
        button.Click += click;
        return button;
    }

    static Button MapButton(
        string text,
        EventHandler<Avalonia.Interactivity.RoutedEventArgs> click,
        string tooltip)
    {
        var button = QuietButton(text, click);
        ToolTip.SetTip(button, tooltip);
        button.Padding = new Thickness(8, 3);
        button.BorderBrush = GraphicalProfile.BorderBrush;
        button.BorderThickness = new Thickness(1);
        return button;
    }

    static Button ChoiceButton(string text, bool active, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var button = QuietButton(text, click);
        button.BorderBrush = GraphicalProfile.BorderBrush;
        button.BorderThickness = new Thickness(0, 0, 0, active ? 1 : 0);
        return button;
    }

    sealed record PointOption(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    sealed record FilterChoice(string Label, CartographySpectralFilter Value)
    {
        public override string ToString() => Label;
    }

    sealed record CatalogVolumeChoice(CartographyCatalogVolume Volume)
    {
        public override string ToString() => CartographyCatalogVolumes.DisplayLabel(Volume);
    }

    enum FilterPreset
    {
        NearSol,
        SolSlice,
        Bright,
    }
}
