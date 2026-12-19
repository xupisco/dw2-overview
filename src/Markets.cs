using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Lone Pirate's resource markets (Shadow Rising), for the resource modal (/api/markets?resource=id): the trading
/// points the game's "Contracts, Trade, Threats" panel lists for the resource, in its order, each with the numbers of
/// the game's trade window. Checked against the game (2026-12-19, /api/probe/trade): GetFactionResourcePrice(id, false)
/// is the window's Buy price (what we pay), (id, true) its Sell price (what the market pays us), the point's
/// GetResourceAmountAvailable its Cargo, and CalculateAmountWillBuy(empire, id, sell price) its Limit. Other empires
/// have no such trading: the answer then says trading = false and the page shows nothing.
/// </summary>
internal static class Markets
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Json(int resourceId)
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            if (!Safe(() => empire.IsLonePirate) || resourceId < 0 || resourceId > short.MaxValue)
            {
                return new { loaded = true, trading = false };
            }
            short id = (short)resourceId;
            var ship = Copy(Safe(() => empire.Ships)).FirstOrDefault();
            var points = Copy(Safe(() => empire.ResolveResourceTradingPoints(id, 0, 0, false, ship)));
            // The panel's Dist column is the route time with the ship's jump range (Belarion 93M, Etaknan 193M where a
            // straight line gives 130M); the list is in that order.
            float jumpRange = Safe(() => ship?.SummaryHyperDriveJumpRange ?? 0f);
            var dangerSystems = Copy(Safe(() => empire.DangerousSystems)).Select(x => Safe(() => x.SystemId)).ToHashSet();
            var dangerLocations = Copy(Safe(() => empire.DangerousLocations)).Select(x => x.LocationId).ToHashSet();
            var rows = new List<object>();
            foreach (var p in points)
            {
                float sell = Safe(() => p.GetFactionResourcePrice(id, true));
                float buy = Safe(() => p.GetFactionResourcePrice(id, false));
                string reason = null;
                bool canDock = Safe(() => StellarObject.CheckCanDockAtTarget(galaxy, empire, p, false, true, out reason));
                rows.Add(new
                {
                    kind = p is Ship ? "base" : "colony",
                    id = p is Ship s ? s.ShipId : p is Orb o ? o.OrbId : -1,
                    name = Safe(() => p.GetName()),
                    empire = Safe(() => p.GetEmpire(galaxy)?.Name),
                    system = Safe(() => p.GetSystem(galaxy)?.Name),
                    buy = Num(buy),
                    sell = Num(sell),
                    available = Num(Safe(() => p.GetResourceAmountAvailable(id))),
                    limit = Num(Safe(() => p.CalculateAmountWillBuy(empire, id, sell))),
                    distance = ship == null ? null : Num(Safe(() => PathFindingSystem.CalculateSystemPathTime(galaxy, empire, false, ship, p, jumpRange))),
                    // A base (another empire's mining station) is opened here at the place it stands by.
                    placeId = p is Ship b && Safe(() => b.Parent.Resolve(galaxy)) is Orb at ? at.OrbId : (int?)null,
                    canDock,
                    dockReason = canDock ? null : reason,
                    danger = Safe(() => dangerSystems.Contains(p.GetSystemId(galaxy)) || dangerLocations.Contains(p.LocationId)),
                });
            }
            float carried = Copy(Safe(() => ship?.GetCargo())).Where(c => Safe(() => c.ResourceId) == id).Sum(c => Safe(() => c.Amount));
            return new
            {
                loaded = true,
                trading = true,
                money = Num(Safe(() => empire.MoneyAvailable)),
                ship = ship == null ? null : new { id = ship.ShipId, name = Safe(() => ship.Name), carried = Num(carried) },
                points = rows,
            };
        }, 3000);
        return result == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(result, json);
    }

    private static double? Num(float v) => float.IsFinite(v) ? Math.Round(v, 2) : null;
}
