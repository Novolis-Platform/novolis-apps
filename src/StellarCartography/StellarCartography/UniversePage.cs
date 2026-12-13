using Avalonia;
using Avalonia.Controls;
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
    readonly Border _mapHost;
    readonly Border _editor;
    UniverseDocument _document;
    CartographyProject _project;
    string? _selectedId;
    bool _busy;
    bool _wide;
    bool _offeredWideCatalog;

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
        foreach (var kind in Enum.GetValues<CartographyStarKind>())
            _kind.Items.Add(kind.ToString());
        _kind.SelectedIndex = 0;
        foreach (var volume in new[] { "150pc", "250pc", "500pc" })
            _catalog.Items.Add(volume);
        _catalog.SelectedItem = _document.Catalog;
        _catalog.SelectionChanged += (_, _) => ChangeCatalog();

        _mapHost = new Border
        {
            Margin = new Thickness(8, 0, 8, 8),
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Child = _map,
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
            _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star), MinHeight = 240 });
            _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 220 });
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
    }

    Control Bar()
    {
        var bar = new StackPanel { Spacing = 8, Margin = new Thickness(12, 8) };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Title("Universe"));
        row.Children.Add(_catalog);
        row.Children.Add(Action("Save", (_, _) => Save()));
        row.Children.Add(Action("Sign in", async (_, _) => await Run(() => _sync.SignInAsync(CancellationToken.None), "Signed in.")));
        row.Children.Add(Action("Pull", async (_, _) => await Pull()));
        row.Children.Add(Action("Push", async (_, _) => await Push()));
        bar.Children.Add(row);
        bar.Children.Add(_status);
        return bar;
    }

    StackPanel Form()
    {
        var form = new StackPanel { Margin = new Thickness(12), Spacing = 8 };
        form.Children.Add(Label("Find a star"));
        var searchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _search.Width = 200;
        searchRow.Children.Add(_search);
        searchRow.Children.Add(Action("Search", (_, _) => Search()));
        form.Children.Add(searchRow);
        form.Children.Add(_hits);
        form.Children.Add(Label("This place"));
        form.Children.Add(_selected);
        form.Children.Add(_fiction);
        form.Children.Add(_kind);
        form.Children.Add(_note);
        form.Children.Add(Action("Remember this", (_, _) => Remember()));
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
            _hits.Children.Add(Action(star.Name + "  " + star.Id, (_, _) => Select(id)));
        }

        RefreshMap(fit: false);
    }

    void Select(string id)
    {
        _selectedId = id;
        var star = _project.Stars.FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        if (star is null)
            return;
        var place = _document.Find(id);
        _selected.Text = star.Name + "\nCatalog id " + star.Id;
        _fiction.Text = place?.FictionName ?? "";
        _note.Text = place?.Note ?? "";
        _kind.SelectedItem = place?.Kind ?? star.Kind.ToString();
        _map.SelectedId = id;
    }

    void OnStarSelected(string id) => Dispatcher.UIThread.Post(() => Select(id));

    void Remember()
    {
        if (_selectedId is null)
        {
            SetStatus("Select a star first.");
            return;
        }

        var star = _project.Stars.First(candidate => string.Equals(candidate.Id, _selectedId, StringComparison.OrdinalIgnoreCase));
        var kind = Enum.TryParse<CartographyStarKind>(_kind.SelectedItem as string, out var parsed)
            ? parsed
            : CartographyStarKind.Star;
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
        Select(star.Id);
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
            _decided.Children.Add(Action(label + " · " + place.Kind, (_, _) => Select(id)));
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

        var query = (_search.Text ?? "").Trim();
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { anchor.Id };
        foreach (var place in _document.Places)
            wanted.Add(place.Id);
        if (query.Length > 0)
        {
            foreach (var star in _project.Stars.Where(star =>
                star.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || star.Id.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(12))
                wanted.Add(star.Id);
        }

        var points = new List<StarMapPoint>(_project.Stars.Count);
        foreach (var star in _project.Stars)
        {
            var projected = CartographyProjectionMath.Project(star, anchor, CartographyProjection.LocalPlane);
            var named = wanted.Contains(star.Id);
            points.Add(new StarMapPoint
            {
                Id = star.Id,
                Label = named ? star.Name : null,
                X = projected.X,
                Y = projected.Y,
                Radius = Radius(star),
                Brush = BrushFor(star.SpectralClass),
            });
        }

        _map.SetMap(points);
        _map.SetShipMarker(0, 0, visible: false);
        if (fit && points.Count > 0)
            _map.FitToPoints();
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

    static Button Action(string label, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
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
        button.Click += click;
        return button;
    }
}
