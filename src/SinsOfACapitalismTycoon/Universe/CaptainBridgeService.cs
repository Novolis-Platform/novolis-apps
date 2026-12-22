using Novolis.Economy.Logistics;
using Novolis.Agent.Core;
using SinsOfACapitalismTycoon.Ui;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Single execution path for Avalonia, CLI, and agent LocalIpc / MCP.</summary>
internal sealed class CaptainBridgeService : IAgentHost
{
  private readonly CampaignRunner.LiveSession _session;
  private readonly object _gate = new();
  private readonly Dictionary<string, AgentCommandResult> _receipts = new(StringComparer.Ordinal);
  private PlayerActionResult? _lastEmittedAction;
  private AgentCommand? _active;
  private AgentReceipt? _lastReceipt;
  private long _revision = 1;
  private int _changedCoalesce;

  public CaptainBridgeService(CampaignRunner.LiveSession session)
  {
    _session = session ?? throw new ArgumentNullException(nameof(session));
    _session.AwaitingDecision += OnAwaitingDecision;
    _session.DayEnded += OnDayEnded;
  }

  public event Action<AgentDecisionEvent>? Decision;
  public event Action<AgentChangedEvent>? Changed;
  public event Action<AgentActionResultEvent>? ActionResult;

  public AgentHello Hello() => new()
  {
    ProtocolVersion = "1.0",
    AppId = "sins-of-a-capitalism-tycoon",
    AppTitle = "Sins — Captain Bridge · ST Calypso",
    ProcessId = Environment.ProcessId,
    Capabilities =
    [
      AgentMethodNames.Snapshot,
      AgentMethodNames.Actions,
      AgentMethodNames.Command,
      AgentMethodNames.Continue,
      AgentMethodNames.Subscribe,
      AgentMethodNames.Watch,
      AgentMethodNames.WatchNext,
      AgentMethodNames.Unwatch,
      AgentMethodNames.Decision,
      AgentMethodNames.Changed,
      AgentMethodNames.ActionResult,
    ],
  };

  public AgentSnapshot Snapshot()
  {
    lock (_gate)
    {
      return BuildSnapshot();
    }
  }

  public AgentActionsResponse Actions()
  {
    lock (_gate)
    {
      return new() { Actions = BuildActions(_session.LastBridge ?? _session.CaptureBridge()) };
    }
  }

  public AgentCommandResult Continue()
  {
    lock (_gate)
    {
      _session.Continue();
      var previous = _active;
      _active = new AgentCommand { ActionId = AgentActionIds.Continue };
      try
      {
        return Finish(true, AgentActionIds.Continue, "continue", null);
      }
      finally
      {
        _active = previous;
      }
    }
  }

  public void Subscribe()
  {
    lock (_gate)
    {
      // Session flag reserved for future per-client filtering; SessionHost tracks connections.
    }
  }

  public AgentCommandResult Execute(AgentCommand command)
  {
    lock (_gate)
    {
      ArgumentNullException.ThrowIfNull(command);
      _active = command;
      var actionId = command.ActionId?.Trim() ?? "";
      if (actionId.Length == 0)
      {
        return Fail(actionId, "incomplete", "ActionId required");
      }

      if (!string.IsNullOrWhiteSpace(command.CorrelationId)
          && _receipts.TryGetValue(command.CorrelationId, out var prior))
      {
        return prior;
      }

      var described = BuildActions(_session.LastBridge ?? _session.CaptureBridge())
        .FirstOrDefault(candidate => string.Equals(candidate.Id, actionId, StringComparison.Ordinal));
      var rejected = AgentCommandGate.Reject(described, command, _revision);
      if (rejected is not null)
      {
        return rejected;
      }

      try
      {
        return actionId switch
        {
          AgentActionIds.Travel or "travelTo" => ExecTravel(command),
          AgentActionIds.AcceptSpot or "accept" => ExecAcceptSpot(command),
          AgentActionIds.AcceptCharter => ExecAcceptCharter(command),
          AgentActionIds.MarketBuy or "buy" => ExecMarket(command, buy: true),
          AgentActionIds.MarketSell or "sell" => ExecMarket(command, buy: false),
          StationExchange.Buy or StationExchange.Sell or StationExchange.Hedge => ExecOwnedCargo(actionId, command),
          AgentActionIds.Depart => ExecDepart(command),
          AgentActionIds.RefuseStandby or "refuse" => MapSimple(
            AgentActionIds.RefuseStandby, PlayerOrderKind.RefuseStandby, "refuse standby"),
          AgentActionIds.AcceptStandby => MapSimple(
            AgentActionIds.AcceptStandby, PlayerOrderKind.AcceptStandby, "accept standby"),
          AgentActionIds.Wait => MapSimple(AgentActionIds.Wait, PlayerOrderKind.Wait, "wait"),
          AgentActionIds.Premium => MapSimple(
            AgentActionIds.Premium, PlayerOrderKind.PayPremium, "premium"),
          AgentActionIds.Overhaul => MapSimple(
            AgentActionIds.Overhaul, PlayerOrderKind.RequestOverhaul, "overhaul"),
          AgentActionIds.Step => ExecStep(),
          AgentActionIds.Continue => Continue(),
          AgentActionIds.Resume => ExecResume(),
          AgentActionIds.Save => ExecSave(command),
          AgentActionIds.SetClock => ExecSetClock(command),
          AgentActionIds.CancelStack => ExecCancelStack(),
          AgentActionIds.PrepareDepart => ExecPrepareDepart(command),
          _ => Fail(actionId, "unknown", $"Unknown action '{actionId}'"),
        };
      }
      catch (Exception ex)
      {
        return Fail(actionId, "exception", ex.Message);
      }
    }
  }

  private AgentCommandResult ExecTravel(AgentCommand command)
  {
    var dest = command.Get(AgentCommandKeys.DestSystemId)?.Trim();
    if (string.IsNullOrEmpty(dest))
    {
      return Fail(AgentActionIds.Travel, PlayerActionErrorCodes.Incomplete, "destSystemId required");
    }

    var r = CaptainActions.TryTravel(_session, dest);
    if (!r.Ok)
    {
      return Fail(AgentActionIds.Travel, r.ErrorCode ?? "error", r.Message);
    }

    return new AgentCommandResult
    {
      Ok = true,
      ActionId = AgentActionIds.Travel,
      Message = r.Message,
      Snapshot = BuildSnapshot(),
    };
  }

  private AgentCommandResult ExecAcceptSpot(AgentCommand command)
  {
    var spots = (_session.LastBridge ?? _session.CaptureBridge()).SpotJobs;
    var idx = command.TryGetInt(AgentCommandKeys.Index, out var parsed) ? parsed : 0;
    if (idx < 0 || idx >= spots.Count)
    {
      return Fail(AgentActionIds.AcceptSpot, "index", "Select a spot row");
    }

    var job = spots[idx];
    if (!job.AtOrigin)
    {
      var travel = CaptainActions.TryTravel(_session, job.OriginSystemId);
      return travel.Ok
        ? Ok(AgentActionIds.Travel, $"Not at load dock — {travel.Message}")
        : Fail(AgentActionIds.Travel, travel.ErrorCode ?? "error", travel.Message);
    }

    var r = CaptainActions.TryAcceptSpot(_session, job);
    return r.Ok
      ? Ok(AgentActionIds.AcceptSpot, r.Message)
      : Fail(AgentActionIds.AcceptSpot, r.ErrorCode ?? "error", r.Message);
  }

  private AgentCommandResult ExecAcceptCharter(AgentCommand command)
  {
    var list = _session.ListCharters();
    var idx = command.TryGetInt(AgentCommandKeys.Index, out var parsed) ? parsed : 0;
    if (idx < 0 || idx >= list.Count)
    {
      return Fail(AgentActionIds.AcceptCharter, "index", "Select a charter row");
    }

    var r = CaptainActions.TryAcceptCharter(_session, list[idx]);
    var action = list[idx].Kind.Equals("standby", StringComparison.OrdinalIgnoreCase)
      ? AgentActionIds.AcceptStandby
      : AgentActionIds.AcceptCharter;
    return r.Ok ? Ok(action, r.Message) : Fail(action, r.ErrorCode ?? "error", r.Message);
  }

  private AgentCommandResult ExecMarket(AgentCommand command, bool buy)
  {
    var action = buy ? AgentActionIds.MarketBuy : AgentActionIds.MarketSell;
    var lots = _session.ListMarket();
    var idx = command.TryGetInt(AgentCommandKeys.Index, out var parsed) ? parsed : 0;
    if (idx < 0 || idx >= lots.Count)
    {
      return Fail(action, "index", "Select a market lot");
    }

    var r = CaptainActions.TryMarketTrade(_session, lots[idx], buy);
    return r.Ok ? Ok(action, r.Message) : Fail(action, r.ErrorCode ?? "error", r.Message);
  }

  private AgentCommandResult ExecDepart(AgentCommand command)
  {
    var r = CaptainActions.Simple(
      _session, PlayerOrderKind.DepartManifest, sku: command.Get(AgentCommandKeys.Sku), message: "Depart queued");
    return r.Ok ? Ok(AgentActionIds.Depart, r.Message) : Fail(AgentActionIds.Depart, r.ErrorCode ?? "error", r.Message);
  }

  private AgentCommandResult ExecOwnedCargo(string action, AgentCommand command)
  {
    var result = CaptainActions.TradeCargo(_session, action, command.Get(AgentCommandKeys.Sku),
      command.Get(AgentCommandKeys.DestSystemId));
    return result.Ok ? Ok(action, result.Message) : Fail(action, result.ErrorCode ?? "error", result.Message);
  }

  private AgentCommandResult ExecStep()
  {
    _session.StepDay();
    return Ok(AgentActionIds.Step, "step 1d");
  }

  private AgentCommandResult ExecResume()
  {
    _session.ResumeToHorizon();
    return Ok(AgentActionIds.Resume, "resume to horizon");
  }

  private AgentCommandResult ExecSetClock(AgentCommand command)
  {
    DecisionAttention? attention = null;
    var attentionRaw = command.Get(AgentCommandKeys.Attention);
    if (!string.IsNullOrWhiteSpace(attentionRaw)
        && SessionClock.TryParseAttention(attentionRaw, out var parsed))
    {
      attention = parsed;
    }

    double? speed = command.TryGetDouble(AgentCommandKeys.Speed, out var speedVal) ? speedVal : null;
    _session.SetClock(attention, speed);
    var msg =
      $"clock attention={SessionClock.FormatAttention(_session.Player.Attention)} speed={_session.Player.SimSpeedScale:0.##} · {_session.PaceLine}";
    return Ok(AgentActionIds.SetClock, msg);
  }

  private AgentCommandResult ExecCancelStack()
  {
    var r = CaptainActions.CancelStack(_session);
    return Ok(AgentActionIds.CancelStack, r.Message);
  }

  private AgentCommandResult ExecPrepareDepart(AgentCommand command)
  {
    // Default include premium when compound (missing prepare => true).
    var premium = !command.TryGetBool(AgentCommandKeys.Prepare, out var prepare) || prepare;
    var r = CaptainActions.PrepareAndDepart(
      _session, premium: premium, overhaul: false, sku: command.Get(AgentCommandKeys.Sku));
    return r.Ok
      ? Ok(AgentActionIds.PrepareDepart, r.Message)
      : Fail(AgentActionIds.PrepareDepart, r.ErrorCode ?? "error", r.Message);
  }

  private AgentCommandResult ExecSave(AgentCommand command)
  {
    var label = command.Get(AgentCommandKeys.Label);
    var record = _session.SaveCheckpointAsync(label).AsTask().GetAwaiter().GetResult();
    return Ok(AgentActionIds.Save, $"Saved {record.Label} ({record.Id:N})");
  }

  private AgentCommandResult MapSimple(string actionId, PlayerOrderKind kind, string message)
  {
    var r = CaptainActions.Simple(_session, kind, message: message);
    return r.Ok ? Ok(actionId, r.Message) : Fail(actionId, r.ErrorCode ?? "error", r.Message);
  }

  private AgentCommandResult Ok(string actionId, string message) => Finish(true, actionId, message, null);

  private AgentCommandResult Fail(string actionId, string errorCode, string message) =>
    Finish(false, actionId, message, errorCode);

  private AgentCommandResult Finish(bool ok, string actionId, string message, string? errorCode)
  {
    _revision++;
    var command = _active ?? new AgentCommand { ActionId = actionId };
    var receipt = AgentCommandGate.CreateReceipt(
      command,
      ok ? AgentLifecycle.Applied : AgentLifecycle.Rejected,
      ok,
      message,
      _revision,
      errorCode,
      ok ? "Read the snapshot before the next order." : message);
    _lastReceipt = receipt;
    var result = new AgentCommandResult
    {
      Ok = ok,
      ActionId = actionId,
      Message = message,
      ErrorCode = errorCode,
      CorrelationId = command.CorrelationId,
      StateRevision = _revision,
      Receipt = receipt,
      Snapshot = BuildSnapshot(),
    };
    if (!string.IsNullOrWhiteSpace(command.CorrelationId))
    {
      _receipts[command.CorrelationId] = result;
    }

    return result;
  }

  private void OnAwaitingDecision()
  {
    EmitActionResultIfNeeded();
    var snap = BuildSnapshot();
    Decision?.Invoke(new AgentDecisionEvent
    {
      Day = snap.Day,
      HubId = snap.HubId,
      DecisionLine = snap.Line(AgentLineKeys.Decision),
      Snapshot = snap,
    });
  }

  private void OnDayEnded()
  {
    EmitActionResultIfNeeded();
    // Coalesce bursty day-end / soft-fail noise.
    if (Interlocked.Increment(ref _changedCoalesce) > 1)
    {
      return;
    }

    _ = Task.Run(async () =>
    {
      await Task.Delay(25).ConfigureAwait(false);
      Interlocked.Exchange(ref _changedCoalesce, 0);
      var snap = BuildSnapshot();
      Changed?.Invoke(new AgentChangedEvent
      {
        Reason = "day-end",
        Snapshot = snap,
      });
    });
  }

  private void EmitActionResultIfNeeded()
  {
    var last = _session.Player.LastAction;
    if (last is null || ReferenceEquals(last, _lastEmittedAction))
    {
      return;
    }

    _lastEmittedAction = last;
    ActionResult?.Invoke(new AgentActionResultEvent
    {
      ActionId = last.ActionId,
      Ok = last.Ok,
      Message = last.Message,
      ErrorCode = last.ErrorCode,
      Snapshot = BuildSnapshot(),
    });
  }

  private AgentSnapshot BuildSnapshot()
  {
    var bridge = _session.LastBridge ?? _session.CaptureBridge();
    var pause = _session.IsComplete
      ? "Complete"
      : _session.IsWaitingForCaptain
        ? "AwaitingDecision"
        : "Running";

    return new AgentSnapshot
    {
      Day = bridge.Day,
      SeedHash = bridge.HashLine,
      HubId = bridge.CurrentSystemId,
      HubName = bridge.CurrentSystemName,
      PauseReason = pause,
      StatusLines = new Dictionary<string, string>(StringComparer.Ordinal)
      {
        [AgentLineKeys.Voyage] = bridge.VoyageLine,
        [AgentLineKeys.Hull] = bridge.HullLine,
        [AgentLineKeys.Cash] = bridge.CashLine,
        [AgentLineKeys.Standing] = bridge.StandingLine,
        [AgentLineKeys.Decision] = bridge.DecisionLine,
        [AgentLineKeys.Coach] = bridge.CoachLine,
        [AgentLineKeys.SoftFail] = bridge.SoftFailLine,
        [AgentLineKeys.Survival] = bridge.SurvivalLine,
        [AgentLineKeys.Mesh] = bridge.MeshLine,
        [AgentLineKeys.Hold] = bridge.HoldLine,
        [AgentLineKeys.Pace] = bridge.PaceLine,
      },
      Underway = bridge.Underway,
      DockedIdle = bridge.DockedIdle,
      Complete = bridge.Complete,
      SoftFail = bridge.SoftFail,
      StandbyOffer = bridge.StandbyOffer,
      TravelTargetSystemId = bridge.TravelTargetSystemId,
      RouteSystemIds = bridge.RouteSystemIds.ToArray(),
      Boards =
      [
        new AgentBoard
        {
          Id = AgentBoardIds.SpotFreight,
          Items = bridge.SpotJobs.Select((j, i) => new AgentBoardItem
          {
            Index = i,
            Id = $"{j.OriginSystemId}->{j.DestSystemId}:{j.SkuLabel}",
            Label = j.Label,
            Detail = j.AtOrigin
              ? $"pay {j.ContractPay:0} lift {j.LiftCost:0} Δ{j.Margin:0.#} ×{j.Quantity:0}"
              : $"intel — travel {j.OriginName} · pay {j.ContractPay:0}",
            CanAct = j.AtOrigin && bridge.DockedIdle,
          }).ToArray(),
        },
        new AgentBoard
        {
          Id = AgentBoardIds.GoodsCharters,
          Items = bridge.Charters.Select((c, i) => new AgentBoardItem
          {
            Index = i,
            Id = c.Kind + ":" + c.Label,
            Label = c.Label,
            Detail = c.ContractPay > 0m
              ? $"pay {c.ContractPay:0} lift {c.LiftCost:0} Δ{c.Margin:0.#} · {c.Detail}"
              : c.Detail,
            CanAct = bridge.DockedIdle && (c.CanAcceptHere
              || c.Kind.Equals("standby", StringComparison.OrdinalIgnoreCase)),
          }).ToArray(),
        },
        new AgentBoard
        {
          Id = AgentBoardIds.MarketLots,
          Items = bridge.MarketLots.Select((m, i) => new AgentBoardItem
          {
            Index = i,
            Id = m.Summary,
            Label = m.Summary,
            Detail = m.IsAsk ? "ASK" : "BID",
            CanAct = bridge.DockedIdle,
          }).ToArray(),
        },
      ],
      Manifest = bridge.ManifestLines.ToArray(),
      Actions = BuildActions(bridge),
      LastAction = bridge.LastAction is null
        ? null
        : new AgentLastAction
        {
          ActionId = bridge.LastAction.ActionId,
          Ok = bridge.LastAction.Ok,
          Message = bridge.LastAction.Message,
          ErrorCode = bridge.LastAction.ErrorCode,
        },
      Attention = SessionClock.FormatAttention(_session.Player.Attention),
      SimSpeedScale = _session.Player.SimSpeedScale,
      IntentStack = bridge.IntentStackLines.ToArray(),
      MapX = bridge.ShipMapX,
      MapY = bridge.ShipMapY,
      MapVisible = bridge.ShipMapVisible,
      GameHoursPerRealMinute = bridge.GameHoursPerRealMinute,
      SessionGameHoursPerRealMinute = bridge.SessionGameHoursPerRealMinute,
      StateRevision = _revision,
      MetadataVersion = AgentMetadata.Version,
      Receipt = _lastReceipt,
      Observations =
      [
        new AgentObservation
        {
          ResourceId = string.IsNullOrWhiteSpace(bridge.CurrentSystemId) ? "captain" : bridge.CurrentSystemId,
          StateRevision = _revision,
          Summary = pause,
          BlockedReason = bridge.SoftFail ? bridge.SoftFailLine : null,
          Recovery = bridge.DecisionLine,
          AvailableActionIds = BuildActions(bridge).Where(action => action.Enabled).Select(action => action.Id).ToArray(),
        },
      ],
    };
  }

  private AgentAction[] BuildActions(CaptainBridgeModel bridge)
  {
    var travelDest = bridge.TravelTargetSystemId;
    // Empty / deadhead flight is first-class: Travel is enabled whenever docked; dest comes from the command.
    var canTravel = bridge.DockedIdle && !bridge.Complete
                    && (string.IsNullOrEmpty(travelDest)
                        || !travelDest.Equals(bridge.CurrentSystemId, StringComparison.OrdinalIgnoreCase));
    var levyDecision = PlayerTrampAgent.IsLevyPaymentDecision(_session.Player, bridge.CurrentSystemId);
    var canPayLevy = levyDecision && _session.Sim.State.World.Ledgers.TryGetValue(_session.Ids.Carrier, out var ledger)
                                 && ledger.Cash.Amount >= HaulQuote.LevyCash;
    var market = bridge.Exchange;
    var canTrade = bridge.DockedIdle && !bridge.Complete;
    var hasPassengers = _session.Player.Passengers.BunksUsed > 0;
    return
    [
      Act(AgentActionIds.Travel, "Travel / depart empty", canTravel,
        bridge.DockedIdle
          ? (travelDest is not null
             && travelDest.Equals(bridge.CurrentSystemId, StringComparison.OrdinalIgnoreCase)
            ? "Already here"
            : null)
          : "Hull busy"),
      Act(AgentActionIds.AcceptSpot, "Accept spot",
        bridge.DockedIdle && bridge.SpotJobs.Any(j => j.AtOrigin) && bridge.ManifestUsed < CampaignWorld.HullCargoCapacity,
        bridge.DockedIdle
          ? (bridge.ManifestUsed >= CampaignWorld.HullCargoCapacity ? "Hold full" : "No AT-DOCK spot")
          : "Hull busy"),
      Act(AgentActionIds.AcceptCharter, "Accept charter",
        bridge.DockedIdle && bridge.Charters.Any(c =>
          !c.Kind.Equals("standby", StringComparison.OrdinalIgnoreCase) && c.CanAcceptHere),
        "No acceptable charter"),
      Act(AgentActionIds.MarketBuy, "Market buy", bridge.DockedIdle && bridge.MarketLots.Any(m => m.IsAsk),
        "No ASK lots"),
      Act(AgentActionIds.MarketSell, "Market sell", bridge.DockedIdle && bridge.MarketLots.Any(m => !m.IsAsk),
        "No BID lots"),
      Act(StationExchange.Buy, "Buy cargo", canTrade && market is { Cargo: null }
        && market.Routes.Any(route => route.CanBuy), "No affordable lot"),
      Act(StationExchange.Sell, "Sell cargo", canTrade && market?.Sale is not null, "No funded bid here"),
      Act(StationExchange.Hedge, "Lock a fixed buyer", canTrade && market?.Cargo is { HedgeDestination: null }
        && market.Routes.Any(route => route.CanBuy), "Load an uncommitted lot first"),
      Act(AgentActionIds.Depart, levyDecision ? $"Leave today · pay {HaulQuote.LevyCash:0}" : "Depart",
        bridge.DockedIdle && (levyDecision
          ? canPayLevy
          : (bridge.ManifestLines.Count > 0 && bridge.ManifestAtCurrentDock) || hasPassengers),
        levyDecision ? "Not enough cash for the levy"
          : bridge.ManifestLines.Count == 0 && !hasPassengers
            ? "Manifest empty — use Travel to depart empty"
            : bridge.ManifestAtCurrentDock || hasPassengers
              ? "Hull busy"
              : "Not at load dock"),
      Act(AgentActionIds.RefuseStandby, "Refuse standby", bridge.StandbyOffer, "No standby"),
      Act(AgentActionIds.AcceptStandby, "Accept standby", bridge.StandbyOffer, "No standby"),
      Act(AgentActionIds.Wait, "Wait", true, null),
      Act(AgentActionIds.Premium, "Pay premium", true, null),
      Act(AgentActionIds.Overhaul, "Overhaul", true, null),
      Act(AgentActionIds.Step, levyDecision ? "Wait a day · free" : "Step 1d", !bridge.Complete, "Complete"),
      Act(AgentActionIds.Continue, "Continue", !bridge.Complete, "Complete"),
      Act(AgentActionIds.Resume, "Resume to horizon", !bridge.Complete, "Complete"),
      Act(AgentActionIds.SetClock, "Set clock", !bridge.Complete, "Complete"),
      Act(AgentActionIds.PrepareDepart, "Prepare & depart",
        bridge.ManifestLines.Count > 0 && bridge.DockedIdle && bridge.ManifestAtCurrentDock,
        "Need manifest at dock"),
      Act(AgentActionIds.CancelStack, "Cancel stack", bridge.IntentStackLines.Count > 0, "Stack empty"),
      Act(AgentActionIds.Save, "Save", true, null),
    ];
  }

  private static AgentAction Act(string id, string label, bool enabled, string? disabledReason)
  {
    var (summary, preview, idempotency, schema) = Describe(id);
    return new()
    {
      Id = id,
      Label = label,
      Enabled = enabled,
      DisabledReason = enabled ? null : disabledReason,
      Summary = summary,
      Schema = schema,
      Capability = "captain.play",
      SafetyClass = AgentSafetyClass.Mutate,
      ApprovalRequired = false,
      Idempotency = idempotency,
      EffectPreview = preview,
      MetadataVersion = AgentMetadata.Version,
    };
  }

  private static (string Summary, string Preview, string Idempotency, Dictionary<string, object?>? Schema) Describe(string id)
  {
    var index = AgentActionSchema.Object(null, ("index", "integer"));
    return id switch
    {
      AgentActionIds.Travel => ("Travel to a system", "Sets the voyage destination.", "at-most-once",
        AgentActionSchema.Object(["destSystemId"], ("destSystemId", "string"))),
      AgentActionIds.AcceptSpot => ("Accept the spot freight at this dock", "Lifts the selected spot job.", "at-most-once", index),
      AgentActionIds.AcceptCharter => ("Accept a charter", "Takes the selected charter.", "at-most-once", index),
      AgentActionIds.MarketBuy => ("Buy a market lot", "Buys the selected ask.", "at-most-once", index),
      AgentActionIds.MarketSell => ("Sell a market lot", "Sells into the selected bid.", "at-most-once", index),
      StationExchange.Buy => ("Buy the quoted lot", "Pays for the whole lot; no departure.", "at-most-once",
        AgentActionSchema.Object(["sku", "destSystemId"], ("sku", "string"), ("destSystemId", "string"))),
      StationExchange.Sell => ("Sell owned cargo", "Settles the current dock bid into cash.", "at-most-once", null),
      StationExchange.Hedge => ("Lock a buyer for owned cargo", "Commits the lot at a fixed price.", "at-most-once",
        AgentActionSchema.Object(["destSystemId"], ("destSystemId", "string"))),
      AgentActionIds.Depart => ("Depart", "Leaves dock with the current manifest.", "at-most-once", null),
      AgentActionIds.Save => ("Save a checkpoint", "Writes a campaign checkpoint.", "repeatable",
        AgentActionSchema.Object(null, ("label", "string"))),
      _ => (id, "Applies the captain order.", "repeatable", null),
    };
  }
}
