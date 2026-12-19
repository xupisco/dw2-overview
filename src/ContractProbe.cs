using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// Developer probe, GET /api/probe/contracts: the game's contracts (Quest), to match against its Contracts panel
/// (available and accepted) before the page shows any. Two lists: Galaxy.Quests (offered in the galaxy, maybe
/// available) and Empire.Quests (the player's, maybe accepted). Per contract, what may tell them apart and what a
/// row would show: dates (generation, assignment, expiry, completion), offerer, assigned empire, bids, reward and
/// penalty texts, the target, a trading resource, ships and fleets assigned. 2026-12-19.
/// </summary>
internal static class ContractProbe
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

    public static string Json()
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            long now = Safe(() => galaxy.StarDate);
            object Row(Quest q)
            {
                string title = null;
                var target = Safe(() => q.ResolveStellarObject(galaxy));
                var trade = Safe(() => q.ResolveTradingContractResource(galaxy, q.RelatedItem));
                return new
                {
                    id = q.QuestId,
                    title = Safe(() => q.Title),
                    trigger = Safe(() => q.GameEvent?.TriggerType.ToString()),
                    eventName = Safe(() => q.GameEvent?.Name),
                    specialCode = Safe(() => q.SpecialCode),
                    generated = Safe(() => q.GenerationDate),
                    assignedAt = Safe(() => q.AssignmentDate),
                    expiry = Safe(() => q.ExpiryDate),
                    expiryYears = Safe(() => q.ExpiryYears),
                    expiryText = Try(() => TextHelper.ResolveStarDateDescription(q.ExpiryDate)),
                    completed = Safe(() => q.CompletionDate),
                    hasBeenAssigned = Try(() => q.HasBeenAssigned()),
                    assignedEmpireId = Safe(() => q.AssignedEmpireId),
                    assignedEmpire = Safe(() => galaxy.Empires.GetById(q.AssignedEmpireId)?.Name),
                    offerEmpireId = Safe(() => q.OfferEmpireId),
                    offerEmpire = Safe(() => galaxy.Empires.GetById(q.OfferEmpireId)?.Name),
                    offerColonyId = Safe(() => q.OfferIndependentColonyOrbId),
                    offerColony = Safe(() => galaxy.Orbs.GetById(q.OfferIndependentColonyOrbId)?.Name),
                    canBid = Try(() => q.CanBidOnContract()),
                    lastBidEmpireId = Safe(() => q.LastBidEmpireId),
                    lastBidAmount = Safe(() => q.LastBidAmount),
                    lastBidDate = Safe(() => q.LastBidDate),
                    moneyReward = Try(() => q.GetMoneyReward(false)),
                    moneyRewardOnly = Try(() => q.GetMoneyReward(true)),
                    reward = Try(() => q.ResolveRewardDescription(galaxy, empire)),
                    penalty = Try(() => q.ResolvePenaltyDescription(galaxy)),
                    warning = Try(() => q.ResolveTaskWarningText(galaxy, empire)),
                    contractText = Try(() => Quest.ResolveQuestContractDescription(galaxy, empire, q, true, true, out title, 0, 0f)),
                    contractTitle = title,
                    targetName = Try(() => q.ResolveTargetName(galaxy)),
                    targetEmpire = Safe(() => q.ResolveTargetEmpire(galaxy)?.Name),
                    targetKind = target?.GetType().Name,
                    targetId = target is Ship ts ? ts.ShipId : target is Orb to ? to.OrbId : (int?)null,
                    targetKnown = Try(() => q.ConsiderTargetKnown(galaxy, empire)),
                    relatedItemType = Safe(() => q.RelatedItem.Type.ToString()),
                    relatedItemId = Safe(() => q.RelatedItem.Id),
                    tradeResourceId = trade == null ? (short?)null : Safe(() => trade.ResourceId),
                    tradeResource = trade == null ? null : Safe(() => trade.Resource?.Name),
                    tradeAmount = trade == null ? (float?)null : Safe(() => trade.Amount),
                    ships = Copy(Safe(() => q.AssignedShips)).Select(s => Safe(() => s.Name)).ToList(),
                    fleets = Copy(Safe(() => q.AssignedFleets)).Select(f => Safe(() => f.Name)).ToList(),
                    characters = Copy(Safe(() => q.AssignedCharacters)).Select(c => Safe(() => c.Name)).ToList(),
                    description = Safe(() => q.Description) is string d && d.Length > 300 ? d[..300] + "…" : Safe(() => q.Description),
                };
            }
            var galaxyQuests = Copy(Safe(() => galaxy.Quests));
            var empireQuests = Copy(Safe(() => empire.Quests));
            var knownOfferer = Copy(Safe(() => galaxy.Quests?.GetOffererKnown(galaxy, empire))).Select(q => q.QuestId).ToHashSet();
            return new
            {
                loaded = true,
                now,
                nowText = Try(() => TextHelper.ResolveStarDateDescription(now)),
                lonePirate = Safe(() => empire.IsLonePirate),
                empireId = Safe(() => empire.EmpireId),
                galaxyCount = galaxyQuests.Count,
                empireCount = empireQuests.Count,
                offererKnown = Copy(Safe(() => galaxy.Quests?.GetOffererKnown(galaxy, empire))).Select(q => q.QuestId).ToList(),
                targetKnown = Copy(Safe(() => galaxy.Quests?.GetTargetKnown(galaxy, empire))).Select(q => q.QuestId).ToList(),
                // The game's panel (2026-12-19): "Contratos Disponíveis 136" in its summary, 26 in its default list (the
                // offerer known, the target known?). Counts per candidate rule, then every contract in short.
                unassigned = galaxyQuests.Count(q => q.AssignedEmpireId < 0),
                unassignedOffererKnown = galaxyQuests.Count(q => q.AssignedEmpireId < 0 && knownOfferer.Contains(q.QuestId)),
                unassignedBothKnown = galaxyQuests.Count(q => q.AssignedEmpireId < 0 && knownOfferer.Contains(q.QuestId) && Safe(() => q.ConsiderTargetKnown(galaxy, empire))),
                all = galaxyQuests.Select(q => new
                {
                    id = q.QuestId,
                    text = Safe(() => Quest.ResolveQuestContractDescription(galaxy, empire, q, false, true, out _, 0, 0f)),
                    from = Safe(() => galaxy.Orbs.GetById(q.OfferIndependentColonyOrbId)?.Name) ?? Safe(() => galaxy.Empires.GetById(q.OfferEmpireId)?.Name),
                    assigned = (int)Safe(() => q.AssignedEmpireId),
                    targetKnown = Safe(() => q.ConsiderTargetKnown(galaxy, empire)),
                }).ToList(),
                galaxy = galaxyQuests.Take(40).Select(Row).ToList(),
                empire = empireQuests.Take(40).Select(Row).ToList(),
            };
        }, 5000);
        return result == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(result, json);
    }
}
