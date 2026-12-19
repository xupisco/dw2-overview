using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Relations › Contracts page (/api/contracts): the game's contracts (Quest), as its "Contracts, Trade, Threats"
/// panel lists them. Accepted: Empire.Quests. Available: the galaxy's (Galaxy.Quests) that no empire took, offered by
/// someone we know (QuestList.GetOffererKnown); the game's default list also leaves out those whose target we do not
/// know (ConsiderTargetKnown), so each says targetKnown and the page shows those (to confirm: FINDINGS, Contratos).
/// Texts are the game's: the panel's line (ResolveQuestContractDescription), reward and penalty with its markup.
/// </summary>
internal static class Contracts
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly object gate = new();
    private static string cachedJson;
    private static DateTime cachedAt;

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
        }, 4000);
        string text = result == null ? "{\"loaded\":false,\"accepted\":[],\"available\":[]}" : JsonSerializer.Serialize(result, json);
        lock (gate)
        {
            cachedJson = text;
            cachedAt = DateTime.UtcNow;
        }
        return text;
    }

    private static object Build(Galaxy galaxy, Empire empire)
    {
        var all = Copy(Safe(() => galaxy.Quests));
        var known = Copy(Safe(() => galaxy.Quests?.GetOffererKnown(galaxy, empire))).Select(q => q.QuestId).ToHashSet();
        long now = Safe(() => galaxy.StarDate);
        short us = empire.EmpireId;
        // The Lone Pirate's ship: distances to targets are its route, as the game's trade panel gives them.
        var ship = Safe(() => empire.IsLonePirate) ? Copy(Safe(() => empire.Ships)).FirstOrDefault() : null;
        var from = ship == null ? null : new From(ship, Safe(() => ship.SummaryHyperDriveJumpRange));
        // As /api/quests: the empire's own list, ours, neither completed nor expired (old ones stay in the lists).
        var accepted = Copy(Safe(() => empire.Quests))
            .Where(q => q.AssignedEmpireId == us && q.CompletionDate <= 0 && !(q.ExpiryDate > 0 && q.ExpiryDate < now))
            .Select(q => Row(galaxy, empire, q, now, from)).ToList();
        var available = all.Where(q => Safe(() => q.AssignedEmpireId) < 0 && known.Contains(q.QuestId))
            .Select(q => Row(galaxy, empire, q, now, from)).ToList();
        return new
        {
            loaded = true,
            // The panel's summary ("Contratos Disponíveis 136"): every contract no empire took.
            openInGalaxy = all.Count(q => Safe(() => q.AssignedEmpireId) < 0),
            accepted,
            available,
        };
    }

    private sealed record From(Ship Ship, float JumpRange);

    private static object Row(Galaxy galaxy, Empire empire, Quest q, long now, From from)
    {
        // The target is a link only when the empire knows it: a pirate ship last seen somewhere should not give away
        // where it is now (as /api/quests).
        bool targetKnown = Safe(() => q.ConsiderTargetKnown(galaxy, empire));
        string title = null;
        string line = Safe(() => Quest.ResolveQuestContractDescription(galaxy, empire, q, false, false, out title, 0, 0f));
        var target = Safe(() => q.ResolveStellarObject(galaxy));
        var trade = Safe(() => q.ResolveTradingContractResource(galaxy, q.RelatedItem));
        var colony = Safe(() => q.OfferIndependentColonyOrbId) > 0 ? Safe(() => galaxy.Orbs.GetById(q.OfferIndependentColonyOrbId)) : null;
        var offerer = Safe(() => galaxy.Empires.GetById(q.OfferEmpireId));
        long expiry = Safe(() => q.ExpiryDate);
        return new
        {
            id = q.QuestId,
            type = Safe(() => q.GameEvent?.TriggerType.ToString()),
            title,
            text = string.IsNullOrWhiteSpace(line) ? Safe(() => q.Description) : line,
            money = Num(Safe(() => q.GetMoneyReward(false))),
            // Who offers it: an independent colony (a place), else an empire (a pirate faction, a shadowport...)
            from = colony != null
                ? new Link("orb", colony.OrbId, Safe(() => colony.Name))
                : offerer != null ? new Link("empire", offerer.EmpireId, Safe(() => offerer.Name)) : null,
            target = target == null ? null : !targetKnown ? new Link(null, -1, Safe(() => q.ResolveTargetName(galaxy))) : new Link(
                target is Orb ? "orb" : target is Ship ? "ship" : target is Creature ? "creature" : target.GetType().Name.ToLowerInvariant(),
                target is Orb o ? o.OrbId : target is Ship s ? s.ShipId : target is Creature c ? c.CreatureId : -1,
                Safe(() => q.ResolveTargetName(galaxy)) ?? Safe(() => target.GetName())),
            targetKnown,
            // The game's detail line ("Destroy Ardilus, last seen at Pulmanar 6") and its warning ("We have no military
            // ships or fleets strong enough to attack this target")
            detail = Safe(() => q.Description),
            // When it was offered: the game's "Offer expires" looks like two years after (Ardilus: 2754.01.05, 2756.01.05), to confirm
            offered = Safe(() => q.GenerationDate) > 0 ? Safe(() => TextHelper.ResolveStarDateDescription(q.GenerationDate)) : null,
            warning = Safe(() => q.ResolveTaskWarningText(galaxy, empire)) is { Length: > 0 } w ? w : null,
            bids = Safe(() => q.CanBidOnContract()) ? true : (bool?)null,
            lastBid = Safe(() => q.LastBidAmount) > 0 ? Num(Safe(() => q.LastBidAmount)) : null,
            // Offered by us (the game's "Your offers" filter)
            ours = Safe(() => q.OfferEmpireId) == empire.EmpireId ? true : (bool?)null,
            distance = from == null || target == null || !targetKnown ? null : Num(Safe(() => PathFindingSystem.CalculateSystemPathTime(galaxy, empire, false, from.Ship, target, from.JumpRange))),
            resource = trade == null ? null : new { id = (int)Safe(() => trade.ResourceId), name = Safe(() => trade.Resource?.Name), amount = Num(Safe(() => trade.Amount)) },
            expiry = expiry > 0 ? Safe(() => TextHelper.ResolveStarDateDescription(expiry)) : null,
            yearsLeft = expiry > 0 ? Math.Round((expiry - now) / (double)Constants.YearDateUnits, 4) : (double?)null,
            // Before it is taken: how long one has to do it once accepted.
            years = expiry > 0 ? (float?)null : Safe(() => q.ExpiryYears),
            reward = Safe(() => q.ResolveRewardDescription(galaxy, empire)),
            penalty = Safe(() => q.ResolvePenaltyDescription(galaxy)),
            ships = Copy(Safe(() => q.AssignedShips)).Select(x => new Link("ship", x.ShipId, Safe(() => x.Name))).ToList(),
        };
    }

    private sealed record Link(string Kind, int Id, string Name);

    private static double? Num(float v) => float.IsFinite(v) ? Math.Round(v, 2) : null;
    private static double? Num(double v) => double.IsFinite(v) ? Math.Round(v, 2) : null;
}
