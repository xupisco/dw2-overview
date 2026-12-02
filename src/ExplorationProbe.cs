using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// Developer probe, GET /api/probe/exploration[?system=name]: what the game knows about how explored things are,
/// to match against its own tooltips before the page shows any of it. The game tells per place "Exploration Level: N
/// (Completely Explored)" or "Unknown items present", colours systems green / yellow in its exploration overlay, and
/// counts fully and partially explored systems. Candidates: ExplorationMap.CountExploredSystems,
/// GetLowestLevelForSystem, GetSystemAverageLevel, CheckSystemHasUnknownItems, CheckSystemHasUninvestigatedRuins,
/// and per orb CheckExplorationLevel and Orb.CheckHasUnknownItems(empire). 2026-12-02.
/// </summary>
internal static class ExplorationProbe
{
    private static readonly JsonSerializerOptions json = new() { WriteIndented = false };

    /// <summary>true / false, or the error: Safe would read a failed call as false.</summary>
    private static object Try(Func<bool> read)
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

    public static string Json(string systemQuery)
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            var map = empire.ExplorationMap;
            int full = -1, partial = -1, unexplored = -1;
            Safe(() => { map.CountExploredSystems(galaxy, empire, out full, out partial, out unexplored); return 0; });

            var known = Copy(Safe(() => empire.VisibilityMap?.GetKnownSystems(galaxy)));
            var systems = known.Select(s => new
            {
                id = s.SystemId,
                name = Safe(() => s.Name),
                lowest = (int)Safe(() => map.GetLowestLevelForSystem(s.SystemId)),
                average = (int)Safe(() => map.GetSystemAverageLevel(s.SystemId)),
                unknownItems = Safe(() => map.CheckSystemHasUnknownItems(s.SystemId)),
                ruins = Safe(() => map.CheckSystemHasUninvestigatedRuins(s.SystemId)),
            }).ToList();

            string q = (systemQuery ?? "").Trim();
            var orbs = new List<object>();
            if (q.Length > 0)
            {
                foreach (var s in known.Where(s => (Safe(() => s.Name) ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).Take(3))
                {
                    foreach (var orb in Copy(Safe(() => s.GetOrbs())))
                    {
                        byte level = Safe(() => map.CheckExplorationLevel(orb));
                        orbs.Add(new
                        {
                            system = Safe(() => s.Name),
                            id = orb.OrbId,
                            name = Safe(() => orb.Name),
                            category = orb.Category.ToString(),
                            level = (int)level,
                            unknownItems = Try(() => orb.CheckHasUnknownItems(empire)),
                            unknownAtLevel = Try(() => orb.CheckHasUnknownItems(empire, level)),
                            // Anything still hidden above the current level: the forum says items sit at random
                            // levels up to ~100 (seen 103), so "Completely Explored" would be none left.
                            hiddenAbove = Try(() => orb.CheckHiddenItemsBetweenExplorationLevels(empire, level, byte.MaxValue)),
                        });
                    }
                }
            }
            Log.Info($"Exploration probe: systems fully {full}, partially {partial}, unexplored {unexplored}; known {systems.Count}, "
                + $"with unknown items {systems.Count(s => s.unknownItems)}, with ruins {systems.Count(s => s.ruins)}; query \"{q}\": {orbs.Count} orbs.");
            return new { loaded = true, full, partial, unexplored, systems, orbs };
        }, 5000);
        return result == null ? "{\"loaded\":false,\"busy\":true}" : JsonSerializer.Serialize(result, json);
    }
}
