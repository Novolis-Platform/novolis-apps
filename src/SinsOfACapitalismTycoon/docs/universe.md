# Universe

## Catalog

Sins uses the generated HYG v4.1 `CatalogPacks.HygFull150pc` records that
Stellar Cartography loads. `SinsCatalog` selects the local neighborhood and a
connected path to Capella. Positions are Sol-centered Galactic light-years
derived from equatorial J2000 axes. Existing action keys such as
`alpha-centauri` refer to stations; the Alpha Centauri market is attached to
the catalog's Rigil Kentaurus record. Refresh the pack in Astro (`tools/pregen-catalog.cs`).

## Hop graph

- Max range: **12 ly**
- Cost model: Astro `RangeBandCostModel` prototype-compatible
- Connected systems become Economy **transport hubs**; undirected edges become bidirectional
  **corridors** (Calypso transit schedule, toll/ly, max cargo)

Isolated Sol is forced onto the hub set if the graph would leave it out.

## Roles (potential-gated)

Assigned after profiles: Capital (Sol), Inhabited, Industrial, Mining, Transit, Waypoint —
with caps similar to the dogfood baseline (e.g. Mining ≤10, Industrial ≤5, Transit ≤20). Roles drive
facility placement and agent homes, not pretty labels alone.

## Economy geography

Each hub binds to:

- Inventory locations (storage / retail as seeded)
- Optional Core region mapping via bridge (`HubRegions`)
- Cohorts and habitats where inhabited

The Calypso continuity baseline is **3 hours/ly at design cruise**, plus
**6 hours per intermediate flythrough** and **4 hours per endpoint**. The
whole-hour transport scheduler and commercial profiles are separate from the
unrounded baseline; berth delays, fuel, tolls, drive wear and financing remain
operating effects.
Calypso jump brief for flavor: **ten ly routine, twelve hurts** — see
[commerce-stack.md](commerce-stack.md) and [ship-law-and-transit.md](ship-law-and-transit.md).
Station *tiers* (Duckville → Tortuga) overlay roles without renaming stars —
[places-and-stations.md](places-and-stations.md).
