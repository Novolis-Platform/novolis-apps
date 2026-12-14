using Novolis.Economy.Logistics;
using Novolis.Agent.Core;
using SinsOfACapitalismTycoon.Ui;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// In-process captain verbs shared by bridge service, Avalonia, and CLI.
/// Enqueues <see cref="PlayerOrder"/> and optionally advances the day gate.
/// </summary>
internal static class CaptainActions
{
  public readonly record struct Result(bool Ok, string Message, string? ErrorCode = null, bool Advanced = false);

  public static Result TryTravel(CampaignRunner.LiveSession session, string destSystemId, bool continueSession = true)
  {
    var dest = destSystemId.Trim();
    if (dest.Length == 0)
    {
      return Fail(PlayerActionErrorCodes.Incomplete, "destSystemId required");
    }

    var bridge = session.LastBridge ?? session.CaptureBridge();
    if (!bridge.DockedIdle)
    {
      return Fail(PlayerActionErrorCodes.Busy, "Hull busy — wait for dock");
    }

    if (dest.Equals(bridge.CurrentSystemId, StringComparison.OrdinalIgnoreCase))
    {
      var already = PlayerActionResult.Fail(
        AgentActionIds.Travel, PlayerActionErrorCodes.AlreadyHere, "already at dock");
      session.Player.LastAction = already;
      return Fail(already.ErrorCode!, already.Message);
    }

    var path = RouteHighlight.BetweenSystems(session.Ids, bridge.CurrentSystemId, dest);
    if (path.Count == 0)
    {
      var noRoute = PlayerActionResult.Fail(
        AgentActionIds.Travel, PlayerActionErrorCodes.NoRoute, $"no route → {dest}");
      session.Player.LastAction = noRoute;
      return Fail(noRoute.ErrorCode!, noRoute.Message);
    }

    if (bridge.Exchange?.Cargo is { } cargo)
    {
      if (cargo.HedgeDestination is { } committed && !committed.Equals(dest, StringComparison.OrdinalIgnoreCase))
        return Fail(PlayerActionErrorCodes.Rejected, "Cargo is committed to its fixed buyer");
      var quote = bridge.Exchange.Routes.FirstOrDefault(r => r.DestSystemId.Equals(dest, StringComparison.OrdinalIgnoreCase));
      if (quote is null || !quote.CanBuy)
        return Fail(PlayerActionErrorCodes.Rejected, "Route would spend the protected cash reserve, or is not surveyed");
      session.Player.LastAction = null;
    }

    session.Player.TravelTargetSystemId = dest;
    return Apply(
      session,
      new PlayerOrder(
        PlayerOrderKind.TravelTo,
        DestSystemId: dest,
        Profile: bridge.Exchange?.Cargo is null ? session.Player.DefaultProfile : StationExchange.Profile),
      continueSession,
      $"Travel → {dest}");
  }

  public static Result TryAcceptSpot(
    CampaignRunner.LiveSession session,
    CaptainJobBoard.SpotCandidate job,
    bool continueSession = true)
  {
    if (!job.AtOrigin)
    {
      return Fail(
        PlayerActionErrorCodes.NotAtDock,
        $"Not at load dock — travel to {job.OriginName} first");
    }

    var result = Apply(
      session,
      new PlayerOrder(
        PlayerOrderKind.CommitSpot,
        OriginSystemId: job.OriginSystemId,
        DestSystemId: job.DestSystemId,
        SkuLabel: job.SkuLabel,
        Quantity: job.Quantity,
        LiftLimit: job.LiftLimit,
        DestBid: job.DestBid,
        Profile: job.Profile),
      continueSession,
      $"Accept {job.SkuLabel} → {job.DestName} · pay {job.ContractPay:0} · lift {job.LiftCost:0} · Δ{job.Margin:0}");
    if (result.Ok && session.Fun.FirstAccepts == 0)
    {
      session.Fun.NoteFirstAccept();
      var day = session.Sim.State.Clock.Date.DayIndex;
      session.Tutorial?.NoteLocalAccept(day);
    }

    return result;
  }

  public static Result TryAcceptCharter(
    CampaignRunner.LiveSession session,
    CaptainJobBoard.CharterCandidate c,
    bool continueSession = true)
  {
    if (c.Kind.Equals("standby", StringComparison.OrdinalIgnoreCase))
    {
      return Apply(
        session,
        new PlayerOrder(PlayerOrderKind.AcceptStandby),
        continueSession,
        "accept standby");
    }

    if (!c.CanAcceptHere || string.IsNullOrEmpty(c.OriginSystemId) || string.IsNullOrEmpty(c.DestSystemId)
        || string.IsNullOrEmpty(c.SkuLabel))
    {
      return Fail(
        PlayerActionErrorCodes.NotAtDock,
        "Charter not acceptable here — travel to load dock");
    }

    return Apply(
      session,
      new PlayerOrder(
        PlayerOrderKind.CommitSpot,
        OriginSystemId: c.OriginSystemId,
        DestSystemId: c.DestSystemId,
        SkuLabel: c.SkuLabel,
        Quantity: c.Quantity,
        LiftLimit: c.LiftLimit,
        DestBid: c.DestBid,
        Profile: c.Profile),
      continueSession,
      $"Charter → manifest {c.Label}");
  }

  public static Result TryMarketTrade(
    CampaignRunner.LiveSession session,
    CaptainJobBoard.MarketLot lot,
    bool buy,
    bool continueSession = true)
  {
    var bridge = session.LastBridge ?? session.CaptureBridge();
    if (!bridge.DockedIdle)
    {
      return Fail(PlayerActionErrorCodes.Busy, "Hull busy — wait for dock");
    }

    if (buy && !lot.IsAsk)
    {
      return Fail("side", "Buy uses ASK rows (sellers)");
    }

    if (!buy && lot.IsAsk)
    {
      return Fail("side", "Sell uses BID rows (buyers)");
    }

    return Apply(
      session,
      new PlayerOrder(
        buy ? PlayerOrderKind.MarketBuy : PlayerOrderKind.MarketSell,
        SkuLabel: lot.SkuLabel,
        Quantity: lot.Quantity,
        LiftLimit: lot.UnitPrice,
        CounterpartyFirmId: lot.Counterparty.Value),
      continueSession,
      $"{(buy ? "Buy" : "Sell")} {lot.SkuLabel}");
  }

  public static Result TradeCargo(CampaignRunner.LiveSession session, string action, string? sku, string? dest)
  {
    var bridge = session.LastBridge;
    if (bridge is not { DockedIdle: true, Complete: false, Exchange: { } board })
      return Fail(PlayerActionErrorCodes.Busy, "Trade at a dock");

    var completion = new TaskCompletionSource<PlayerActionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
    PlayerOrder order;
    if (action == StationExchange.Sell)
    {
      if (board.Sale is not { } sale)
        return Fail(PlayerActionErrorCodes.Rejected, "No funded buyer for this lot here");
      order = new(PlayerOrderKind.SellCargo, OriginSystemId: bridge.CurrentSystemId, LiftLimit: sale.Gross,
        DockCompletion: completion);
    }
    else
    {
      var route = board.Routes.FirstOrDefault(q => q.DestSystemId.Equals(dest, StringComparison.OrdinalIgnoreCase)
        && q.Local.Commodity.Id.Equals(sku ?? board.Cargo?.Commodity.Id, StringComparison.OrdinalIgnoreCase));
      if (route is null || !route.CanBuy)
        return Fail(PlayerActionErrorCodes.Rejected, "Choose an affordable commodity and destination");
      order = new(action == StationExchange.Buy ? PlayerOrderKind.BuyCargo : PlayerOrderKind.HedgeCargo,
        OriginSystemId: bridge.CurrentSystemId, DestSystemId: route.DestSystemId, SkuLabel: route.Local.Commodity.Id,
        Quantity: route.Units, LiftLimit: action == StationExchange.Buy ? route.Local.Ask.Amount : route.HedgeBid.Amount,
        DockCompletion: completion);
    }

    session.Player.Orders.Enqueue(order);
    session.Continue();
    if (!completion.Task.Wait(TimeSpan.FromSeconds(4)))
      return new(true, "Dock order queued");
    var result = completion.Task.Result;
    return new(result.Ok, result.Message, result.ErrorCode);
  }

  public static Result Simple(
    CampaignRunner.LiveSession session,
    PlayerOrderKind kind,
    string? sku = null,
    bool continueSession = true,
    string? message = null)
  {
    var order = new PlayerOrder(kind, SkuLabel: sku);
    var msg = message ?? kind switch
    {
      PlayerOrderKind.DepartManifest => DepartMessage(session),
      PlayerOrderKind.Wait => "Wait — holding berth (standing still accrues)",
      PlayerOrderKind.RefuseStandby => "Standby refused (≠ premium)",
      PlayerOrderKind.AcceptStandby => "Standby accepted — work the window",
      PlayerOrderKind.PayPremium => PremiumMessage(session),
      PlayerOrderKind.RequestOverhaul => "Overhaul requested — yard bill from cash",
      _ => kind.ToString(),
    };
    return Apply(session, order, continueSession, msg);
  }

  static string DepartMessage(CampaignRunner.LiveSession session)
  {
    var pay = session.Player.Manifest.Lots.Sum(l => l.DestBid * l.Quantity);
    return pay > 0.5m
      ? $"Depart — CCA ~{pay:0} opens on sail"
      : "Depart — empty reposition";
  }

  static string PremiumMessage(CampaignRunner.LiveSession session)
  {
    var entry = session.Ids.Registry.TryGet(session.Ids.Carrier);
    var payable = entry?.PremiumPayable ?? 0m;
    return payable > 0.05m
      ? $"Pay premium — settle {payable:0.#} payable"
      : "Pay premium — remittance";
  }

  public static Result Apply(
    CampaignRunner.LiveSession session,
    PlayerOrder order,
    bool continueSession,
    string message)
  {
    var usedBefore = session.Player.Manifest.Used;
    var levyPayment = order.Kind == PlayerOrderKind.DepartManifest
                      && PlayerTrampAgent.IsLevyPaymentDecision(session.Player, session.CurrentSystemId);
    var ordersBefore = session.Player.Orders.Count;
    session.Player.IntentStack.Push(order, message);
    session.Player.Orders.Enqueue(order);
    if (continueSession)
    {
      session.Continue();
      // Full day pulse can exceed a few hundred ms at Max speed — wait longer, then
      // treat still-queued as success (sim is ticking; NeedsPlayerDecision is false).
      var drained = session.WaitForOrderDrain(ordersBefore, TimeSpan.FromSeconds(3));
      if (!drained && session.Player.Orders.Count > ordersBefore)
      {
        session.CaptureBridge();
        return new Result(true, $"{message} · queued", Advanced: continueSession);
      }
    }

    var usedAfter = session.Player.Manifest.Used;
    var decisionAfter = session.Agents.CarrierPulse.LastDecision;
    if (order.Kind == PlayerOrderKind.TravelTo && session.Player.Exchange.Cargo is not null
        && session.Player.LastAction is { ActionId: AgentActionIds.Travel, Ok: true } sailing)
    {
      // The hour loop can replace the agent's decision text with "underway" before
      // the command thread observes it. The structured travel result is retained.
      session.Player.IntentStack.MarkDone(order.Kind);
      return new Result(true, sailing.Message, Advanced: continueSession);
    }

    if (levyPayment)
    {
      // Payment is deliberately a separate dock decision; it does not consume any cargo.
      if (session.Player.Levy == LevyState.Paid)
        return new Result(true, session.Player.LevyNote, Advanced: continueSession);
      if (!decisionAfter.Contains("levy unpaid", StringComparison.Ordinal))
        return new Result(true, "Levy payment queued", Advanced: continueSession);
    }

    if (!TryInterpretOutcome(order.Kind, usedBefore, usedAfter, decisionAfter, message,
          out var ok, out var errorCode, out var finalMessage))
    {
      ok = true;
      errorCode = null;
      finalMessage = message;
    }

    if (ok)
    {
      if (decisionAfter.StartsWith("lifting", StringComparison.OrdinalIgnoreCase))
      {
        session.Player.IntentStack.MarkWaitingCargo(decisionAfter);
      }
      else if (decisionAfter.StartsWith("bunkering", StringComparison.OrdinalIgnoreCase))
      {
        session.Player.IntentStack.MarkWaitingFuel(decisionAfter);
      }
      else if (decisionAfter.StartsWith("depart ", StringComparison.OrdinalIgnoreCase)
               || decisionAfter.StartsWith("reposition", StringComparison.OrdinalIgnoreCase)
               || decisionAfter.Contains("travel", StringComparison.OrdinalIgnoreCase))
      {
        session.Player.IntentStack.MarkDone(order.Kind);
      }
      else
      {
        session.Player.IntentStack.MarkDone(order.Kind);
      }
    }
    else
    {
      session.Player.IntentStack.MarkFailed(order.Kind, finalMessage);
    }

    return ok
      ? new Result(true, finalMessage, Advanced: continueSession)
      : new Result(false, finalMessage, errorCode, Advanced: continueSession);
  }

  public static Result PrepareAndDepart(
    CampaignRunner.LiveSession session,
    bool premium,
    bool overhaul,
    string? sku = null,
    bool continueSession = true)
  {
    foreach (var order in session.Player.IntentStack.PushPrepareAndDepart(premium, overhaul, sku))
    {
      session.Player.Orders.Enqueue(order);
    }

    if (continueSession)
    {
      session.Continue();
    }

    return new Result(true, "prepare-and-depart queued", Advanced: continueSession);
  }

  public static Result CancelStack(CampaignRunner.LiveSession session)
  {
    session.Player.Orders.Clear();
    session.Player.IntentStack.Clear();
    return new Result(true, "stack cleared");
  }

  private static bool TryInterpretOutcome(
    PlayerOrderKind kind,
    decimal usedBefore,
    decimal usedAfter,
    string decisionAfter,
    string enqueueMessage,
    out bool ok,
    out string? errorCode,
    out string finalMessage)
  {
    ok = true;
    errorCode = null;
    finalMessage = enqueueMessage;
    decisionAfter ??= "";

    switch (kind)
    {
      case PlayerOrderKind.CommitSpot:
        if (usedAfter > usedBefore + 0.0001m)
        {
          ok = true;
          finalMessage = decisionAfter.StartsWith("manifest +", StringComparison.OrdinalIgnoreCase)
            ? decisionAfter
            : $"manifest +{(usedAfter - usedBefore):0} ({usedAfter:0}/{CampaignWorld.HullCargoCapacity:0})";
          return true;
        }

        if (decisionAfter.StartsWith("manifest +", StringComparison.OrdinalIgnoreCase))
        {
          ok = true;
          finalMessage = decisionAfter;
          return true;
        }

        ok = false;
        errorCode = decisionAfter.Contains("hold full", StringComparison.OrdinalIgnoreCase)
          ? PlayerActionErrorCodes.HoldFull
          : decisionAfter.Contains("not at load", StringComparison.OrdinalIgnoreCase)
            ? PlayerActionErrorCodes.NotAtDock
            : PlayerActionErrorCodes.Rejected;
        finalMessage = decisionAfter.Length > 0 ? decisionAfter : "spot not committed";
        return true;

      case PlayerOrderKind.DepartManifest:
        // Lift/bunker deferrals put the lot back and re-queue — still a successful order accept.
        if (decisionAfter.StartsWith("lifting", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.StartsWith("bunkering", StringComparison.OrdinalIgnoreCase))
        {
          ok = true;
          finalMessage = decisionAfter;
          return true;
        }

        // Require a real manifest drop — stale LastDecision "depart …" must not count as success.
        if (usedAfter + 0.0001m < usedBefore
            && decisionAfter.StartsWith("depart ", StringComparison.OrdinalIgnoreCase))
        {
          ok = true;
          finalMessage = decisionAfter;
          return true;
        }

        if (usedAfter + 0.0001m < usedBefore)
        {
          ok = true;
          finalMessage = decisionAfter.Length > 0 ? decisionAfter : enqueueMessage;
          return true;
        }

        ok = false;
        errorCode = decisionAfter.Contains("empty", StringComparison.OrdinalIgnoreCase)
          ? "empty"
          : PlayerActionErrorCodes.Busy;
        finalMessage = decisionAfter.Length > 0 ? decisionAfter : "depart failed";
        return true;

      case PlayerOrderKind.TravelTo:
        if (decisionAfter.Contains("travel", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.Contains("bunkering", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.Contains("reposition", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.Contains("awaiting departure", StringComparison.OrdinalIgnoreCase))
        {
          ok = true;
          finalMessage = decisionAfter.Length > 0 ? decisionAfter : enqueueMessage;
          return true;
        }

        if (decisionAfter.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.Contains("no route", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.Contains("already", StringComparison.OrdinalIgnoreCase)
            || decisionAfter.Contains("busy", StringComparison.OrdinalIgnoreCase))
        {
          ok = false;
          errorCode = PlayerActionErrorCodes.Rejected;
          finalMessage = decisionAfter;
          return true;
        }

        // Still queued / not observed yet — keep optimistic enqueue message but mark incomplete wait.
        ok = false;
        errorCode = PlayerActionErrorCodes.Busy;
        finalMessage = decisionAfter.Length > 0 ? decisionAfter : "travel not started";
        return true;

      default:
        return false;
    }
  }

  private static Result Fail(string errorCode, string message) =>
    new(false, message, errorCode);
}
