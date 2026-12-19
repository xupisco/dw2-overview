using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// Developer probe, GET /api/probe/trade[?resource=id][&amp;filter=n][&amp;sort=n]: the Lone Pirate's resource trading
/// (Shadow Rising), to match against the game's own windows before the page shows any of it. The game lists trading
/// points in "Contracts, Trade, Threats" (ResourceTradingPointsPanel, Empire.ResolveResourceTradingPoints) and, docked
/// or from the $ button, a market's table: Cargo, Buy Price, Sell Price, Limit (ResourceTradeDialog). Candidates per
/// point: StellarObject.GetFactionResourcePrice(id, isBuyPrice), GetResourceAmountAvailable(id[, stock]),
/// GetStockLevel(id), CalculateAmountWillBuy(empire, id, price). 2026-12-19.
/// </summary>
internal static class TradeProbe
{
    private static readonly JsonSerializerOptions json = new() { WriteIndented = false };

    /// <summary>The value, or the error: Safe would read a failed call as 0.</summary>
    private static object Try<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception e)
        {
            return "error: " + e.GetType().Name + ": " + e.Message;
        }
    }

    public static string Json(string resourceQuery, string filterQuery, string sortQuery)
    {
        short resourceId = short.TryParse(resourceQuery, out short r) ? r : (short)-1;
        int filter = int.TryParse(filterQuery, out int f) ? f : 0;
        int sort = int.TryParse(sortQuery, out int so) ? so : 0;
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            var ship = Copy(Safe(() => empire.Ships)).FirstOrDefault();
            var resources = Copy(Safe(() => galaxy.Resources));
            string ResName(short id) => Safe(() => resources.FirstOrDefault(x => x.ResourceId == id)?.Name) ?? id.ToString();

            var shipCargo = Copy(Safe(() => ship?.GetCargo()))
                .Select(c => new { id = (int)Safe(() => c.ResourceId), name = ResName(Safe(() => c.ResourceId)), amount = Safe(() => c.Amount) })
                .ToList();

            // The points the game's panel lists, for this resource (or -1, "All Resources").
            var listed = Try(() => empire.ResolveResourceTradingPoints(resourceId, filter, sort, false, ship));
            var points = listed is StellarObjectList list ? Copy(list) : new List<StellarObject>();

            // Resources to read per point: the one asked, else what the ship carries and three of the galaxy's.
            var ids = resourceId >= 0 ? new List<short> { resourceId }
                : shipCargo.Select(c => (short)c.id).Concat(resources.Take(3).Select(x => x.ResourceId)).Distinct().ToList();

            // The panel's Dist column ("93M", "193M" for Etaknan, 130M in a straight line), its danger mark and whether
            // we can dock: candidates, each read on its own.
            float jumpRange = Safe(() => ship?.SummaryHyperDriveJumpRange ?? 0f);
            var dangerSystems = Copy(Safe(() => empire.DangerousSystems)).Select(x => Safe(() => x.SystemId)).ToHashSet();
            var dangerLocations = Copy(Safe(() => empire.DangerousLocations)).Select(x => x.LocationId).ToHashSet();
            var rows = points.Take(25).Select(p =>
            {
                float dx = ship == null ? 0 : p.GalaxyX - ship.GalaxyX, dy = ship == null ? 0 : p.GalaxyY - ship.GalaxyY;
                string reason = null;
                var canDock = Try(() => StellarObject.CheckCanDockAtTarget(galaxy, empire, p, false, true, out reason));
                return new
                {
                    straight = ship == null ? null : Try(() => Calculations.CalculateDistance(ship, p)),
                    scaled = ship == null ? null : Try(() => Calculations.CalculateDistanceScaled(ship.GalaxyX, ship.GalaxyY, p.GalaxyX, p.GalaxyY)),
                    pathTime = ship == null ? null : Try(() => PathFindingSystem.CalculateSystemPathTime(galaxy, empire, false, ship, p, jumpRange)),
                    pathTimeSafe = ship == null ? null : Try(() => PathFindingSystem.CalculateSystemPathTime(galaxy, empire, true, ship, p, jumpRange)),
                    jumpRange,
                    dangerSystem = Safe(() => dangerSystems.Contains(p.GetSystemId(galaxy))),
                    dangerLocation = Safe(() => dangerLocations.Contains(p.LocationId)),
                    canDock,
                    dockReason = reason,
                    id = p is Ship ps ? ps.ShipId : p is Orb po ? po.OrbId : -1,
                    type = Safe(() => p.ItemType).ToString(),
                    clr = p.GetType().Name,
                    name = Safe(() => p.GetName()),
                    empireId = (int)Safe(() => p.GetEmpireId()),
                    empire = Safe(() => p.GetEmpire(galaxy)?.Name),
                    distance = Math.Sqrt(dx * (double)dx + dy * (double)dy),
                    resources = ids.Select(id =>
                    {
                        var buy = Try(() => p.GetFactionResourcePrice(id, true));
                        var sell = Try(() => p.GetFactionResourcePrice(id, false));
                        return new
                        {
                            id = (int)id,
                            name = ResName(id),
                            priceBuy = buy,
                            priceSell = sell,
                            available = Try(() => p.GetResourceAmountAvailable(id)),
                            availableWithStock = Try(() => p.GetResourceAmountAvailable(id, true)),
                            smuggling = Try(() => p.GetResourceAmountSmuggling(id)),
                            stockLevel = Try(() => p.GetStockLevel(id)),
                            willBuyAtBuy = buy is float b ? Try(() => p.CalculateAmountWillBuy(empire, id, b)) : null,
                            willBuyAtSell = sell is float s ? Try(() => p.CalculateAmountWillBuy(empire, id, s)) : null,
                        };
                    }).ToList(),
                };
            }).ToList();

            return new
            {
                loaded = true,
                lonePirate = Safe(() => empire.IsLonePirate),
                money = Safe(() => empire.MoneyAvailable),
                ship = ship == null ? null : new { id = ship.ShipId, name = Safe(() => ship.Name), cargo = shipCargo },
                resource = resourceId,
                filter,
                sort,
                listed = listed is StellarObjectList ? null : listed,
                count = points.Count,
                points = rows,
            };
        }, 5000);
        return result == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(result, json);
    }
}
