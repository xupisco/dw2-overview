using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The missions the player accepted (/api/quests): a pirate faction's "Destroy pirate ship", an independent colony's
/// request... Each Quest says who took it (AssignedEmpireId); the ones under way are in Empire.Quests (Galaxy.Quests
/// keeps old expired ones too). What the game's mission tooltip shows: title, text, expiry date, rewards,
/// penalty for failing, and the forces sent. The target is a link only when the empire knows it
/// (Quest.ConsiderTargetKnown): a pirate ship last seen somewhere should not give away where it is now.
/// Read on the game thread and kept for 3 s.
/// </summary>
internal static class QuestsView
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly object gate = new();
    private static string cachedJson;
    private static DateTime cachedAt;
    private static string logged;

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
        short us = empire.EmpireId;
        var inGalaxy = Copy(Safe(() => (IEnumerable<Quest>)galaxy.Quests));
        var inEmpire = Copy(Safe(() => (IEnumerable<Quest>)empire.Quests));
        // Which list holds the accepted ones is not known from the code: say once what each has.
        string counts = $"Quests: Galaxy.Quests {inGalaxy.Count} (ours {inGalaxy.Count(q => q?.AssignedEmpireId == us)}), "
            + $"Empire.Quests {inEmpire.Count} (ours {inEmpire.Count(q => q?.AssignedEmpireId == us)})";
        if (counts != logged)
        {
            logged = counts;
            Log.Info(counts);
        }
        // In the game (2026-12-08): Empire.Quests held the 2 the player had under way; Galaxy.Quests also kept 10 of
        // ours from years before, expired and never marked completed. So the empire's list, and none expired.
        var rows = new List<object>();
        foreach (var q in inEmpire)
        {
            if (q == null || q.AssignedEmpireId != us || q.CompletionDate > 0 || (q.ExpiryDate > 0 && q.ExpiryDate < now))
            {
                continue;
            }
            bool known = Safe(() => q.ConsiderTargetKnown(galaxy, empire));
            var target = known ? Safe(() => q.ResolveStellarObject(galaxy)) : null;
            var (targetType, targetId) = target switch
            {
                Ship s => ("ship", (int?)s.ShipId),
                Orb o => ("orb", (int?)o.OrbId),
                _ => ((string)null, (int?)null),
            };
            string title = null;
            string description = Safe(() => Quest.ResolveQuestContractDescription(galaxy, empire, q, false, false, out title, 0, 0f));
            var offerEmpire = q.OfferEmpireId > 0 ? Safe(() => galaxy.Empires.GetById(q.OfferEmpireId)) : null;
            var offerColony = q.OfferIndependentColonyOrbId > 0 ? Safe(() => galaxy.Orbs.GetById(q.OfferIndependentColonyOrbId)) : null;
            rows.Add(new
            {
                id = q.QuestId,
                title = Safe(() => q.Title) is { Length: > 0 } t ? t : title,
                text = description is { Length: > 0 } ? description : Safe(() => q.Description),
                from = Safe(() => offerEmpire?.Name) ?? Safe(() => offerColony?.Name),
                fromColonyId = offerColony?.OrbId,
                accepted = q.AssignmentDate > 0 ? Safe(() => TextHelper.ResolveStarDateDescription(q.AssignmentDate)) : null,
                expires = q.ExpiryDate > 0 ? Safe(() => TextHelper.ResolveStarDateDescription(q.ExpiryDate)) : null,
                yearsLeft = q.ExpiryDate > 0 ? Math.Round((q.ExpiryDate - now) / (double)Constants.YearDateUnits, 4) : (double?)null,
                reward = Safe(() => q.ResolveRewardDescription(galaxy, empire, false)),
                penalty = Safe(() => q.ResolvePenaltyDescription(galaxy)),
                target = Safe(() => q.ResolveTargetName(galaxy)),
                targetType,
                targetId,
                ships = Copy(Safe(() => (IEnumerable<Ship>)q.AssignedShips)).Where(s => s != null).Select(s => new { id = s.ShipId, name = Safe(() => s.Name) }).ToList() is { Count: > 0 } ss ? ss : null,
                fleets = Copy(Safe(() => (IEnumerable<Fleet>)q.AssignedFleets)).Where(f => f != null).Select(f => new { id = f.FleetId, name = Safe(() => f.Name) }).ToList() is { Count: > 0 } fs ? fs : null,
                characters = Copy(Safe(() => (IEnumerable<Character>)q.AssignedCharacters)).Where(c => c != null).Select(c => new { id = c.CharacterId, name = Safe(() => c.Name) }).ToList() is { Count: > 0 } cs ? cs : null,
            });
        }
        return new { loaded = true, items = rows };
    }
}
