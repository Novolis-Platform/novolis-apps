using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Seed-deterministic onboarding beats + soft-fail when grounded ≥7 days.</summary>
internal sealed class PlayerTutorialHost
{
  private readonly CampaignWorld.Ids _ids;
  private readonly MilestoneLog _milestones;
  private readonly PlayerControlState _player;
  private readonly HashSet<int> _beats = [];

  public PlayerTutorialHost(
    CampaignWorld.Ids ids,
    MilestoneLog milestones,
    PlayerControlState player)
  {
    _ids = ids;
    _milestones = milestones;
    _player = player;
  }

  public void TickDayEnd(EconomySimulation sim)
  {
    if (!_player.Enabled)
    {
      return;
    }

    var day = sim.State.Clock.Date.DayIndex;
    var firm = _ids.Carrier;

    MeshBoardUnlock.Sync(_player, _milestones);

    // After the first 24h pulse, clock is typically day 1 — fire opening beat once.
    if (day <= 1 && _beats.Add(0))
    {
      _milestones.Add(day, "tutorial",
        $"{CampaignWorld.PlayerMasterLabel} registered — Marsh check / CCA registry ({CampaignWorld.PlayerFlavorId})");
    }

    if (day is >= 2 and <= 3 && _beats.Add(2))
    {
      _milestones.Add(day, "tutorial",
        "Berth bets: take a local Ore load, or fly toward a paying rumor — Industrial/Mining under 8 ly");
    }

    if (_player.Manifest.Used >= 1m && _beats.Add(10))
    {
      _milestones.Add(day, "tutorial", "Hold staged — Depart when ready to sail");
    }

    if (_player.MeshBoardUnlocked && _beats.Add(20))
    {
      _milestones.Add(day, "tutorial",
        "Payday — Mesh digests unlocked (Filter: Mesh / Dock)");
    }

    if (!_ids.Registry.CanOperate(firm))
    {
      _player.SoftFailGroundedDays++;
    }
    else
    {
      _player.SoftFailGroundedDays = 0;
      // Recovered operable — clear sticky soft-fail for human and autopilot alike.
      if (_player.SoftFailRaised)
      {
        _player.SoftFailRaised = false;
        _milestones.Add(day, "soft-fail-clear",
          $"{CampaignWorld.PlayerHullName} standing open again — operable");
      }
    }

    // Near-miss: 5–6d grounded before SoftFail fires at 7.
    if (_player.SoftFailGroundedDays is 5 or 6 && _beats.Add(50 + _player.SoftFailGroundedDays))
    {
      var left = 7 - _player.SoftFailGroundedDays;
      _milestones.Add(day, "soft-fail-warn",
        $"{CampaignWorld.PlayerHullName} grounded {_player.SoftFailGroundedDays}d — {left}d to SoftFail · settle premium / overhaul");
    }

    if (_player.SoftFailGroundedDays >= 7 && !_player.SoftFailRaised)
    {
      _player.SoftFailRaised = true;
      _milestones.Add(day, "soft-fail",
        $"{CampaignWorld.PlayerHullName} grounded {_player.SoftFailGroundedDays}d — registry hold / cash death risk");
    }
  }

  /// <summary>Call when captain accepts a local spot (optional beat).</summary>
  public void NoteLocalAccept(int day)
  {
    if (!_player.Enabled || !_beats.Add(11))
    {
      return;
    }

    _milestones.Add(day, "tutorial", "First local accept — stage the hold, then Depart");
  }
}
