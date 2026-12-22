using Novolis.Economy.Logistics;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>One explainable dock offer: cargo, passenger, or mixed cabin+cargo.</summary>
internal sealed record TrampContractOffer(
  string Id,
  TrampContractKind Kind,
  string TypeBadge,
  string Title,
  string OriginSystemId,
  string DestSystemId,
  string OriginName,
  string DestName,
  decimal Payout,
  decimal Advance,
  decimal CargoMass,
  decimal CargoVolume,
  int CargoSlots,
  int PassengerSeats,
  int PassengerBunks,
  int ServiceNeed,
  long WindowHours,
  int DeadlineDay,
  int Priority,
  decimal Penalty,
  string Summary,
  string BlockReason,
  TransitProfile Profile,
  CaptainJobBoard.SpotCandidate? Spot = null)
{
  public bool IsBlocked => !string.IsNullOrEmpty(BlockReason);
  public decimal AfterCostEstimate { get; init; }
  public string CapacityLine =>
    Kind == TrampContractKind.Passenger
      ? $"Passengers {PassengerSeats} seats / {PassengerBunks} bunks · service {ServiceNeed}"
      : Kind == TrampContractKind.Mixed
        ? $"Cargo {CargoMass:0}/{CargoVolume:0} · slots {CargoSlots} · pax {PassengerSeats}/{PassengerBunks}"
        : $"Cargo mass {CargoMass:0} · volume {CargoVolume:0} · slots {CargoSlots}";
}
