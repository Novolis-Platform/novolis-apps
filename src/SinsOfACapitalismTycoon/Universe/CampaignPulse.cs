using Novolis.Economy;
using Novolis.Economy.Agents;
using Novolis.Economy.Finance;
using Novolis.Economy.Logistics;
using Novolis.Economy.Production;
using Novolis.Economy.Simulation;
using Novolis.Simulation.Mesh;
using SinsOfACapitalismTycoon.Universe.Mesh.Sins;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// Hour + day commerce pulse collaborator for <see cref="CampaignRunner.LiveSession"/>.
/// Hour loop stays here; day-end is an ordered <see cref="CampaignDayPipeline"/> of components.
/// </summary>
internal sealed class CampaignPulse
{
  /// <summary>At UI speed 1, full NPC agent ticks every N hours (player tramp still every hour).</summary>
  private const int MaxSpeedAgentStrideHours = 12;
  /// <summary>Autopilot horizons need denser NPC ticks so freight markets stay alive.</summary>
  private const int AutopilotMaxSpeedAgentStrideHours = 2;

  private readonly CampaignRunner.LiveSession _session;
  private readonly CampaignDramaHost _dramaHost;
  private readonly PlayerTutorialHost? _tutorial;

  public CampaignPulse(
    CampaignRunner.LiveSession session,
    CampaignDramaHost dramaHost,
    PlayerTutorialHost? tutorial)
  {
    _session = session;
    _dramaHost = dramaHost;
    _tutorial = tutorial;
  }

  public async Task<int> PulseDaysAsync(int hours)
  {
    var sim = _session.Sim;
    var ids = _session.Ids;
    var agents = _session.Agents;
    var milestones = _session.Milestones;
    var bios = _session.Biographies;
    var credits = _session.Credits;
    var player = _session.Player;
    var maxSpeed = _session.PreferMaxSpeedThroughput;
    var agentStride = player.Autopilot ? AutopilotMaxSpeedAgentStrideHours : MaxSpeedAgentStrideHours;

    InsurancePulse.TickMorningReinstate(sim, ids.Registry, milestones);
    agents.RebuildPulse();
    var pulse = agents.PulseOrder;
    var priorThroughput = sim.ThroughputMode;
    var ran = 0;

    try
    {
      for (var h = 0; h < hours; h++)
      {
        var before = sim.State.Events.Count;
        if (!maxSpeed)
        {
          _dramaHost.TickHour(sim);
        }

        var ctx = new AgentContext(
          sim,
          new DeterministicRandom(sim.State.Seed ^ (ulong)sim.State.Clock.HourIndex));
        var levyBefore = player.Levy;

        if (maxSpeed && h % agentStride != 0)
        {
          agents.CarrierPulse.Tick(ctx);
        }
        else
        {
          AgentScheduler.TickAll(pulse, ctx);
        }

        // Resolving an immediate dock choice does not run a day of standing costs.
        // Return to the player before opening the next voyage or charging a wait.
        if (player.Exchange.DockActionComplete)
        {
          player.Exchange.DockActionComplete = false;
          _session.CaptureBridge();
          player.Exchange.PublishDockResult?.Invoke();
          player.Exchange.PublishDockResult = null;
          break;
        }
        if ((levyBefore == LevyState.Due && player is { Levy: LevyState.Paid, Attention: DecisionAttention.HardPause })
            || PlayerTrampAgent.HoldLevyClock(player, DockIdle(sim, ids, player)))
        {
          break;
        }

        // Sparse full economy hours; other hours only apply decisions + move ships.
        sim.ThroughputMode = maxSpeed && h % agentStride != 0;

        // The logistics phase prunes finished shipments immediately. Keep their
        // accrued wear across the tick so a sub-day flight cannot vanish unbilled.
        var active = sim.State.World.Shipments
          .Where(ship => !ship.IsLegacy && ship.Status == ShipmentStatus.InTransit).ToArray();
        await sim.AdvanceAsync(
          SimulationDuration.FromHours(1),
          computeFinalHash: false).ConfigureAwait(false);
        foreach (var ship in active)
        {
          if (ship.Status != ShipmentStatus.InTransit)
            DriveMaintenancePulse.ObserveShipmentWear(ids.Registry, ship);
        }
        ran++;
        player.Exchange.ObserveShipment(sim, ids, before);
        credits.ObserveAfterPulse(before);
        if (!maxSpeed || h == hours - 1)
        {
          CampaignRunner.ObserveDeliveries(sim, ids, bios, milestones, _session.Events);
        }

        if (!maxSpeed)
        {
          ids.Mesh = MeshMailboxSync.SyncHour(ids.Mesh, sim, ids, _session.CurrentSystemId);
          ids.Mesh = MeshPulse.TickHour(ids.Mesh);
        }
        else
        {
          // Keep FTL link state hour-accurate; skip drone flood / asserts.
          ids.Mesh = MeshMailboxSync.SyncHour(ids.Mesh, sim, ids, _session.CurrentSystemId);
          ids.Mesh = ids.Mesh with
          {
            HourIndex = ids.Mesh.HourIndex + 1,
            BandwidthUsedThisHour = ids.Mesh.BandwidthUsedThisHour.Clear(),
          };
        }

        if (player.LevyWait && sim.State.Clock.Date.DayIndex > player.LevyDay)
        {
          agents.CarrierPulse.Tick(ctx);
          break;
        }
      }

      if (ran == 0)
      {
        return 0;
      }

      // The bounded Core period model may update monetary positions without
      // emitting operational FirmLedger entries. Re-project the operational
      // ledger before the campaign's day-end cash operations use the bridge.
      CoreCashBridge.ReconcileAll(sim.State.World);

      var dayCtx = new CampaignPulseContext
      {
        Sim = sim,
        Ids = ids,
        Agents = agents,
        Milestones = milestones,
        Biographies = bios,
        Credits = credits,
        Player = player,
        Claims = _session.Claims,
        Events = _session.Events,
        Notices = _session.Notices,
        Drama = _dramaHost,
        Tutorial = _tutorial,
        CurrentSystemId = () => _session.CurrentSystemId,
        EvaluateLastTramp = _session.EvaluateLastTramp,
        MaxSpeedThroughput = maxSpeed,
      };
      CampaignDayPipeline.RunDayEnd(dayCtx);
      player.Exchange.PublishArrival(sim, ids);
    }
    finally
    {
      sim.ThroughputMode = priorThroughput;
    }

    return ran;
  }

  private static bool DockIdle(EconomySimulation sim, CampaignWorld.Ids ids, PlayerControlState player)
  {
    if (player.Orders.Count > 0 || player.IntentStack.Count > 0)
    {
      return false;
    }

    var world = sim.State.World;
    var firm = ids.Carrier;
    return !world.Shipments.Any(s =>
        !s.IsLegacy && s.FirmId.Equals(firm) && s.Status == ShipmentStatus.InTransit)
      && !world.PendingPlanShipments.Any(p => p.FirmId.Equals(firm))
      && !world.PendingPlanRepositions.Any(p => p.FirmId.Equals(firm));
  }
}
