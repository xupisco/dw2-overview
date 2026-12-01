using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Characters page (/api/characters): the empire's leader, governors, admirals, generals, scientists, spies,
/// ambassadors and captains (Empire.Characters), each with where they are (Character.Parent: a colony, a ship, a
/// fleet...), their skills as the game words them (BonusesKnown), their traits (only once the game shows them,
/// TraitsKnown) with the game's explanation for the role, a spy's mission, and the latest events of their life.
/// Read on the game thread and kept for 3 s.
/// </summary>
internal static class CharactersView
{
    private const int EventsShown = 12;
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
            if (cachedJson != null && (DateTime.UtcNow - cachedAt).TotalSeconds < 3)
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
        string text = result == null ? "{\"loaded\":false,\"items\":[]}" : JsonSerializer.Serialize(result, json);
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
        var rows = new List<object>();
        var parentTypes = new Dictionary<string, int>();
        foreach (var c in Copy(Safe(() => empire.Characters)))
        {
            if (c == null || !Safe(() => c.Active))
            {
                continue;
            }
            var role = c.PrimaryRole;
            var (placeName, placeType, placeId, placeKind) = Place(galaxy, Safe(() => c.Parent));
            var (destName, destType, destId, _) = Safe(() => c.TransferTimeRemaining) > 0 ? Place(galaxy, Safe(() => c.Destination)) : (null, null, null, null);
            parentTypes[placeKind ?? "none"] = parentTypes.GetValueOrDefault(placeKind ?? "none") + 1;
            bool traitsKnown = Safe(() => c.TraitsKnown);
            var mission = Safe(() => c.Mission);
            rows.Add(new
            {
                id = c.CharacterId,
                name = Safe(() => c.Name),
                role = role.ToString(),
                roleText = Safe(() => TextHelper.ResolveDescription(role, empire)),
                otherRoles = Copy(Safe(() => c.OtherRoles)).Where(r => r != role).Select(r => Safe(() => TextHelper.ResolveDescription(r, empire))).Where(t => t != null).ToList() is { Count: > 0 } others ? others : null,
                race = Safe(() => galaxy.Races.GetById(c.RaceId)?.Name),
                automated = Safe(() => c.Automated) ? true : (bool?)null,
                years = Math.Round(Math.Max(0, now - Safe(() => c.StartDate)) / (double)Constants.YearDateUnits, 1),
                place = placeName,
                placeType,
                placeId,
                placeKind,
                destination = destName,
                destinationType = destType,
                destinationId = destId,
                transferDays = destName == null ? (double?)null : Math.Round(Safe(() => c.TransferTimeRemaining) / (Constants.YearDateUnits / 365.0), 1),
                // Skills: the game's lines ("Research +15%"), and each one's type and amount for sorting.
                skills = Copy(Safe(() => c.BonusesKnown)).Where(b => b != null).Select(b => new
                {
                    text = Safe(() => TextHelper.ResolveDescription(b)),
                    type = b.Type.ToString(),
                    amount = Math.Round(b.Amount, 3),
                }).ToList(),
                traitsKnown,
                traits = traitsKnown
                    ? Copy(Safe(() => c.Traits)).Select(t => new
                    {
                        name = Safe(() => TextHelper.ResolveDescription(t)),
                        explain = Safe(() => TextHelper.ResolveDescriptionTraitExplanation(role, t)),
                    }).ToList()
                    : null,
                mission = mission == null || mission.MissionType == CharacterMissionType.Undefined ? null : new
                {
                    text = Safe(() => TextHelper.ResolveDescription(mission, false, false, true, "", galaxy)),
                    where = Safe(() => c.ResolveMissionLocationDescription(galaxy, empire, c, true, true)),
                },
                events = Copy(Safe(() => c.Events)).OrderByDescending(e => e.StarDate).Take(EventsShown).Select(e => new
                {
                    date = Safe(() => TextHelper.ResolveStarDateDescription(e.StarDate)),
                    text = Safe(() => TextHelper.ResolveDescriptionCharacterEvent(galaxy, e.Type, e.StellarObject, e.Index, e.SkillType, e.TraitType, e.Mission)),
                    major = Safe(() => CharacterEvent.IsCharacterEventMajor(e.Type)) ? true : (bool?)null,
                }).Where(e => !string.IsNullOrEmpty(e.text)).ToList(),
            });
        }
        if (!logged)
        {
            logged = true;
            Log.Info($"Characters: {rows.Count}; where: " + string.Join(", ", parentTypes.Select(kv => $"{kv.Key}={kv.Value}")));
        }
        return new { loaded = true, items = rows };
    }

    /// <summary>Where a character is: its name, how /api/goto finds it (orb, ship, fleet), and what kind of place it is.</summary>
    private static (string name, string type, int? id, string kind) Place(Galaxy galaxy, Item item)
    {
        if (item == null || item.Type == ItemType.Undefined)
        {
            return (null, null, null, null);
        }
        var obj = Safe(() => item.Resolve(galaxy));
        return obj switch
        {
            Orb o => (Safe(() => o.Name), "orb", o.OrbId, Safe(() => o.Colony) != null ? "colony" : "orb"),
            Ship s => (Safe(() => s.Name), "ship", s.ShipId, s.IsBase ? "base" : "ship"),
            Fleet f => (Safe(() => f.Name), "fleet", f.FleetId, "fleet"),
            INamed n => (Safe(() => n.Name), null, null, item.Type.ToString().ToLowerInvariant()),
            _ => (null, null, null, item.Type.ToString().ToLowerInvariant()),
        };
    }
}
