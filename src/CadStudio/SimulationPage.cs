using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Cad.Primitives;

namespace CadStudio;

/// <summary>Simulation findings manager: multi-select, show all, and show selected.</summary>
internal sealed class SimulationPage : UserControl
{
    private readonly ListBox _findings = new()
    {
        SelectionMode = SelectionMode.Multiple,
    };
    private readonly TextBlock _summary = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Foreground = GraphicalProfile.TextBrush,
    };
    private readonly ProgressBar _progress = new()
    {
        IsIndeterminate = true,
        IsVisible = false,
        Height = 6,
        Minimum = 0,
        Maximum = 1,
    };
    private readonly Button _showAll;
    private readonly Button _showSelected;
    private Action<IReadOnlyList<string>>? _marksChanged;
    private Action<string?>? _findingActivated;
    private IReadOnlyList<CadStudioFinding> _current = [];
    private bool _showSelectedOnly;

    public SimulationPage()
    {
        AgentProperties.SetId(_findings, "cad.studio.simulation.findings");
        AgentProperties.SetId(_progress, "cad.studio.simulation.progress");
        AgentProperties.SetId(_summary, "cad.studio.simulation.summary");
        _showAll = ActionButton("Show all", "cad.studio.simulation.showAll", ShowAll);
        _showSelected = ActionButton("Show selected", "cad.studio.simulation.showSelected", ShowSelected);
        _findings.SelectionChanged += (_, _) =>
        {
            StyleFindingRows();
            if (_showSelectedOnly)
                PublishMarks();
        };

        var actions = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { _showAll, _showSelected },
        };

        var body = new DockPanel { Margin = new Thickness(6) };
        var header = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 8),
            Children =
            {
                new TextBlock
                {
                    Text = "Findings",
                    FontWeight = FontWeight.SemiBold,
                    Foreground = GraphicalProfile.TextBrush,
                },
                _summary,
                _progress,
                actions,
            },
        };
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);
        body.Children.Add(_findings);
        Content = body;
        StyleShowButtons();
    }

    public void SetMarksChanged(Action<IReadOnlyList<string>> marksChanged) =>
        _marksChanged = marksChanged;

    public void SetFindingActivated(Action<string?> findingActivated) =>
        _findingActivated = findingActivated;

    public bool HasResults { get; private set; }

    public void ShowPending()
    {
        HasResults = false;
        _summary.Text = "Checking geometry…";
        _progress.IsVisible = true;
        _showAll.IsEnabled = false;
        _showSelected.IsEnabled = false;
    }

    public void Refresh(CadDocument document, string? documentPath) =>
        Show(CadStudioSimulation.Check(document, documentPath));

    public void Show(IReadOnlyList<CadStudioFinding> findings)
    {
        HasResults = true;
        _progress.IsVisible = false;
        _showAll.IsEnabled = true;
        _showSelected.IsEnabled = true;
        _current = findings;
        _summary.Text = CadStudioSimulation.Summary(_current);
        _findings.ItemsSource = _current.Select((finding, index) => CreateFindingRow(finding, index)).ToList();
        StyleFindingRows();
        PublishMarks();
    }

    public void ClearMarks()
    {
        _showSelectedOnly = false;
        StyleShowButtons();
        _marksChanged?.Invoke([]);
    }

    private void ShowAll()
    {
        _showSelectedOnly = false;
        StyleShowButtons();
        PublishMarks();
    }

    private void ShowSelected()
    {
        _showSelectedOnly = true;
        StyleShowButtons();
        PublishMarks();
    }

    private void PublishMarks()
    {
        _marksChanged?.Invoke(MarkedNames());
    }

    private IReadOnlyList<string> MarkedNames()
    {
        var source = _showSelectedOnly ? SelectedFindings() : _current;
        return source
            .Select(f => f.EntityName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Cast<string>()
            .ToList();
    }

    private IReadOnlyList<CadStudioFinding> SelectedFindings()
    {
        if (_findings.SelectedItems is null)
            return [];
        return _findings.SelectedItems
            .OfType<Control>()
            .Select(row => row.Tag)
            .OfType<CadStudioFinding>()
            .ToList();
    }

    private void StyleShowButtons()
    {
        StyleToggle(_showAll, !_showSelectedOnly);
        StyleToggle(_showSelected, _showSelectedOnly);
    }

    private static void StyleToggle(Button button, bool on)
    {
        button.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        button.Background = on ? GraphicalProfile.AccentFillBrush : GraphicalProfile.RaisedBrush;
        button.Foreground = on ? GraphicalProfile.OnAccentFillBrush : GraphicalProfile.TextBrush;
    }

    private static Button ActionButton(string text, string id, Action action)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(8, 4),
            Margin = new Thickness(0, 0, 6, 0),
        };
        AgentProperties.SetId(button, id);
        button.Click += (_, _) => action();
        return button;
    }

    private Control CreateFindingRow(CadStudioFinding finding, int index)
    {
        var severity = new TextBlock
        {
            Text = finding.Severity.ToUpperInvariant(),
            FontWeight = FontWeight.SemiBold,
            Width = 52,
            VerticalAlignment = VerticalAlignment.Top,
            Foreground = finding.Severity == "error"
                ? new SolidColorBrush(Color.FromRgb(220, 72, 72))
                : GraphicalProfile.TextBrush,
        };
        var message = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(finding.EntityName)
                ? finding.Message
                : $"{finding.EntityName}: {finding.Message}",
            TextWrapping = TextWrapping.Wrap,
            Foreground = GraphicalProfile.TextBrush,
        };
        var row = new Border
        {
            Padding = new Thickness(4, 4),
            Margin = new Thickness(0, 1),
            Background = GraphicalProfile.RaisedBrush,
            Child = new DockPanel
            {
                Children = { severity, message },
            },
        };
        DockPanel.SetDock(severity, Dock.Left);
        row.Tag = finding;
        AgentProperties.SetId(row, $"cad.studio.simulation.finding.{index}");
        row.PointerPressed += (_, e) =>
        {
            SelectFindingRow(row, e.KeyModifiers);
            _findingActivated?.Invoke(finding.EntityName);
        };
        return row;
    }

    private void SelectFindingRow(Control row, KeyModifiers modifiers)
    {
        if (_findings.SelectedItems is null)
            return;
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            if (_findings.SelectedItems.Contains(row))
                _findings.SelectedItems.Remove(row);
            else
                _findings.SelectedItems.Add(row);
        }
        else if (modifiers.HasFlag(KeyModifiers.Shift) && _findings.SelectedItems.Count > 0)
        {
            SelectFindingRange(row);
        }
        else
        {
            _findings.SelectedItem = row;
        }

        StyleFindingRows();
        if (_showSelectedOnly)
            PublishMarks();
    }

    private void SelectFindingRange(Control row)
    {
        if (_findings.ItemsSource is not IList<Control> rows || _findings.SelectedItems is null)
            return;
        var anchor = _findings.SelectedItems.OfType<Control>().FirstOrDefault();
        var start = anchor is null ? 0 : rows.IndexOf(anchor);
        var end = rows.IndexOf(row);
        if (start < 0 || end < 0)
            return;
        if (start > end)
            (start, end) = (end, start);
        _findings.SelectedItems.Clear();
        for (var i = start; i <= end; i++)
            _findings.SelectedItems.Add(rows[i]);
    }

    private void StyleFindingRows()
    {
        if (_findings.ItemsSource is not IEnumerable<Control> rows)
            return;
        var selected = _findings.SelectedItems?.OfType<Control>().ToHashSet() ?? [];
        foreach (var row in rows.OfType<Border>())
        {
            row.Background = selected.Contains(row)
                ? GraphicalProfile.AccentFillBrush
                : GraphicalProfile.RaisedBrush;
        }
    }
}
