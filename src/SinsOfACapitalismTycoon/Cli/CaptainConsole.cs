using System.Diagnostics;
using Novolis.Economy.Logistics;
using Novolis.Agent.Core;
using Novolis.Agent.Surface;
using Spectre.Console;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Cli;

/// <summary>
/// Text captain bridge — scriptable. Verbs mirror Avalonia:
/// status, spot, charters, manifest, accept N, depart, travel &lt;system&gt;,
/// refuse, wait, premium, overhaul, board mesh|dock, step, continue, resume, help, quit.
/// </summary>
internal static class CaptainConsole
{
  public static async Task<int> RunAsync(RunOptions options)
  {
    var session = await OpenSessionAsync(options).ConfigureAwait(false);
    ConfigureAutopilot(session, options);
    if (!session.Player.Autopilot && string.IsNullOrWhiteSpace(options.LoadSave))
    {
      session.SetClock(DecisionAttention.HardPause);
      session.PauseMode = CaptainPauseMode.UntilDecision;
    }

    WireSessionEvents(session);

    var bridge = new CaptainBridgeService(session);
    await using var surface = AttachAgentSurface(bridge);
    LogAgentEndpoints(surface);

    var runTask = Task.Run(async () =>
      await session.RunAsync(quiet: true, story: false).ConfigureAwait(false));

    await WaitForFirstPauseAsync(session).ConfigureAwait(false);

    if (IsHeadlessAiRun(session, options))
      return await CompleteHeadlessAiAsync(session, runTask, options).ConfigureAwait(false);

    var flags = new CommandRunFlags();
    var exitCode = await ExecuteCommandsAsync(options, session, bridge, flags).ConfigureAwait(false);

    exitCode = await AwaitRunTaskAsync(session, runTask, exitCode).ConfigureAwait(false);
    if (exitCode != 0)
      return exitCode;

    if (options.Playtest)
      return FinishPlaytest(session, options, flags);

    PrintStatus(session, banner: false);
    AnsiConsole.WriteLine();
    SpectreHeadlessReport.Write(AnsiConsole.Console, session.ToResult());
    return exitCode;
  }

  private static async Task<CampaignRunner.LiveSession> OpenSessionAsync(RunOptions options)
  {
    if (!string.IsNullOrWhiteSpace(options.LoadSave))
    {
      var save = await CampaignSaveResolver.ResolveAsync(options.LoadSave).ConfigureAwait(false)
                 ?? throw new InvalidOperationException($"Save not found: {options.LoadSave}");
      Console.WriteLine($"Loading checkpoint {save.Id:N} · {save.Label} · d{save.DayIndex}");
      return await CampaignRunner.LiveSession.FromSaveAsync(save).ConfigureAwait(false);
    }

    return new CampaignRunner.LiveSession(
      options.Seed,
      options.DaysHours,
      options.Drama,
      playerControl: true,
      autopilot: options.Autopilot,
      localBoard: options.Board == JobBoardScope.Dock,
      lastTramp: options.LastTramp);
  }

  private static void ConfigureAutopilot(CampaignRunner.LiveSession session, RunOptions options)
  {
    NeuralAutopilotBootstrap.ApplyIfRequested(session, options.NeuralAutopilot);
    if (!session.Player.Autopilot)
      return;

    // Headless AI runs: never park on SoftFail / HardPause for James.
    session.PauseMode = CaptainPauseMode.Never;
    session.Player.Attention = DecisionAttention.RunAlways;
  }

  private static void WireSessionEvents(CampaignRunner.LiveSession session)
  {
    session.AwaitingDecision += () => PrintStatus(session, banner: true);
    session.DayEnded += () =>
    {
      if (session.IsWaitingForCaptain || session.IsComplete) return;
      var d = session.Agents.CarrierPulse.LastDecision;
      if (d.Contains("underway", StringComparison.OrdinalIgnoreCase)
          || d.Contains("reposition", StringComparison.OrdinalIgnoreCase)
          || d.Contains("awaiting departure", StringComparison.OrdinalIgnoreCase))
      {
        Console.Error.WriteLine($"… d{session.Sim.State.Clock.Date.DayIndex} {CampaignWorld.PlayerHullName}: {d}");
      }
    };
  }

  private static AgentSurface? AttachAgentSurface(CaptainBridgeService bridge) =>
    AgentSurface.AttachAll(
      bridge,
      CaptainAgentSurfaceContract.Definition,
      new AgentAttachOptions
      {
        EnableIpc = true,
        EnableHttp = true,
        EnableTcp = true,
        IpcAddress = SinsSessionEndpoints.PipeName,
      });

  private static void LogAgentEndpoints(AgentSurface? surface)
  {
    if (surface?.HttpBaseUrl is { } httpUrl)
      Console.Error.WriteLine($"session HTTP {httpUrl}");
    if (surface?.TcpPort is { } tcpPort)
      Console.Error.WriteLine($"session TCP jsonl 127.0.0.1:{tcpPort}");
  }

  private static async Task WaitForFirstPauseAsync(CampaignRunner.LiveSession session)
  {
    while (!session.IsComplete && !session.IsWaitingForCaptain)
      await Task.Delay(50).ConfigureAwait(false);
  }

  private static bool IsHeadlessAiRun(CampaignRunner.LiveSession session, RunOptions options) =>
    session.Player.Autopilot
    && string.IsNullOrWhiteSpace(options.Commands)
    && !options.Playtest;

  private static async Task<int> CompleteHeadlessAiAsync(
    CampaignRunner.LiveSession session,
    Task runTask,
    RunOptions options)
  {
    while (!session.IsComplete)
    {
      if (session.IsWaitingForCaptain)
        session.Continue();
      await Task.Delay(50).ConfigureAwait(false);
    }

    try
    {
      await runTask.ConfigureAwait(false);
    }
    catch (Exception ex)
    {
      Console.Error.WriteLine($"RUN FAILED: {ex}");
      return 1;
    }

    PrintStatus(session, banner: true);
    var cash = session.Sim.State.World.Ledgers.TryGetValue(session.Ids.Carrier, out var led)
      ? led.Cash.Amount
      : 0m;
    var operable = session.Ids.Registry.CanOperate(session.Ids.Carrier);
    var day = session.Sim.State.Clock.Date.DayIndex;
    var ok = operable && cash >= 500m && day >= Math.Max(1, (int)(options.DaysHours / 24) - 2);
    var line = ok
      ? $"AI HORIZON PASS — d{day} cash {cash:0} operable"
      : $"AI HORIZON FAIL — d{day} cash {cash:0} operable={operable}";
    Console.WriteLine();
    Console.WriteLine(line);
    Console.Error.WriteLine(line);
    return ok ? 0 : 1;
  }

  private sealed class CommandRunFlags
  {
    public bool Hauled;
    public bool Traveled;
    public bool RemoteReject;
    public int ExitCode;
  }

  private static IEnumerable<string> ResolveCommandSource(RunOptions options) =>
    options.Playtest
      ? (options.LastTramp ? LastTrampPlaytestScript() : PlaytestScript())
      : !string.IsNullOrWhiteSpace(options.Commands)
        ? options.Commands.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : ReadInteractive();

  private static async Task<int> ExecuteCommandsAsync(
    RunOptions options,
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    CommandRunFlags flags)
  {
    foreach (var raw in ResolveCommandSource(options))
    {
      if (session.IsComplete) break;
      var line = raw.Trim();
      if (line.Length == 0 || line.StartsWith('#')) continue;

      if (!IsFreeCommand(line) && !session.IsWaitingForCaptain && !session.IsComplete)
        await WaitPause(session).ConfigureAwait(false);

      var before = session.HoursDone;
      var result = Handle(line, session, bridge, ref flags.Hauled, ref flags.Traveled, ref flags.RemoteReject);
      if (result == HandleResult.Quit)
      {
        session.ResumeToHorizon();
        break;
      }

      if (result == HandleResult.Fail)
      {
        flags.ExitCode = 1;
        session.ResumeToHorizon();
        break;
      }

      if (result == HandleResult.WaitBerth)
      {
        flags.ExitCode = await WaitForDockSpotAsync(session).ConfigureAwait(false);
        if (flags.ExitCode != 0)
        {
          session.ResumeToHorizon();
          break;
        }

        continue;
      }

      if (result == HandleResult.Advanced)
      {
        // Continue can legitimately return to the same decision without advancing (e.g. a levy).
        var mayStayHere = line.Equals("continue", StringComparison.OrdinalIgnoreCase)
                       || line.Equals("go", StringComparison.OrdinalIgnoreCase);
        await WaitPause(session, mayStayHere ? null : before).ConfigureAwait(false);
      }
    }

    return flags.ExitCode;
  }

  private static bool HasAtDockSpot(CampaignRunner.LiveSession session) =>
    session.ListJobs().Any(j => j.AtOrigin)
    || CaptainJobBoard.ListLiveFreight(
         session.Sim, session.Ids, session.Player.DefaultProfile, session.CurrentSystemId)
       .Any(j => j.AtOrigin);

  private static async Task<int> WaitForDockSpotAsync(CampaignRunner.LiveSession session)
  {
    var guard = 0;
    while (!session.IsComplete && guard++ < 48)
    {
      session.Player.DockBoardOnly = false;
      if (HasAtDockSpot(session))
      {
        Console.WriteLine($"AT-DOCK spot ready @ {session.CurrentSystemId}");
        return 0;
      }

      Console.WriteLine(
        $"… waiting dock ({session.CurrentSystemId}) · {session.Agents.CarrierPulse.LastDecision}");
      session.Continue();
      await WaitPause(session).ConfigureAwait(false);
    }

    if (!HasAtDockSpot(session))
    {
      Console.WriteLine("Timed out waiting for AT-DOCK spot");
      return 1;
    }

    return 0;
  }

  private static async Task<int> AwaitRunTaskAsync(
    CampaignRunner.LiveSession session,
    Task runTask,
    int exitCode)
  {
    if (!runTask.IsCompleted) session.ResumeToHorizon();
    try
    {
      await runTask.ConfigureAwait(false);
    }
    catch (Exception ex)
    {
      Console.Error.WriteLine($"RUN FAILED: {ex}");
      Console.Out.Flush();
      Console.Error.Flush();
      return 1;
    }

    return exitCode;
  }

  private static int FinishPlaytest(
    CampaignRunner.LiveSession session,
    RunOptions options,
    CommandRunFlags flags)
  {
    if (options.LastTramp)
    {
      var r = session.ToResult();
      var okLt = r.LastTrampWon && !r.LastTrampLost;
      var lineLt = okLt
        ? $"PLAYTEST LAST-TRAMP PASS — operable={r.Survival?.OperableCount} won={r.LastTrampWon}"
        : $"PLAYTEST LAST-TRAMP FAIL — operable={r.Survival?.OperableCount} won={r.LastTrampWon} lost={r.LastTrampLost} calypso={r.Survival?.CalypsoOperable}";
      Console.WriteLine();
      Console.WriteLine(lineLt);
      Console.Error.WriteLine(lineLt);
      Console.Out.Flush();
      Console.Error.Flush();
      return okLt ? 0 : 1;
    }

    var paid = session.Player.OpenVoyage is { PaydaySeen: true, Receipt.Length: > 0 };
    var ok = flags.Traveled && flags.Hauled && flags.RemoteReject && paid;
    var line = ok
      ? $"PLAYTEST PASS — travel={flags.Traveled} haul={flags.Hauled} remote-reject={flags.RemoteReject} paid={paid}"
      : $"PLAYTEST FAIL — travel={flags.Traveled} haul={flags.Hauled} remote-reject={flags.RemoteReject} paid={paid}";
    Console.WriteLine();
    Console.WriteLine(line);
    Console.Error.WriteLine(line);
    Console.Out.Flush();
    Console.Error.Flush();
    return ok ? 0 : 1;
  }

  private static async Task WaitPause(CampaignRunner.LiveSession session, long? afterHour = null)
  {
    var sw = Stopwatch.StartNew();
    while ((!session.IsWaitingForCaptain || session.HoursDone <= afterHour)
           && !session.IsComplete && sw.Elapsed < TimeSpan.FromMinutes(3))
    {
      await Task.Delay(50).ConfigureAwait(false);
    }
  }

  private static IEnumerable<string> PlaytestScript()
  {
    // Spot intel → reject remote accept → travel to load hub → accept → depart → refuse standby if any → finish.
    yield return "status";
    yield return "spot";
    yield return "accept-remote"; // must refuse — not at load dock
    yield return "travel-to-best";
    yield return "continue";
    // Arrival may take several days; keep flowing until AT-DOCK appears or horizon.
    yield return "wait-dock-spot";
    yield return "accept-at-dock";
    yield return "step"; // Let the first away-dock levy expire before leaving with the load.
    yield return "depart";
    yield return "continue";
    yield return "status";
    yield return "refuse";
    yield return "resume";
  }

  private static IEnumerable<string> LastTrampPlaytestScript()
  {
    // Autopilot SurvivalCaptain does the hauls; we only keep time flowing to horizon / win.
    yield return "status";
    yield return "resume";
  }

  private static IEnumerable<string> ReadInteractive()
  {
    Console.WriteLine();
    Console.WriteLine($"{CampaignWorld.PlayerMasterLabel} — text captain bridge");
    Console.WriteLine("See spot anywhere; accept only at load dock; travel empty. Type help.");
    while (true)
    {
      Console.Write("calypso> ");
      var line = Console.ReadLine();
      if (line is null) yield break;
      yield return line;
      if (line.Trim() is "quit" or "exit") yield break;
    }
  }

  private static bool IsFreeCommand(string line)
  {
    var cmd = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
    return cmd is "status" or "spot" or "jobs" or "charters" or "market" or "market-orders" or "manifest" or "help" or "?"
      or "board" or "profile" or "step" or "continue" or "resume" or "quit" or "exit"
      or "save" or "saves" or "load"
      or "travel-to-best" or "accept-at-dock" or "accept-remote" or "wait-dock-spot"
      or "accept-charter" or "buy" or "sell";
  }

  private enum HandleResult { Ok, Advanced, Quit, Fail, WaitBerth }

  private sealed class HandleFlags
  {
    public bool Hauled;
    public bool Traveled;
    public bool RemoteReject;
  }

  private static HandleResult Handle(
    string line,
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    ref bool hauled,
    ref bool traveled,
    ref bool remoteReject)
  {
    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var cmd = parts[0].ToLowerInvariant();
    var flags = new HandleFlags { Hauled = hauled, Traveled = traveled, RemoteReject = remoteReject };
    var result = DispatchCommand(cmd, parts, session, bridge, flags);
    hauled = flags.Hauled;
    traveled = flags.Traveled;
    remoteReject = flags.RemoteReject;
    return result;
  }

  private static HandleResult DispatchCommand(
    string cmd,
    string[] parts,
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    HandleFlags flags) =>
    cmd switch
    {
      "help" or "?" => CmdHelp(),
      "status" => CmdStatus(session),
      "spot" or "jobs" => CmdSpot(session),
      "charters" => CmdCharters(session),
      "market" => CmdExchange(session, parts.Skip(1).FirstOrDefault()),
      "market-orders" => CmdMarket(session),
      "buy-cargo" => CmdTrade(bridge, session, parts, StationExchange.Buy),
      "sell-cargo" => CmdTrade(bridge, session, parts, StationExchange.Sell),
      "hedge" => CmdTrade(bridge, session, parts, StationExchange.Hedge),
      "manifest" => CmdManifest(session),
      "board" => CmdBoard(parts, session),
      "profile" => CmdProfile(parts, session),
      "accept" => CmdAccept(parts, session, bridge, flags),
      "accept-remote" => CmdAcceptRemote(session, flags),
      "accept-at-dock" or "accept-at-berth" => CmdAcceptAtDock(session, bridge, flags),
      "depart" => CmdDepart(parts, session, bridge),
      "travel" => CmdTravel(parts, bridge, flags),
      "travel-to-best" => CmdTravelToBest(session, bridge, flags),
      "wait-dock-spot" => HandleResult.WaitBerth,
      "accept-charter" => CmdAcceptCharter(parts, session, bridge, flags),
      "buy" or "sell" => CmdBuySell(cmd, parts, session, bridge),
      "wait" => CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Wait }),
      "refuse" => CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.RefuseStandby }),
      "premium" => CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Premium }),
      "overhaul" => CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Overhaul }),
      "step" => CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Step }),
      "continue" or "go" => CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Continue }),
      "resume" => CmdResume(bridge),
      "save" => CmdSave(parts, bridge),
      "saves" => CmdSaves(),
      "load" => CmdLoadHint(),
      "quit" or "exit" => HandleResult.Quit,
      _ => CmdUnknown(cmd),
    };

  private static HandleResult CmdHelp()
  {
    Console.WriteLine(
      """
      status / market [systemId] / spot / charters / manifest
      buy-cargo <provisions|ore|parts> <destSystemId>
      travel <systemId>     Sail with owned cargo, or reposition empty
      hedge <systemId>      Lock a buyer for the owned lot
      sell-cargo           Sell the owned lot at this dock
      accept N              Commit freight spot N if AT load dock (else refuse)
      accept-at-dock       First AT-DOCK freight into manifest
      accept-charter N      Commit goods charter N (or standby)
      market-orders        Legacy dock order book
      buy N / sell N        Legacy dock ASK/BID into Calypso stock
      depart [sku]          Depart manifest lot
      travel-to-best        Travel to best remote freight origin
      refuse / wait / premium / overhaul
      board mesh|dock       Spot intel filter (aliases: network|berth|local)
      step / continue / resume / quit
      save [label] / saves / load latest|<guid>
      """);
    return HandleResult.Ok;
  }

  private static HandleResult CmdStatus(CampaignRunner.LiveSession session)
  {
    PrintStatus(session, banner: false);
    return HandleResult.Ok;
  }

  private static HandleResult CmdSpot(CampaignRunner.LiveSession session)
  {
    PrintSpot(session);
    return HandleResult.Ok;
  }

  private static HandleResult CmdCharters(CampaignRunner.LiveSession session)
  {
    PrintCharters(session);
    return HandleResult.Ok;
  }

  private static HandleResult CmdMarket(CampaignRunner.LiveSession session)
  {
    PrintMarket(session);
    return HandleResult.Ok;
  }

  private static HandleResult CmdExchange(CampaignRunner.LiveSession session, string? system)
  {
    var bridge = session.LastBridge;
    if (bridge?.Exchange is not { } board)
      return HandleResult.Ok;
    Console.WriteLine($"{bridge.CurrentSystemName} · Cash {bridge.CashLine} · Protected reserve {StationExchange.CashReserve:0}");
    if (board.PassageStatus is { } passage)
      Console.WriteLine(passage);
    foreach (var row in board.Local)
      Console.WriteLine($"{row.Commodity.Name}: buy {row.Ask.Amount:0.00}, local bid {row.Bid.Amount:0.00}, stock {row.Stock}; {row.Reason}");
    foreach (var route in board.Routes.Where(r => system is null || r.DestSystemId.Equals(system, StringComparison.OrdinalIgnoreCase)))
    {
      Console.WriteLine($"{route.Local.Commodity.Name} → {route.DestName}: {route.Units} units, "
        + $"buy {route.Local.Ask.Amount:0.00}, forecast sell {route.Destination.Bid.Amount:0.00}; "
        + $"{route.Timing.Summary} · {route.Risk} · {route.Destination.Confidence}% confidence · {route.Trade.NetText}");
      if (system is not null)
        Console.WriteLine($"{route.Timing.Calculation}\n{route.RiskNote}\nProjected arrival cash {route.Trade.ArrivalCash:0.00} credits\n{route.Trade.MathText}");
    }
    if (board.Sale is { } sale)
      Console.WriteLine($"Current sale: {sale.NetText}\n{sale.ArrivalText}\n{sale.MathText}");
    if (board.Receipt is { } receipt)
      Console.WriteLine($"Trade settled: {receipt.NetText}\n{receipt.ArrivalText}\n{receipt.MathText}");
    return HandleResult.Ok;
  }

  private static HandleResult CmdTrade(CaptainBridgeService bridge, CampaignRunner.LiveSession session,
    string[] parts, string action)
  {
    var command = new AgentCommand { ActionId = action };
    if (action == StationExchange.Buy && parts.Length == 3)
      command.With(AgentCommandKeys.Sku, parts[1]).With(AgentCommandKeys.DestSystemId, parts[2]);
    else if (action == StationExchange.Hedge && parts.Length == 2)
      command.With(AgentCommandKeys.DestSystemId, parts[1]);
    var result = bridge.Execute(command);
    Console.WriteLine(result.Message);
    if (!result.Ok)
      return HandleResult.Fail;
    if (action == StationExchange.Sell && session.LastBridge?.Exchange?.Receipt is { } receipt)
      Console.WriteLine($"Trade settled: {receipt.NetText}\n{receipt.ArrivalText}\n{receipt.MathText}");
    return HandleResult.Ok;
  }

  private static HandleResult CmdManifest(CampaignRunner.LiveSession session)
  {
    PrintManifest(session);
    return HandleResult.Ok;
  }

  private static HandleResult CmdBoard(string[] parts, CampaignRunner.LiveSession session)
  {
    if (parts.Length >= 2)
    {
      session.Player.DockBoardOnly = parts[1].Equals("dock", StringComparison.OrdinalIgnoreCase)
                                      || parts[1].Equals("berth", StringComparison.OrdinalIgnoreCase)
                                      || parts[1].Equals("local", StringComparison.OrdinalIgnoreCase);
      if (parts[1].Equals("mesh", StringComparison.OrdinalIgnoreCase)
          || parts[1].Equals("network", StringComparison.OrdinalIgnoreCase)
          || parts[1].Equals("all", StringComparison.OrdinalIgnoreCase)
          || parts[1].Equals("global", StringComparison.OrdinalIgnoreCase))
      {
        session.Player.DockBoardOnly = false;
      }
    }

    Console.WriteLine($"board → {(session.Player.DockBoardOnly ? "dock" : "mesh")}");
    PrintSpot(session);
    return HandleResult.Ok;
  }

  private static HandleResult CmdProfile(string[] parts, CampaignRunner.LiveSession session)
  {
    if (parts.Length >= 2)
    {
      session.Player.DefaultProfile = parts[1].ToLowerInvariant() switch
      {
        "slow" => TransitProfile.SlowEconomic,
        "std" or "standard" => TransitProfile.StandardCommercial,
        "priority" or "pri" => TransitProfile.PriorityCommercial,
        _ => session.Player.DefaultProfile
      };
    }

    Console.WriteLine($"profile = {session.Player.DefaultProfile}");
    return HandleResult.Ok;
  }

  private static HandleResult CmdAccept(
    string[] parts,
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    HandleFlags flags)
  {
    var spots = session.ListJobs();
    if (spots.Count == 0)
    {
      Console.WriteLine("No spot postings");
      return HandleResult.Ok;
    }

    var idx = 0;
    if (parts.Length >= 2 && !int.TryParse(parts[1], out idx))
    {
      Console.WriteLine("accept N");
      return HandleResult.Fail;
    }

    if (idx < 0 || idx >= spots.Count)
    {
      Console.WriteLine("index out of range");
      return HandleResult.Fail;
    }

    var job = spots[idx];
    if (!job.AtOrigin)
    {
      flags.RemoteReject = true;
      Console.WriteLine($"REJECTED — not at load dock ({job.OriginName}). Travel first; posting may vanish.");
      return HandleResult.Ok;
    }

    return CommitAndContinue(session, bridge, job, flags);
  }

  private static HandleResult CmdAcceptRemote(CampaignRunner.LiveSession session, HandleFlags flags)
  {
    session.Player.DockBoardOnly = false;
    var job = session.ListJobs().FirstOrDefault(j => !j.AtOrigin);
    if (job is null)
    {
      Console.WriteLine("No remote spot to reject");
      flags.RemoteReject = true;
      return HandleResult.Ok;
    }

    flags.RemoteReject = true;
    Console.WriteLine($"REJECTED — not at load dock ({job.OriginName}). Travel first.");
    return HandleResult.Ok;
  }

  private static HandleResult CmdAcceptAtDock(
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    HandleFlags flags)
  {
    var job = CaptainJobBoard.ListLiveFreight(
        session.Sim, session.Ids, session.Player.DefaultProfile, session.CurrentSystemId, take: 16)
      .FirstOrDefault(j => j.AtOrigin);
    if (job is null)
    {
      Console.WriteLine("No AT-DOCK freight — try travel-to-best");
      return HandleResult.Ok;
    }

    return CommitAndContinue(session, bridge, job, flags);
  }

  private static HandleResult CmdDepart(string[] parts, CampaignRunner.LiveSession session, CaptainBridgeService bridge)
  {
    var sku = parts.Length >= 2 ? parts[1] : null;
    var payingLevy = PlayerTrampAgent.IsLevyPaymentDecision(session.Player, session.CurrentSystemId);
    var result = CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Depart }
      .With(AgentCommandKeys.Sku, sku));
    // Paying clears the dock decision synchronously; it does not advance the clock.
    return payingLevy && result == HandleResult.Advanced ? HandleResult.Ok : result;
  }

  private static HandleResult CmdTravel(string[] parts, CaptainBridgeService bridge, HandleFlags flags)
  {
    if (parts.Length < 2)
    {
      Console.WriteLine("travel <systemId>");
      return HandleResult.Ok;
    }

    flags.Traveled = true;
    return CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Travel }
      .With(AgentCommandKeys.DestSystemId, parts[1]));
  }

  private static HandleResult CmdTravelToBest(
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    HandleFlags flags)
  {
    var live = CaptainJobBoard.ListLiveFreight(
        session.Sim, session.Ids, session.Player.DefaultProfile, session.CurrentSystemId, take: 32)
      .OrderByDescending(j => j.Margin)
      .ToList();
    var remote = live.FirstOrDefault(j => !j.AtOrigin && j.Margin > 0m)
                 ?? live.FirstOrDefault(j => !j.AtOrigin);
    if (remote is null)
    {
      Console.WriteLine("No remote freight origin to travel to");
      return HandleResult.Ok;
    }

    flags.Traveled = true;
    Console.WriteLine($"(best) {remote.OriginName} for {remote.Label}");
    return CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.Travel }
      .With(AgentCommandKeys.DestSystemId, remote.OriginSystemId));
  }

  private static HandleResult CmdAcceptCharter(
    string[] parts,
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    HandleFlags flags)
  {
    var list = session.ListCharters();
    if (parts.Length < 2 || !int.TryParse(parts[1], out var ci) || ci < 0 || ci >= list.Count)
    {
      Console.WriteLine("accept-charter N");
      PrintCharters(session);
      return HandleResult.Ok;
    }

    flags.Hauled = true;
    return CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.AcceptCharter }
      .With(AgentCommandKeys.Index, ci));
  }

  private static HandleResult CmdBuySell(
    string cmd,
    string[] parts,
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge)
  {
    var market = session.ListMarket();
    if (parts.Length < 2 || !int.TryParse(parts[1], out var mi) || mi < 0 || mi >= market.Count)
    {
      Console.WriteLine($"{cmd} N");
      PrintMarket(session);
      return HandleResult.Ok;
    }

    return CaptainAdvance(bridge, new AgentCommand
    {
      ActionId = cmd == "buy" ? AgentActionIds.MarketBuy : AgentActionIds.MarketSell,
    }.With(AgentCommandKeys.Index, mi));
  }

  private static HandleResult CmdResume(CaptainBridgeService bridge)
  {
    bridge.Execute(new AgentCommand { ActionId = AgentActionIds.Resume });
    return HandleResult.Quit;
  }

  private static HandleResult CmdSave(string[] parts, CaptainBridgeService bridge)
  {
    var label = parts.Length > 1 ? string.Join(' ', parts.Skip(1)) : null;
    var saveResult = bridge.Execute(new AgentCommand { ActionId = AgentActionIds.Save }
      .With(AgentCommandKeys.Label, label));
    Console.WriteLine(saveResult.Ok
      ? $"{saveResult.Message} → {CampaignSaveStore.Default.RootPath}"
      : $"Save failed: {saveResult.Message}");
    return saveResult.Ok ? HandleResult.Ok : HandleResult.Fail;
  }

  private static HandleResult CmdSaves()
  {
    foreach (var s in CampaignSaveStore.Default.List().Take(12))
      Console.WriteLine($"{s.Id:N}  d{s.DayIndex}  {s.SavedUtc:u}  {s.Label}  {s.SurvivalLine}");
    return HandleResult.Ok;
  }

  private static HandleResult CmdLoadHint()
  {
    Console.WriteLine("Resume only at launch: --load latest|<guid>");
    return HandleResult.Ok;
  }

  private static HandleResult CmdUnknown(string cmd)
  {
    Console.WriteLine($"Unknown '{cmd}' — help");
    return HandleResult.Ok;
  }

  private static HandleResult CaptainAdvance(CaptainBridgeService bridge, AgentCommand command)
  {
    var result = bridge.Execute(command);
    Console.WriteLine(result.Ok
      ? result.Message
      : $"FAIL [{result.ErrorCode ?? "error"}] {result.Message}");
    return result.Ok ? HandleResult.Advanced : HandleResult.Ok;
  }

  private static HandleResult CommitAndContinue(
    CampaignRunner.LiveSession session,
    CaptainBridgeService bridge,
    CaptainJobBoard.SpotCandidate job,
    HandleFlags flags)
  {
    var spots = session.ListJobs();
    var idx = spots.ToList().FindIndex(j =>
      j.OriginSystemId == job.OriginSystemId
      && j.DestSystemId == job.DestSystemId
      && j.SkuLabel == job.SkuLabel
      && j.Quantity == job.Quantity);
    if (idx < 0) idx = 0;
    flags.Hauled = true;
    return CaptainAdvance(bridge, new AgentCommand { ActionId = AgentActionIds.AcceptSpot }
      .With(AgentCommandKeys.Index, idx));
  }

  private static void PrintStatus(CampaignRunner.LiveSession session, bool banner)
  {
    var bridge = session.LastBridge ?? session.CaptureBridge();
    if (banner)
    {
      Console.WriteLine();
      Console.WriteLine("── DECISION ──────────────────────────────────────────");
    }

    Console.WriteLine($"d{bridge.Day}  {bridge.VoyageLine}");
    Console.WriteLine($"  cash {bridge.CashLine}  {bridge.StandingLine}  {bridge.HoldLine}");
    Console.WriteLine($"  decision: {bridge.DecisionLine}");
    if (!string.IsNullOrWhiteSpace(bridge.StandingHint))
      Console.WriteLine($"  {bridge.StandingHint}");
    if (bridge.LastAction is { } last)
    {
      var tag = last.Ok ? "ok" : (last.ErrorCode ?? "fail");
      Console.WriteLine($"  last-action: [{tag}] {last.ActionId} — {last.Message}");
    }

    Console.WriteLine($"  {bridge.MeshLine}");
    if (!string.IsNullOrEmpty(bridge.CoachLine)) Console.WriteLine($"  {bridge.CoachLine}");
    if (!string.IsNullOrEmpty(bridge.SurvivalLine)) Console.WriteLine($"  {bridge.SurvivalLine}");
    if (bridge.StandbyOffer) Console.WriteLine("  STANDBY — refuse | accept standby via charters");
    if (!string.IsNullOrEmpty(bridge.SoftFailLine)) Console.WriteLine($"  {bridge.SoftFailLine}");
    if (banner)
    {
      PrintSpot(session);
      PrintManifest(session);
      Console.WriteLine("─────────────────────────────────────────────────────");
    }
  }

  private static void PrintSpot(CampaignRunner.LiveSession session)
  {
    var spots = session.ListJobs();
    Console.WriteLine($"  [SPOT {(session.Player.DockBoardOnly ? "dock" : "mesh")}] {spots.Count}  (take = AT DOCK only)");
    for (var i = 0; i < spots.Count; i++)
    {
      var j = spots[i];
      var tag = j.AtOrigin ? "TAKE" : "INTEL";
      var quote = string.IsNullOrEmpty(j.QuoteLine) ? "" : $"  {j.QuoteLine}";
      if (j.AtOrigin && j.Hours > 0)
        quote += $" · {new HaulQuote.CashResult(session.Player.QuoteCash, j.QuotedNet).ArrivalText}";
      Console.WriteLine(
        $"    [{i}] {tag,-5} {j.Label}  pay {j.ContractPay:0}  lift {j.LiftCost:0}  Δ{j.Margin:0.#}  ×{j.Quantity:0}{quote}");
    }
  }

  private static void PrintCharters(CampaignRunner.LiveSession session)
  {
    var list = session.ListCharters();
    Console.WriteLine($"  [GOODS CHARTERS] {list.Count}  (firm escrow A→B · local dock only)");
    for (var i = 0; i < list.Count; i++)
    {
      var c = list[i];
      if (c.ContractPay > 0m)
      {
        Console.WriteLine(
          $"    [{i}] {(c.CanAcceptHere ? "TAKE" : "HOLD")} {c.Label}  pay {c.ContractPay:0}  lift {c.LiftCost:0}  Δ{c.Margin:0.#}");
      }
      else
      {
        Console.WriteLine($"    [{i}] [{c.Kind}] {c.Label} — {c.Detail}");
      }
    }
  }

  private static void PrintMarket(CampaignRunner.LiveSession session)
  {
    var list = session.ListMarket();
    Console.WriteLine($"  [MARKET @ {session.CurrentSystemId}] {list.Count}");
    for (var i = 0; i < list.Count; i++)
    {
      Console.WriteLine($"    [{i}] {list[i].Summary}");
    }
  }

  private static void PrintManifest(CampaignRunner.LiveSession session)
  {
    var m = session.Player.Manifest;
    Console.WriteLine($"  [MANIFEST] {m.Used:0}/{CampaignWorld.HullCargoCapacity:0}");
    foreach (var lot in m.Lots)
    {
      Console.WriteLine($"    {lot.SkuLabel} → {lot.DestSystemId} ×{lot.Quantity:0} [{lot.Profile}]");
    }
  }
}
