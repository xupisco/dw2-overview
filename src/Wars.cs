using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Diplomacy tab's Wars view (/api/wars): a score per war and the battle log.
///
/// The score is the game's own: each relation keeps a WarTracking of what that side did to the other in the
/// current or last war (colonies and bases captured or destroyed, military and other ships destroyed with their
/// value, troops destroyed, resources and money captured, a bonus score, and CalculateValue for the total).
/// Our relation's is what we did to them; theirs, what they did to us. Listed: everyone we are at war with, or
/// whose tracking has something, or who fought ours in a battle of the log (creatures as one entry, id -1).
/// The battles come from the log Follow keeps (finished ones) plus the ones going on.
/// </summary>
internal static class WarsView
{
    private const double DateUnitsPerDay = Constants.YearDateUnits / 365.0;
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly object gate = new();
    private static string cachedJson;
    private static DateTime cachedAt;
    private static bool logged;

    public static string Json()
    {
        lock (gate)
        {
            if (cachedJson != null && (DateTime.UtcNow - cachedAt).TotalSeconds < 2)
            {
                return cachedJson;
            }
        }
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            return galaxy == null || empire == null ? null : Build(galaxy, empire);
        }, 3000);
        string text = result == null ? "{\"loaded\":false,\"wars\":[],\"battles\":[]}" : JsonSerializer.Serialize(result, json);
        lock (gate)
        {
            cachedJson = text;
            cachedAt = DateTime.UtcNow;
        }
        return text;
    }

    private static object Build(Galaxy galaxy, Empire empire)
    {
        long now = Safe(() => galaxy.StarDate);
        var records = Follow.Records;
        var fought = records.SelectMany(r => r.Theirs?.By ?? new List<Follow.WhoRecord>()).Select(w => w.Id).ToHashSet();
        var wars = new List<object>();
        foreach (var (ours, other) in DiplomacyView.Met(galaxy, empire))
        {
            var entry = Entry(galaxy, empire, ours, other, fought.Contains(other.EmpireId));
            if (entry != null)
            {
                wars.Add(entry);
            }
        }
        if (fought.Contains(-1))
        {
            wars.Add(Creatures());
        }
        return new
        {
            loaded = true,
            weariness = Num(Safe(() => empire.WarWeariness)),
            wearinessText = Safe(() => TextHelper.ResolveDescriptionWarWeariness(empire.WarWeariness)),
            wars,
            active = Follow.Active(now),
            attacked = Attacked(galaxy, empire),
            incoming = Incoming(galaxy, empire),
            battles = records.AsEnumerable().Reverse().Take(300).Select(r => new
            {
                r.Id,
                r.System,
                r.SystemId,
                r.StarId,
                start = Safe(() => TextHelper.ResolveStarDateDescription(r.Start)),
                startDate = r.Start,
                days = Math.Round(Math.Max(0, r.End - r.Start) / DateUnitsPerDay, 1),
                r.Ours,
                r.Theirs,
            }).ToList(),
        };
    }

    /// <summary>The page's "Now": own colonies with attackers (Colony.Attackers), and by whom.</summary>
    private static List<object> Attacked(Galaxy galaxy, Empire empire)
    {
        var rows = new List<object>();
        foreach (var orb in Copy(empire.Colonies))
        {
            var attackers = Copy(Safe(() => orb.Colony?.Attackers));
            if (attackers.Count == 0)
            {
                continue;
            }
            var by = attackers.Select(a => a is Ship s ? Safe(() => s.GetEmpire()?.Name) : a is Creature c ? Safe(() => c.Name) : null)
                .Where(n => n != null).Distinct().Take(4).ToList();
            rows.Add(new
            {
                name = Safe(() => orb.Name),
                orbId = orb.OrbId,
                system = Snapshot.SystemName(galaxy, orb),
                attackers = attackers.Count,
                by,
                invaders = Copy(Safe(() => orb.Colony?.TroopsInvading)).Count is int inv && inv > 0 ? inv : (int?)null,
            });
        }
        return rows;
    }

    /// <summary>The page's "Now": enemy fleets the empire knows are coming (Empire.IncomingEnemyFleets).</summary>
    private static List<object> Incoming(Galaxy galaxy, Empire empire)
    {
        var rows = new List<object>();
        foreach (var x in Copy(Safe(() => empire.IncomingEnemyFleets)))
        {
            var fleet = x?.Fleet;
            if (fleet == null)
            {
                continue;
            }
            var owner = Safe(() => fleet.Empire.Resolve(galaxy));
            var target = x.Target;
            float str = Safe(() => fleet.StrengthCached);
            rows.Add(new
            {
                fleet = Safe(() => fleet.Name),
                empire = Safe(() => owner?.Name),
                empireId = owner == null ? (int?)null : owner.EmpireId,
                color = Safe(() => owner == null ? null : Hex(owner.PrimaryColor)),
                strength = float.IsFinite(str) ? Math.Round(str) : (double?)null,
                target = Safe(() => (target as INamed)?.Name),
                targetType = target is Ship ? "ship" : target is Orb ? "orb" : null,
                targetId = target is Ship ts ? ts.ShipId : target is Orb to ? to.OrbId : (int?)null,
                system = Safe(() => galaxy.Systems.TryGetValue(x.TargetSystemId, out var s) ? s.Name : null),
                since = Safe(() => TextHelper.ResolveStarDateDescription(x.StarDate)),
            });
        }
        return rows;
    }

    /// <summary>One war for the Follow panel (id -1: the creatures); null when there is nothing about it.</summary>
    public static object One(Galaxy galaxy, Empire empire, int id)
    {
        if (id == -1)
        {
            return Follow.Records.Any(r => r.Theirs?.By?.Any(w => w.Id == -1) == true) ? Creatures() : null;
        }
        foreach (var (ours, other) in DiplomacyView.Met(galaxy, empire))
        {
            if (other.EmpireId == id)
            {
                return Entry(galaxy, empire, ours, other, true);
            }
        }
        return null;
    }

    /// <summary>A war with one faction: the game's tracking of each side and the battles of the log; null when there is none.</summary>
    private static object Entry(Galaxy galaxy, Empire empire, EmpireRelation ours, Empire other, bool keep)
    {
        var records = Follow.Records;
        var theirs = Safe(() => ours.GetOtherRelation(galaxy));
        var us = Track(galaxy, empire, Safe(() => ours.WarTracking));
        var them = Track(galaxy, other, Safe(() => theirs?.WarTracking));
        bool atWar = Safe(() => ours.AtWar);
        if (!atWar && us == null && them == null && !keep)
        {
            return null;
        }
        long lastEnd = Safe(() => ours.LastWarEndDate);
        if (!logged && (us != null || them != null))
        {
            logged = true;
            Log.Info($"War tracking with {Safe(() => other.Name)} (at war {atWar}): us {JsonSerializer.Serialize(us, json)}; them {JsonSerializer.Serialize(them, json)}");
        }
        return new
        {
            id = (int)other.EmpireId,
            name = Safe(() => other.Name),
            color = Safe(() => Hex(other.PrimaryColor)),
            kind = Safe(() => other.IsPirate) ? "pirate" : "empire",
            atWar,
            lastWarEnd = !atWar && lastEnd > 0 ? Safe(() => TextHelper.ResolveStarDateDescription(lastEnd)) : null,
            weariness = Num(Safe(() => other.WarWeariness)),
            wearinessText = Safe(() => TextHelper.ResolveDescriptionWarWeariness(other.WarWeariness)),
            us,
            them,
            battles = Summary(records.Where(r => r.Theirs?.By?.Any(w => w.Id == other.EmpireId) == true).ToList()),
        };
    }

    private static object Creatures() => new
    {
        id = -1,
        name = (string)null,
        color = (string)null,
        kind = "creature",
        atWar = false,
        lastWarEnd = (string)null,
        weariness = (double?)null,
        wearinessText = (string)null,
        us = (object)null,
        them = (object)null,
        battles = Summary(Follow.Records.Where(r => r.Theirs?.By?.Any(w => w.Id == -1) == true).ToList()),
    };

    /// <summary>The battles against one faction, added up.</summary>
    private static object Summary(List<Follow.BattleRecord> list) => list.Count == 0 ? null : new
    {
        count = list.Count,
        last = Safe(() => TextHelper.ResolveStarDateDescription(list[^1].Start)),
        lastSystem = list[^1].System,
        oursLost = list.Sum(r => r.Ours.Lost),
        oursCraftLost = list.Sum(r => r.Ours.CraftLost),
        oursLostStrength = list.Sum(r => r.Ours.LostStrength),
        theirsLost = list.Sum(r => r.Theirs.Lost),
        theirsCraftLost = list.Sum(r => r.Theirs.CraftLost),
        theirsLostStrength = list.Sum(r => r.Theirs.LostStrength),
    };

    /// <summary>One side's WarTracking, or null when it holds nothing.</summary>
    private static object Track(Galaxy galaxy, Empire owner, WarTracking t)
    {
        if (t == null)
        {
            return null;
        }
        int colonies = Safe(() => t.ColoniesCaptured?.Count ?? 0), bases = Safe(() => t.BasesCaptured?.Count ?? 0), ships = Safe(() => t.ShipsCaptured?.Count ?? 0);
        float value = Safe(() => t.CalculateValue(galaxy, owner));
        bool any = colonies + bases + ships + t.ColoniesDestroyedCount + t.BasesDestroyedCount + t.MilitaryShipsDestroyedCount
            + t.OtherShipsDestroyedCount + t.TroopDestroyedCount > 0 || t.ResourceValueCaptured > 0 || t.MoneyCaptured > 0 || t.BonusScore != 0 || value > 0;
        if (!any)
        {
            return null;
        }
        return new
        {
            value = Num(value),
            coloniesCaptured = colonies,
            coloniesDestroyed = t.ColoniesDestroyedCount,
            basesCaptured = bases,
            basesDestroyed = t.BasesDestroyedCount,
            shipsCaptured = ships,
            militaryDestroyed = t.MilitaryShipsDestroyedCount,
            militaryValue = Num(t.MilitaryShipsDestroyedValue),
            otherDestroyed = t.OtherShipsDestroyedCount,
            otherValue = Num(t.OtherShipsDestroyedValue),
            troopsDestroyed = t.TroopDestroyedCount,
            resources = Num(t.ResourceValueCaptured),
            money = Num(t.MoneyCaptured),
            bonus = Num(t.BonusScore),
        };
    }

    private static double? Num(float value) => float.IsFinite(value) ? Math.Round(value, 1) : null;

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";
}
