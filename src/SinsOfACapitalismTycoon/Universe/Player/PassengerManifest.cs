namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// First-class passenger bookings. Bunks share <see cref="CampaignWorld.HullCargoCapacity"/>
/// because <c>VehicleClass</c> has no passenger seat field yet (canonical gap).
/// </summary>
internal sealed class PassengerManifest
{
  private readonly List<Booking> _bookings = [];

  public sealed record Booking(
    string Id,
    string DisplayName,
    string OriginSystemId,
    string DestSystemId,
    decimal Fare,
    string Class,
    int Seats,
    int Bunks,
    int ServiceNeed,
    int DeadlineDay,
    int Priority,
    decimal Compensation,
    bool Boarded);

  public IReadOnlyList<Booking> Bookings => _bookings;

  public int BunksUsed => _bookings.Sum(b => b.Bunks);

  public int SeatsUsed => _bookings.Sum(b => b.Seats);

  public int ServiceNeed => _bookings.Sum(b => b.ServiceNeed);

  public int FreeBunks => Math.Max(0, (int)TrampContractBoard.CabinBunkCapacity - BunksUsed);

  public void Clear() => _bookings.Clear();

  public bool TryBook(TrampContractOffer offer, int day, out string fail)
  {
    fail = "";
    if (offer.Kind == TrampContractKind.Cargo)
    {
      fail = "not-passenger";
      return false;
    }

    if (offer.PassengerBunks > FreeBunks)
    {
      fail = "no-bunks";
      return false;
    }

    var name = offer.Kind == TrampContractKind.Mixed
      ? $"Group + cargo · {offer.DestName}"
      : offer.TypeBadge.Contains("Priority", StringComparison.OrdinalIgnoreCase)
        ? $"Priority party → {offer.DestName}"
        : $"Passenger group → {offer.DestName}";

    _bookings.Add(new Booking(
      offer.Id,
      name,
      offer.OriginSystemId,
      offer.DestSystemId,
      offer.Payout,
      offer.TypeBadge,
      offer.PassengerSeats,
      offer.PassengerBunks,
      offer.ServiceNeed,
      offer.DeadlineDay,
      offer.Priority,
      offer.Penalty,
      Boarded: true));
    return true;
  }

  public IReadOnlyList<Booking> DisembarkAt(string systemId, int day, out decimal farePaid, out decimal compensation, out int reputationHits)
  {
    farePaid = 0m;
    compensation = 0m;
    reputationHits = 0;
    var leaving = _bookings
      .Where(b => b.DestSystemId.Equals(systemId, StringComparison.OrdinalIgnoreCase))
      .ToList();
    foreach (var booking in leaving)
    {
      _bookings.Remove(booking);
      if (day <= booking.DeadlineDay)
        farePaid += booking.Fare;
      else
      {
        compensation += booking.Compensation;
        reputationHits++;
      }
    }

    return leaving;
  }
}
