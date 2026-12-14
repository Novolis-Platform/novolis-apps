using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Agent.Core;
using Novolis.Agent.Surface;
using SinsOfACapitalismTycoon.Cli;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Compact captain bridge used by the Android head. The simulation and agent
/// contract stay shared with desktop and CLI; only the control layout changes.
/// </summary>
internal sealed partial class MobileView : UserControl
{
    private readonly RunOptions _options;
    private readonly TextBlock _location = new();
    private readonly TextBlock _status = new();
    private readonly TextBlock _decision = new();
    private readonly TextBlock _manifest = new();
    private readonly TextBlock _feedback = new();
    private readonly TextBlock _goal = new();
    private readonly TextBlock _standing = new();
    private readonly TextBlock _hint = new();
    private Border _receipt = new();
    private readonly TextBox _destination = new();
    private readonly StackPanel _offers = new();
    private readonly Button _accept = new();
    private readonly Button _depart = new();
    private readonly Button _overhaul = new();
    private readonly Button _continue = new();
    private readonly Button _resume = new();
    private readonly Button _step = new();
    private readonly Button _travel = new();
    private readonly Button _save = new();
    private readonly Button _reload = new();
    private CancellationTokenSource _runCts = new();
    private int _spotIndex = -1;
    private string _offerSignature = "";
    private bool _receiptDismissed;
    private string _shownReceipt = "";
    private readonly DispatcherTimer _refreshTimer;

    private CampaignRunner.LiveSession? _session;
    private CaptainBridgeService? _bridgeService;
    private AgentSurface? _sessionSurface;
    private Task? _runTask;
    private bool _started;

    public MobileView(RunOptions options)
    {
        _options = options;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        _receipt = HaulChrome.ReceiptFrame(_feedback);

        _location.FontSize = 28;
        _location.FontWeight = FontWeight.SemiBold;
        _location.Foreground = HaulChrome.SkyInk;
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Foreground = HaulChrome.SkyMuted;
        _status.FontSize = 15;
        _decision.TextWrapping = TextWrapping.Wrap;
        _decision.Foreground = GraphicalProfile.TextBrush;
        _manifest.TextWrapping = TextWrapping.Wrap;
        _manifest.Foreground = HaulChrome.SkyMuted;
        _feedback.Foreground = GraphicalProfile.TextBrush;
        _goal.TextWrapping = TextWrapping.Wrap;
        _goal.Foreground = HaulChrome.SkyMuted;
        _goal.FontSize = 15;
        _goal.Text = "";
        _standing.Foreground = HaulChrome.SkyMuted;
        _standing.FontSize = 14;
        _standing.TextWrapping = TextWrapping.Wrap;
        _decision.FontSize = 16;
        _offers.Spacing = 8;
        _hint.TextWrapping = TextWrapping.Wrap;
        _hint.Foreground = HaulChrome.SkyMuted;

        _destination.PlaceholderText = "System id, only if you mean to fly empty";
        _destination.MinHeight = 48;
        _destination.FontSize = 16;
        _destination.FontFamily = GraphicalProfile.BodyFont;
        _destination.Background = GraphicalProfile.RaisedBrush;
        _destination.Foreground = GraphicalProfile.TextBrush;
        AgentProperties.SetId(_destination, "calypso.travelSystem", AgentRoleNames.TextBox);
        AgentProperties.SetId(_location, "calypso.voyage", AgentRoleNames.Other);
        AgentProperties.SetId(_decision, "calypso.decision", AgentRoleNames.Other);
        AgentProperties.SetId(_manifest, "calypso.manifest", AgentRoleNames.Other);
        AgentProperties.SetId(_feedback, "calypso.receipt", AgentRoleNames.Other);

        ConfigureButton(_accept, "Take load", "calypso.acceptSpot", CalypsoButtonKind.Primary, ExecuteAccept);
        ConfigureButton(_depart, "Leave", "calypso.depart", CalypsoButtonKind.Secondary, LeaveForDestination);
        ConfigureButton(_overhaul, "Request overhaul", "calypso.overhaul", CalypsoButtonKind.Secondary, () => Execute(AgentActionIds.Overhaul));
        _overhaul.IsVisible = false;
        ConfigureButton(_continue, "Run until the next pause", "calypso.continue", CalypsoButtonKind.Secondary, () => Execute(AgentActionIds.Continue));
        ConfigureButton(_resume, "Skip to the end of the run", "calypso.resume", CalypsoButtonKind.Quiet, () => Execute(AgentActionIds.Resume));
        ConfigureButton(_step, "Wait a day · free", "calypso.step", CalypsoButtonKind.Secondary, () => Execute(AgentActionIds.Step));
        ConfigureButton(_travel, "Fly to typed system", "calypso.travel", CalypsoButtonKind.Secondary, ExecuteTravel);
        ConfigureButton(_save, "Save checkpoint", "calypso.save", CalypsoButtonKind.Secondary, () => Execute(AgentActionIds.Save));
        ConfigureButton(_reload, "Reload last checkpoint", "", CalypsoButtonKind.Secondary, () => _ = ReloadLatestAsync());

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _refreshTimer.Tick += (_, _) =>
        {
            if (!ReferenceEquals(_renderedBridge, _session?.LastBridge))
                Refresh();
        };

        Content = BuildLayout();
        _location.Text = "Opening captain bridge…";
        AttachedToVisualTree += (_, _) => StartSession();
        DetachedFromVisualTree += (_, _) => StopSession();
    }

    private Control BuildLayout()
    {
        _location.FontSize = 32;
        _status.FontSize = 28;
        _status.FontWeight = FontWeight.SemiBold;
        _status.Foreground = HaulChrome.SkyInk;
        _goal.FontSize = 16;
        _standing.FontSize = 15;

        var header = new StackPanel
        {
            Spacing = 2,
            Children = { _location, _status, _goal, _standing, _manifest },
        };

        _destination.IsVisible = false;
        _travel.IsVisible = false;
        _continue.IsVisible = false;
        _resume.IsVisible = false;
        _save.IsVisible = false;
        _reload.IsVisible = false;
        _accept.IsVisible = false;
        _depart.IsVisible = false;
        _step.IsVisible = false;
        _receipt.IsVisible = false;
        _manifest.IsVisible = false;

        var orders = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                _exchangePanel,
                _offers,
                _accept,
                _depart,
                _step,
                _hint,
                _overhaul,
                _receipt,
                _destination,
                _travel,
                _continue,
                _save,
                _reload,
                _resume,
            },
        };

        var body = new StackPanel
        {
            Margin = new Thickness(12, 16, 12, 88),
            Spacing = 12,
            Children = { header, orders },
        };

        var scroll = new ScrollViewer
        {
            Content = body,
            Background = Brushes.Transparent,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return new Grid
        {
            Children = { HaulChrome.Starfield(), scroll },
        };
    }

    private static Border Card(string heading, params Control[] content)
    {
        var title = new TextBlock
        {
            Text = heading,
            FontWeight = FontWeight.SemiBold,
            Foreground = GraphicalProfile.MutedBrush,
            Margin = new Thickness(0, 0, 0, 4),
        };
        var body = new StackPanel { Children = { title } };
        body.Children.AddRange(content);
        return new Border
        {
            Background = GraphicalProfile.SurfaceBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10),
            Child = body,
        };
    }

    private static void ConfigureButton(
        Button button,
        string text,
        string agentId,
        CalypsoButtonKind kind,
        Action action)
    {
        var styled = CalypsoTheme.MakeButton(text, agentId, kind);
        button.Content = styled.Content;
        button.FontFamily = styled.FontFamily;
        button.FontSize = 16;
        button.FontWeight = styled.FontWeight;
        button.Background = styled.Background;
        button.Foreground = styled.Foreground;
        button.BorderBrush = styled.BorderBrush;
        button.BorderThickness = styled.BorderThickness;
        button.CornerRadius = new CornerRadius(8);
        button.MinHeight = 48;
        button.MinWidth = 120;
        button.Padding = new Thickness(14, 10);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        if (!string.IsNullOrEmpty(agentId))
            AgentProperties.SetId(button, agentId, AgentRoleNames.Button);
        button.Click += (_, _) => action();
    }

    private void StartSession()
    {
        if (_started)
            return;

        _started = true;
        _refreshTimer.Start();
        _runTask = RunSessionAsync();
    }

    private async Task RunSessionAsync()
    {
        try
        {
            var hours = _options.DaysHours > 0 ? _options.DaysHours : 30L * 24;
            var session = await Task.Run(() =>
            {
                var created = new CampaignRunner.LiveSession(
                    _options.Seed,
                    hours,
                    _options.Drama,
                    playerControl: true,
                    autopilot: _options.Autopilot,
                    localBoard: true,
                    lastTramp: _options.LastTramp);
                created.PauseMode = CaptainPauseMode.UntilDecision;
                created.Player.Attention = DecisionAttention.HardPause;
                created.Player.SimSpeedScale = 1.0;
                created.Player.DockBoardOnly = true;
                MeshBoardUnlock.Sync(created.Player, created.Milestones);
                return created;
            }).ConfigureAwait(true);

            _session = session;
            _bridgeService = new CaptainBridgeService(session);
            _sessionSurface = AgentSurface.AttachAll(
                _bridgeService,
                CaptainAgentSurfaceContract.Definition,
                new AgentAttachOptions
                {
                    EnableIpc = true,
                    EnableHttp = true,
                    EnableTcp = true,
                    IpcAddress = SinsSessionEndpoints.PipeName,
                });
            // The constructor snapshot precedes the first market tick. Do not make
            // those provisional asks clickable while the opening pulse runs.
            session.DayEnded += OnOpeningPulseEnded;
            session.AwaitingDecision += OnSessionChanged;

            await Task.Run(() => session.RunAsync(
                quiet: true,
                story: false,
                ct: _runCts.Token), _runCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_runCts.IsCancellationRequested)
        {
            // Activity teardown cancels the mobile session after waking its gate.
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _location.Text = "Could not open the captain bridge";
                SetFeedback(ex.Message, ok: false);
                _receipt.IsVisible = true;
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(Refresh);
        }
    }

    private void StopSession()
    {
        if (!_started)
            return;

        _refreshTimer.Stop();
        _runCts.Cancel();
        _session?.Continue();
        if (_sessionSurface is not null)
            _ = _sessionSurface.DisposeAsync();
    }

    private void OnSessionChanged() => Dispatcher.UIThread.Post(Refresh);

    private bool _openingMarketReady;

    private void OnOpeningPulseEnded() => Dispatcher.UIThread.Post(() =>
    {
        _openingMarketReady = true;
        Refresh();
    });

    private void ExecuteAccept()
    {
        if (_receiptOpen)
        {
            _receiptDismissed = true;
            Refresh();
            return;
        }

        if (_spotIndex < 0)
        {
            SetFeedback("Tap a route first.", ok: false);
            return;
        }

        var job = _session?.LastBridge?.SpotJobs.ElementAtOrDefault(_spotIndex);
        if (job is { AtOrigin: false })
        {
            SetFeedback($"That load is at {job.OriginName}, not this dock. Fly there only if you mean to take it.", ok: false);
            return;
        }

        if (Blocked(AgentActionIds.AcceptSpot, out var reason))
        {
            SetFeedback(reason, ok: false);
            return;
        }

        var index = _spotIndex;
        Execute(AgentActionIds.AcceptSpot, command =>
            command.With(AgentCommandKeys.Index, index));
    }

    private void ExecuteTravel()
    {
        var destination = _destination.Text?.Trim();
        if (string.IsNullOrWhiteSpace(destination))
            destination = _session?.LastBridge?.SuggestedTravelSystemId;

        if (string.IsNullOrWhiteSpace(destination))
        {
            SetFeedback("Type a destination system id, or wait until a route is suggested.", ok: false);
            return;
        }

        if (Blocked(AgentActionIds.Travel, out var reason))
        {
            SetFeedback(reason, ok: false);
            return;
        }

        var target = destination;
        Execute(AgentActionIds.Travel, command =>
            command.With(AgentCommandKeys.DestSystemId, target));
    }

    private void Execute(string actionId, Action<AgentCommand>? configure = null)
    {
        if (_bridgeService is null)
        {
            SetFeedback("The captain bridge is still opening.", ok: false);
            return;
        }

        if (Blocked(actionId, out var reason))
        {
            SetFeedback(reason, ok: false);
            return;
        }

        var command = new AgentCommand { ActionId = actionId };
        configure?.Invoke(command);
        var result = _bridgeService.Execute(command);
        SetFeedback(Receipt(result.Message, _session?.LastBridge), result.Ok);
        Refresh();
    }

    private bool Blocked(string actionId, out string reason)
    {
        reason = "";
        var described = _bridgeService?.Actions().Actions
            .FirstOrDefault(action => string.Equals(action.Id, actionId, StringComparison.Ordinal));
        if (described is not { Enabled: false })
            return false;

        reason = PlayerMessage(described.DisabledReason);
        return true;
    }

    private static string PlayerMessage(string? message)
    {
        var text = message?.Trim() ?? "";
        if (text.StartsWith("manifest +", StringComparison.OrdinalIgnoreCase))
            return "Cargo is aboard.";
        return text switch
        {
            "" => "Nothing changed.",
            "No AT-DOCK spot" => "No freight is at this dock. Fly to a load, or wait.",
            "Manifest empty" => "Cargo: empty. Take a load here before you leave.",
            "Missing required argument 'destSystemId'." => "Type a destination system id first.",
            _ => text,
        };
    }

    private CaptainBridgeModel? _renderedBridge;

    private void Refresh()
    {
        var bridge = _session?.LastBridge;
        if (bridge is null || !_openingMarketReady)
            return;

        _renderedBridge = bridge;
        var cash = WholeCredits(ParseCash(bridge.CashLine));
        var daysToLien = CampaignWorld.LienServiceGraceDays - bridge.Day;
        var lien = _session?.Ids.Registry.TryGet(_session.Ids.Carrier)?.LienPrincipal ?? 0m;
        var lienCopy = daysToLien > 0 ? $"Lien in {daysToLien} days"
            : lien > 0m ? $"Lien {HaulQuote.Credits(lien)} remaining" : "Lien cleared";
        _location.Text = bridge.Complete
            ? $"Run complete · Day {bridge.Day}"
            : $"Day {bridge.Day} · {bridge.CurrentSystemName}";
        _status.Text = $"Cash {cash}";
        _goal.Text = bridge.Underway
            ? $"In transit · {lienCopy} · Drive {HullPercent(bridge.HullLine)}"
            : $"{lienCopy} · Drive {HullPercent(bridge.HullLine)}";
        _location.Foreground = bridge.Underway ? HaulChrome.SkyMuted : HaulChrome.SkyInk;
        _standing.Text = ReputationLine(bridge);
        _decision.Text = DecisionCopy(bridge);
        _manifest.Text = bridge.ManifestUsed < 1m
            ? "Cargo: empty"
            : $"Cargo aboard · {bridge.ManifestUsed:0} units";
        _manifest.IsVisible = bridge.DockedIdle && !bridge.Complete && string.IsNullOrEmpty(bridge.ArrivalLine);
        RebuildOffers(bridge);
        ApplyActionGates(bridge);
        PresentActions(bridge);
        ShowReceipt(bridge);
        ShowExchange(bridge);
    }

    private bool _receiptOpen;

    private void ShowReceipt(CaptainBridgeModel bridge)
    {
        var note = bridge.ArrivalLine ?? "";
        if (bridge.DockedIdle && !bridge.Complete
            && _session?.Player is { Levy: LevyState.Paid } player
            && HaulQuote.LevyOutcome(player, bridge.CurrentSystemId, bridge.Day) is { Length: > 0 } paid)
        {
            // The levy result is its own decision, not a rewrite of the last haul.
            _feedback.Text = paid;
            _receipt.IsVisible = true;
            HaulChrome.PaintReceipt(_receipt, ok: true);
            _receiptOpen = false;
            _offers.IsVisible = bridge.ManifestUsed < 1m;
            return;
        }
        if (bridge.Underway || bridge.Complete || string.IsNullOrWhiteSpace(note))
        {
            _receiptOpen = false;
            _receiptDismissed = false;
            _shownReceipt = "";
            _receipt.IsVisible = false;
            _offers.IsVisible = !bridge.Underway && !bridge.Complete && bridge.ManifestUsed < 1m;
            return;
        }

        if (!string.Equals(note, _shownReceipt, StringComparison.Ordinal))
        {
            _shownReceipt = note;
            _receiptDismissed = false;
        }

        if (_receiptDismissed)
        {
            _receiptOpen = false;
            _receipt.IsVisible = false;
            _offers.IsVisible = true;
            return;
        }

        _receiptOpen = true;
        _offers.IsVisible = false;
        var levyClause = _session is { } session
            ? HaulQuote.LevyClause(session.Player, bridge.CurrentSystemId, bridge.Day)
            : "";
        var hasLevyClause = levyClause.Length > 0 && note.EndsWith(levyClause, StringComparison.Ordinal);
        var trip = hasLevyClause ? note[..^levyClause.Length] : note;
        _feedback.Text = trip.StartsWith("Cash on arrival ", StringComparison.Ordinal)
            ? trip.TrimEnd('.').Replace(". ", "\n", StringComparison.Ordinal)
            : trip;
        if (hasLevyClause && !LevyDue(bridge))
            _feedback.Text += $"\n\n{levyClause.TrimStart()}";
        _receipt.IsVisible = true;
        HaulChrome.PaintReceipt(_receipt, !note.Contains("has not paid", StringComparison.OrdinalIgnoreCase));
        if (!LevyDue(bridge))
        {
            _depart.IsVisible = false;
            _step.IsVisible = false;
            _accept.IsVisible = true;
            _accept.Content = "Choose the next load";
            AutomationProperties.SetName(_accept, "Choose the next load");
            CalypsoTheme.StyleButton(_accept, CalypsoButtonKind.Primary);
            _accept.IsEnabled = true;
        }
    }

    private static string ReputationLine(CaptainBridgeModel bridge)
    {
        var score = WholeCredits(bridge.ReputationScore);
        if (bridge.ReputationScore + 0.01m >= HaulQuote.CapitalGate)
            return $"Reputation {score} · Parts contracts are posted";
        var left = (int)Math.Ceiling((HaulQuote.CapitalGate - bridge.ReputationScore) / HaulQuote.PaydayBump);
        var word = left == 1 ? "delivery" : "deliveries";
        return $"Reputation {score} · {left} paid {word} until Parts";
    }

    private static string DecisionCopy(CaptainBridgeModel bridge)
    {
        if (bridge.Complete)
            return $"The run is over at {bridge.CurrentSystemName}. Cash {bridge.CashLine} is the result. Reload a checkpoint to play a choice again.";
        if (bridge.Underway)
            return "You are sailing. The next choice is at the dock you are heading for. Wait, or step a day.";

        var coach = bridge.CoachLine;
        if (coach.StartsWith("NEXT:", StringComparison.Ordinal))
            coach = coach["NEXT:".Length..].Trim();
        return string.IsNullOrWhiteSpace(coach)
            ? (string.IsNullOrWhiteSpace(bridge.DecisionLine) ? "Waiting for the next pulse…" : bridge.DecisionLine)
            : coach;
    }

    private static string GraceLabel(string voyageLine)
    {
        var grace = voyageLine.Split('·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(part => part.StartsWith("Grace", StringComparison.OrdinalIgnoreCase));
        return grace is null ? "—" : grace["Grace".Length..].Trim();
    }

    private static string HullPercent(string hullLine)
    {
        var life = hullLine.Split('·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(part => part.StartsWith("life", StringComparison.OrdinalIgnoreCase));
        if (life is null)
            return "—";
        var percent = life.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return string.IsNullOrWhiteSpace(percent) ? life : percent;
    }

    private static int DrivePoints(string hull)
    {
        var token = hull.Trim().TrimEnd('%');
        return int.TryParse(token, out var points) ? points : 100;
    }

    private void ClearStaleVoyageReceipt(CaptainBridgeModel bridge)
    {
        if (bridge.Underway || bridge.Complete || !bridge.DockedIdle)
            return;

        if (!string.IsNullOrWhiteSpace(bridge.ArrivalLine))
        {
            var owes = bridge.ArrivalLine.Contains("owes", StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(_feedback.Text, bridge.ArrivalLine, StringComparison.Ordinal))
                SetFeedback(bridge.ArrivalLine, ok: !owes);
            return;
        }

        var text = _feedback.Text ?? "";
        var here = bridge.CurrentSystemName;
        var aboutHere = text.Contains(here, StringComparison.OrdinalIgnoreCase);
        var voyageNote = text.Contains("bunker", StringComparison.OrdinalIgnoreCase)
                         || text.Contains("lifting", StringComparison.OrdinalIgnoreCase)
                         || text.Contains("mid-route", StringComparison.OrdinalIgnoreCase)
                         || text.Contains("underway", StringComparison.OrdinalIgnoreCase)
                         || text.Contains("depart ", StringComparison.OrdinalIgnoreCase)
                         || text.Contains("Arrived at", StringComparison.OrdinalIgnoreCase);
        if (voyageNote && !aboutHere)
        {
            _feedback.Text = $"Arrived at {here}. Cash {bridge.CashLine}. Pick the next load.";
            _feedback.Foreground = GraphicalProfile.TextBrush;
            HaulChrome.PaintReceipt(_receipt, ok: true);
        }
    }

    private static string Receipt(string? message, CaptainBridgeModel? bridge)
    {
        var text = PlayerMessage(message);
        if (bridge is null || text == "Cargo is aboard.")
            return text;
        var where = $"day {bridge.Day} · {bridge.CurrentSystemName} · Cash {WholeCredits(ParseCash(bridge.CashLine))}";
        if (bridge.Complete)
            return $"Run finished · {where}. {text}";
        if (bridge.DockedIdle
            && (text.Contains("bunkering", StringComparison.OrdinalIgnoreCase)
                || text.Contains("lifting", StringComparison.OrdinalIgnoreCase)))
            return $"Docked · {where}. {text}";
        return $"{text} · {where}";
    }

    private void RebuildOffers(CaptainBridgeModel bridge)
    {
        var jobs = bridge.SpotJobs.Take(2).ToList();
        if (_spotIndex >= jobs.Count)
            _spotIndex = -1;
        if (_spotIndex < 0 && jobs.Count > 0)
        {
            var best = 0;
            for (var i = 1; i < jobs.Count; i++)
            {
                if (jobs[i].QuotedNet > jobs[best].QuotedNet)
                    best = i;
            }

            _spotIndex = best;
        }

        var quoteCash = _session?.Player.QuoteCash ?? ParseCash(bridge.CashLine);
        var signature = string.Join(
            "|",
            jobs.Select(job => $"{job.OriginSystemId}:{job.DestSystemId}:{job.SkuLabel}:{job.QuotedNet}:{job.AtOrigin}"))
            + $"#{_spotIndex}:{quoteCash}";
        if (signature == _offerSignature && _offers.Children.Count > 0)
            return;
        _offerSignature = signature;

        _offers.Children.Clear();
        if (jobs.Count == 0)
        {
            _offers.Children.Add(new TextBlock
            {
                Text = "No loads posted. Wait a day.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = GraphicalProfile.TextBrush,
                FontSize = 16,
            });
            return;
        }

        for (var i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            var index = i;
            var compare = jobs.Count > 1
                ? jobs[i == 0 ? 1 : 0].QuotedNet
                : decimal.MinValue;
            var result = new HaulQuote.CashResult(quoteCash, job.QuotedNet);
            var button = RouteCard(job, index == _spotIndex, result, compare, DrivePoints(HullPercent(bridge.HullLine)));
            button.Click += (_, _) =>
            {
                _spotIndex = index;
                if (!job.AtOrigin)
                    _destination.Text = job.OriginSystemId;
                Refresh();
            };
            _offers.Children.Add(button);
        }
    }

    private static Button RouteCard(
        CaptainJobBoard.SpotCandidate job,
        bool selected,
        HaulQuote.CashResult result,
        decimal otherChange,
        int drive)
    {
        var days = job.Hours > 0 ? HaulQuote.Days(job.Hours) : 1;
        var receive = WholeCredits(HaulQuote.Payday(job.ContractPay));
        var consequence = result.RiskLabel(otherChange);
        var title = $"{CargoName(job.SkuLabel)} → {job.DestName}";
        var wear = "";
        if (CargoName(job.SkuLabel) == "Parts")
        {
            var perHour = job.Profile == Novolis.Economy.Logistics.TransitProfile.PriorityCommercial ? 2.40m : 0.45m;
            var drop = (int)Math.Round(job.Hours * perHour / 90m, MidpointRounding.AwayFromZero);
            var after = Math.Max(0, drive - Math.Max(drop, 1));
            wear = $"\nEst. Drive {drive}% → {after}%\nOverhaul unlocks at 28% Drive remaining.";
        }

        var lien = job.QuotedLien > 0m
            ? $"\nEstimate includes Lien {HaulQuote.Credits(job.QuotedLien)}"
            : "";
        var schedule = job.Timing?.Summary ?? $"{days} {(days == 1 ? "day" : "days")}";
        var body = $"{schedule}\nYou receive {receive}\nEst. {result.ArrivalText}\nEst. {result.ChangeText}\n{consequence}{lien}{wear}";
        var loss = result.Change < 0m;
        var button = new Button
        {
            MinHeight = 112,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = GraphicalProfile.SurfaceBrush,
            BorderBrush = selected ? GraphicalProfile.AccentBrush : loss ? GraphicalProfile.DangerBrush : GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(selected ? 2 : 1),
            CornerRadius = new CornerRadius(14),
            Content = new StackPanel
            {
                Margin = new Thickness(14, 10),
                Spacing = 2,
                Children =
                {
                    new TextBlock
                    {
                        Text = title,
                        FontSize = 18,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = GraphicalProfile.TextBrush,
                        TextWrapping = TextWrapping.Wrap,
                    },
                    new TextBlock
                    {
                        Text = body,
                        FontSize = 16,
                        Foreground = GraphicalProfile.TextBrush,
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            },
        };
        AutomationProperties.SetName(button, $"{title}. {body.Replace('\n', ' ')}");
        return button;
    }

    private void PresentActions(CaptainBridgeModel bridge)
    {
        var jobs = bridge.SpotJobs.Take(2).ToList();
        var selected = _spotIndex >= 0 && _spotIndex < jobs.Count ? jobs[_spotIndex] : null;
        var levy = LevyDue(bridge);
        var loaded = bridge.ManifestUsed >= 1m && bridge.DockedIdle && !bridge.Complete;

        if (bridge.Complete)
        {
            _accept.IsVisible = false;
            _depart.IsVisible = false;
            _step.IsVisible = false;
            return;
        }

        if (levy && bridge.DockedIdle)
        {
            _accept.IsVisible = false;
            _offers.IsVisible = true;
            _depart.IsVisible = true;
            _step.IsVisible = true;
            const string leave = "Leave today · pay 40";
            const string wait = "Wait a day · free";
            _depart.Content = leave;
            _step.Content = wait;
            AutomationProperties.SetName(_depart, leave);
            AutomationProperties.SetName(_step, wait);
            CalypsoTheme.StyleButton(_depart, CalypsoButtonKind.Primary);
            CalypsoTheme.StyleButton(_step, CalypsoButtonKind.Secondary);
            _hint.Text = "Next Ore contract may move by 48 credits.";
            return;
        }

        _step.IsVisible = false;
        if (loaded)
        {
            _accept.IsVisible = false;
            _depart.IsVisible = true;
            var name = selected?.DestName ?? jobs.FirstOrDefault()?.DestName ?? "this dock";
            var fuel = WholeCredits(selected?.QuotedBunker ?? jobs.FirstOrDefault()?.QuotedBunker ?? 0m);
            var label = $"Leave for {name} · Fuel {fuel}";
            _depart.Content = label;
            AutomationProperties.SetName(_depart, label);
            CalypsoTheme.StyleButton(_depart, CalypsoButtonKind.Primary);
            _hint.Text = "";
            return;
        }

        _depart.IsVisible = false;
        _accept.IsVisible = bridge.DockedIdle;
        if (selected is not null)
        {
            var label = $"Take {selected.DestName}";
            _accept.Content = label;
            AutomationProperties.SetName(_accept, label);
            CalypsoTheme.StyleButton(
                _accept,
                selected.QuotedNet < 0m ? CalypsoButtonKind.Danger : CalypsoButtonKind.Primary);
        }

        _hint.Text = "";
    }

    private void LeaveForDestination()
    {
        Execute(AgentActionIds.Depart);
    }

    private bool LevyDue(CaptainBridgeModel bridge) =>
        _session?.Player is { Levy: LevyState.Due, LevySystemId: { } system }
        && system.Equals(bridge.CurrentSystemId, StringComparison.OrdinalIgnoreCase);

    private static string CargoName(string sku) =>
        sku.Equals("Raw", StringComparison.OrdinalIgnoreCase) ? "Ore"
        : sku.Equals("Capital", StringComparison.OrdinalIgnoreCase) ? "Parts"
        : sku;

    private static int WholeCredits(decimal amount) =>
        (int)Math.Round(amount, 0, MidpointRounding.AwayFromZero);

    private static decimal ParseCash(string text)
    {
        if (decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out var cash))
            return cash;
        if (decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out cash))
            return cash;
        return 0m;
    }

    private async Task ReloadLatestAsync()
    {
        CampaignSaveRecord? save;
        try
        {
            save = CampaignSaveStore.Default.TryGetLatest();
        }
        catch (Exception ex)
        {
            SetFeedback($"Could not read checkpoints. {ex.Message}", ok: false);
            return;
        }

        if (save is null)
        {
            SetFeedback("No checkpoint yet. Save first.", ok: false);
            return;
        }

        SetFeedback("Reloading the last checkpoint…");
        _refreshTimer.Stop();
        var previous = _runCts;
        _runCts = new CancellationTokenSource();
        previous.Cancel();
        _session?.Continue();
        if (_runTask is not null)
        {
            try
            {
                await _runTask.ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
        }

        if (_sessionSurface is not null)
            await _sessionSurface.DisposeAsync().ConfigureAwait(true);

        var loaded = await CampaignRunner.LiveSession.FromSaveAsync(save).ConfigureAwait(true);
        loaded.PauseMode = CaptainPauseMode.UntilDecision;
        loaded.Player.Attention = DecisionAttention.HardPause;
        loaded.Player.SimSpeedScale = 1.0;
        loaded.Player.DockBoardOnly = true;
        MeshBoardUnlock.Sync(loaded.Player, loaded.Milestones);
        _session = loaded;
        _bridgeService = new CaptainBridgeService(loaded);
        _sessionSurface = AgentSurface.AttachAll(
            _bridgeService,
            CaptainAgentSurfaceContract.Definition,
            new AgentAttachOptions
            {
                EnableIpc = true,
                EnableHttp = true,
                EnableTcp = true,
                IpcAddress = SinsSessionEndpoints.PipeName,
            });
        loaded.DayEnded += OnSessionChanged;
        loaded.AwaitingDecision += OnSessionChanged;
        _openingMarketReady = true;
        _spotIndex = -1;
        _destination.Text = "";
        Refresh();
        _refreshTimer.Start();
        _runTask = RunLoadedAsync(loaded);
        SetFeedback($"Reloaded {save.Label}. Day {loaded.Sim.State.Clock.Date.DayIndex} · cash {loaded.LastBridge?.CashLine}.", ok: true);
    }

    private async Task RunLoadedAsync(CampaignRunner.LiveSession session)
    {
        try
        {
            await Task.Run(() => session.RunAsync(quiet: true, story: false, ct: _runCts.Token),
                _runCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_runCts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => SetFeedback($"Session failed: {ex.Message}", ok: false));
        }
        finally
        {
            Dispatcher.UIThread.Post(Refresh);
        }
    }

    private void ApplyActionGates(CaptainBridgeModel bridge)
    {
        if (bridge.Complete || _bridgeService is null)
        {
            SetTransportEnabled(false);
            _hint.Text = bridge.Complete ? "This run is over. The hold and cash above are the result." : "";
            return;
        }

        var actions = _bridgeService.Actions().Actions;
        bool Enabled(string id) => actions.Any(action => action.Id == id && action.Enabled);
        string? Why(string id) => actions.FirstOrDefault(action => action.Id == id)?.DisabledReason;

        _accept.IsEnabled = Enabled(AgentActionIds.AcceptSpot);
        _depart.IsEnabled = Enabled(AgentActionIds.Depart);
        _travel.IsEnabled = Enabled(AgentActionIds.Travel);
        _continue.IsEnabled = Enabled(AgentActionIds.Continue);
        _step.IsEnabled = Enabled(AgentActionIds.Step);
        _resume.IsEnabled = Enabled(AgentActionIds.Resume);
        _save.IsEnabled = Enabled(AgentActionIds.Save);
        _overhaul.IsVisible = bridge.DockedIdle && bridge.ElectiveOverhaul;
        if (_overhaul.IsVisible && _session?.Ids.Registry.TryGet(_session.Ids.Carrier) is { } drive)
        {
            var price = _session.Ids.Registry.QuoteElectiveOverhaul(drive);
            var title = $"Overhaul drive · {price:0} credits";
            _overhaul.Content = title;
            AutomationProperties.SetName(_overhaul, title);
            _overhaul.IsEnabled = Enabled(AgentActionIds.Overhaul) && ParseCash(bridge.CashLine) >= price + 40m;
        }
        _destination.IsEnabled = _travel.IsEnabled;

        var notes = new List<string>();
        if (!_accept.IsEnabled && Why(AgentActionIds.AcceptSpot) is { Length: > 0 } acceptWhy)
            notes.Add(PlayerMessage(acceptWhy));
        if (!_depart.IsEnabled && Why(AgentActionIds.Depart) is { Length: > 0 } departWhy)
            notes.Add(PlayerMessage(departWhy));
        var note = string.Join(" ", notes.Distinct());
        _hint.Text = note;
        if (note.Length > 0 && string.IsNullOrWhiteSpace(_feedback.Text))
            SetFeedback(note, ok: false);
    }

    private void SetTransportEnabled(bool enabled)
    {
        _accept.IsEnabled = enabled;
        _depart.IsEnabled = enabled;
        _overhaul.IsEnabled = false;
        _overhaul.IsVisible = false;
        _continue.IsEnabled = enabled;
        _resume.IsEnabled = enabled;
        _step.IsEnabled = enabled;
        _travel.IsEnabled = enabled;
        _save.IsEnabled = enabled;
        _destination.IsEnabled = enabled;
    }

    private void SetFeedback(string text, bool ok = true)
    {
        _feedback.Text = text;
        _feedback.Foreground = ok ? GraphicalProfile.TextBrush : GraphicalProfile.DangerBrush;
        HaulChrome.PaintReceipt(_receipt, ok);
    }
}
