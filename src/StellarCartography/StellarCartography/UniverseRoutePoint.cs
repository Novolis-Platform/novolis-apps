namespace StellarCartography;

internal sealed record RoutePointOption(string Id, string Name)
{
    public override string ToString() => Name + " · " + Id;
}
