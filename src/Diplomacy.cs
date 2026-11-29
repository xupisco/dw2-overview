using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Diplomacy tab: the factions the player has met, as the game's diplomacy screen shows them (checked against it
/// on 2026-11-29). Empires, pirates and menaces (EmpireRelation.HaveMet, from the player's relations), and the
/// independent colonies met (relations with OtherIndependentColonyOrbId). Per faction: how they feel about us and
/// why (their relation to us, factor by factor, with the trend a year ahead), how we feel about them, treaties, the
/// strategy, their reputation and war weariness, the Empire Info numbers (colonies, population, money, research,
/// known military strength), trade and the resources they could supply, and their relations with the others we
/// have met. Runs on the game thread (Commands.OnGameThread), only when the page asks.
/// </summary>
internal static class DiplomacyView
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private static readonly object gate = new();
    private static string cachedJson;
    private static DateTime cachedAt;
    private static string loggedGame;

    /// <summary>GET /api/diplomacy (?probe=1 adds raw candidates, for development).</summary>
    public static string Json(bool probe)
    {
        if (!probe)
        {
            lock (gate)
            {
                if (cachedJson != null && (DateTime.UtcNow - cachedAt).TotalSeconds < 3)
                {
                    return cachedJson;
                }
            }
        }
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            return galaxy == null || empire == null ? null : Build(galaxy, empire, probe);
        }, 3000);
        if (result == null)
        {
            return "{\"loaded\":false,\"empires\":[]}";
        }
        string text = JsonSerializer.Serialize(result, json);
        if (!probe)
        {
            lock (gate)
            {
                cachedJson = text;
                cachedAt = DateTime.UtcNow;
            }
        }
        return text;
    }

    /// <summary>The empires (pirates and menaces too) the player has met, as relations from the player's side.</summary>
    internal static List<(EmpireRelation ours, Empire other)> Met(Galaxy galaxy, Empire empire)
    {
        var list = new List<(EmpireRelation, Empire)>();
        foreach (var rel in Copy(Safe(() => empire.Relations)))
        {
            if (!rel.HaveMet || rel.OtherEmpireId == empire.EmpireId || rel.IndependentColonyOrbId > 0 || rel.OtherIndependentColonyOrbId > 0)
            {
                continue;
            }
            var other = Safe(() => rel.GetOtherEmpire(galaxy));
            if (other == null || !Safe(() => other.Active))
            {
                continue;
            }
            list.Add((rel, other));
        }
        return list;
    }

    private static object Build(Galaxy galaxy, Empire empire, bool probe)
    {
        var sw = Stopwatch.StartNew();
        var met = Met(galaxy, empire);
        var metIds = new HashSet<int>(met.Select(m => (int)m.other.EmpireId)) { empire.EmpireId };
        var metColonies = new HashSet<int>();
        var independents = new List<object>();
        foreach (var rel in Copy(Safe(() => empire.Relations)))
        {
            if (rel.HaveMet && rel.OtherIndependentColonyOrbId > 0 && rel.IndependentColonyOrbId <= 0)
            {
                metColonies.Add(rel.OtherIndependentColonyOrbId);
                independents.Add(Independent(galaxy, empire, rel));
            }
        }
        var shortages = Shortages(galaxy, empire);
        var rows = new List<object>();
        var probes = probe ? new List<object>() : null;
        foreach (var (ours, other) in met)
        {
            var theirs = Safe(() => ours.GetOtherRelation(galaxy));
            var info = Info(galaxy, ours, other);
            var trade = Safe(() => empire.Economy);
            bool pirate = Safe(() => other.IsPirate);
            rows.Add(new
            {
                id = other.EmpireId,
                kind = pirate ? "pirate" : Safe(() => ours.IsMenace(galaxy)) ? "menace" : "empire",
                name = Safe(() => other.Name),
                color = Safe(() => Hex(other.PrimaryColor)),
                race = Safe(() => galaxy.Races.GetById(other.DominantRaceId)?.Name),
                government = Safe(() => other.GetGovernment()?.Name),
                leader = Safe(() => ours.GetResolvedLeaderTitleAndName()),
                // The game shows every race of the empire, with its total population on hover.
                races = Copy(Safe(() => other.GetColonyRaces())).Select(p => new { name = Safe(() => p.Race?.Name), population = p.Amount })
                    .Where(p => p.name != null).OrderByDescending(p => p.population).ToList(),
                firstContact = Safe(() => ours.FirstContactDate),
                // How they feel about us is their relation to us; how we feel about them, ours.
                them = View(galaxy, theirs),
                us = View(galaxy, ours),
                reputation = Reputation(other),
                warWeariness = Clean(Safe(() => other.WarWeariness)),
                warWearinessText = Safe(() => TextHelper.ResolveDescriptionWarWeariness(other.WarWeariness)),
                strategy = Safe(() => ours.Strategy.ToString()),
                strategyText = Safe(() => TextHelper.ResolveDescription(ours.Strategy)),
                strategyExplain = Safe(() => TextHelper.ResolveDescriptionDiplomaticStrategyExplanation(ours.Strategy, false, pirate, Safe(() => empire.IsPirate))),
                strategyManual = Safe(() => ours.StrategyIsManuallyControlled),
                treaties = Treaties(ours),
                atWar = Safe(() => ours.AtWar),
                subjugated = Safe(() => ours.Subjugated) ? true : (bool?)null,
                tribute = NonZero(Safe(() => ours.TributePerMonth)),
                info,
                // The game's Resource Supply: our trade income from them and theirs from us (last 5 years), the bonus level.
                tradeBonus = Clean(Safe(() => ours.TradeBonus)),
                tradeOurs = Clean(Safe(() => trade.GetTradeIncomeAllPeriods(other.EmpireId))),
                tradeTheirs = Clean(Safe(() => trade.GetTradeExpenseAllPeriods(other.EmpireId))),
                supply = Supply(galaxy, other, shortages),
                others = OtherRelations(galaxy, other, metIds, metColonies),
            });
            if (probe)
            {
                probes.Add(Probe(galaxy, empire, ours, other, shortages));
            }
        }
        long ms = sw.ElapsedMilliseconds;
        string gameKey = $"{Safe(() => galaxy.RandomSeed)}_{empire.EmpireId}";
        if (loggedGame != gameKey)
        {
            loggedGame = gameKey;
            Log.Info($"Diplomacy: {met.Count} factions and {independents.Count} independent colonies met, read in {ms} ms");
        }
        return new
        {
            loaded = true,
            ms,
            date = galaxy.StarDate,
            own = new
            {
                id = empire.EmpireId,
                name = Safe(() => empire.Name),
                color = Safe(() => Hex(empire.PrimaryColor)),
                reputation = Reputation(empire),
                warWeariness = Clean(Safe(() => empire.WarWeariness)),
                warWearinessText = Safe(() => TextHelper.ResolveDescriptionWarWeariness(empire.WarWeariness)),
                wars = Safe(() => empire.Relations.CountEmpiresAtWarWith(galaxy, true)),
                info = Info(galaxy, null, empire),
            },
            empires = rows,
            independents,
            probe = probes,
        };
    }

    /// <summary>One side of a relation: the evaluation, the game's word for it, the trend a year ahead, and the factors with their own trends.</summary>
    private static object View(Galaxy galaxy, EmpireRelation rel)
    {
        var f = Safe(() => rel?.FactorsCurrent);
        if (f == null)
        {
            return null;
        }
        float level = Safe(() => f.OverallEvaluation);
        // The game's trend: the evaluation projected a year ahead, minus now (Kurbus -7.34 -> -7.07: "+0.3"; Lyras "+2.0").
        float future = Safe(() => f.ProjectFutureEvaluation(1f));
        return new
        {
            level = Clean(level),
            text = Safe(() => TextHelper.ResolveDescriptionDiplomaticEvaluation(level)),
            trend = Clean(future - level),
            factors = Factors(Safe(() => f.GetAllAsIncidentFactors(galaxy, rel.GetThisEmpire(galaxy))), Safe(() => f.IncidentFactors)),
        };
    }

    /// <summary>
    /// The factors as the game lists them (TextHelper.ResolveDescription of the list), each with its trend over a
    /// year: an incident moves toward its target value by its decay rate a year ("distrust ... limited experience"
    /// -0.31, decay 2, target 0: "+0.3", as the game shows). The other factors are steady.
    /// </summary>
    private static List<object> Factors(EmpireIncidentFactorList list, EmpireIncidentFactorList incidents)
    {
        var rows = new List<object>();
        if (list == null)
        {
            return rows;
        }
        var trends = new Dictionary<string, float>();
        foreach (var i in Copy(incidents))
        {
            string label = Safe(() => TextHelper.ResolveDescriptionFull(i));
            if (label != null)
            {
                trends[label] = trends.GetValueOrDefault(label) + Math.Clamp(i.TargetValue - i.Amount, -Math.Abs(i.DecayRate), Math.Abs(i.DecayRate));
            }
        }
        try
        {
            var copy = list.GetRolledupByType() ?? list;
            TextHelper.ResolveDescription(copy, out string[] labels, out string[] formatted, out float[] values);
            for (int i = 0; i < (labels?.Length ?? 0); i++)
            {
                float v = values != null && i < values.Length ? values[i] : 0f;
                rows.Add(new
                {
                    label = labels[i],
                    value = Clean(v),
                    text = formatted != null && i < formatted.Length ? formatted[i] : null,
                    trend = trends.TryGetValue(labels[i], out float t) && Math.Abs(t) >= 0.05f ? Clean(t) : null,
                });
            }
        }
        catch (Exception e)
        {
            Log.Warn("Diplomacy factors: " + e.Message);
        }
        return rows;
    }

    /// <summary>An empire's reputation (the sum of Empire.Reputation, the game's word for it), its trend a year ahead and its factors.</summary>
    private static object Reputation(Empire e)
    {
        var list = Safe(() => e.Reputation);
        float total = 0f, trend = 0f;
        foreach (var i in Copy(list))
        {
            total += i.Amount;
            trend += Math.Clamp(i.TargetValue - i.Amount, -Math.Abs(i.DecayRate), Math.Abs(i.DecayRate));
        }
        return new
        {
            level = Clean(total),
            text = Safe(() => TextHelper.ResolveDescriptionReputation(total)),
            trend = Clean(trend),
            factors = Factors(list, list),
        };
    }

    /// <summary>
    /// The treaties as the game writes them (EmpireRelation.ResolveTreatyDescription: "Peace, Non Aggression Treaty"),
    /// without "Peace" (the game's panel says "(No Treaties)" then). GetTreatiesAsTypeList gave only "Hostile".
    /// </summary>
    private static List<string> Treaties(EmpireRelation rel)
    {
        string text = Safe(() => rel.ResolveTreatyDescription(false)) ?? "";
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(t => t != "Peace").ToList();
    }

    /// <summary>
    /// The game's "Relationship With Others": every faction they relate to that we have met, independent colonies
    /// included, with the treaties and how that faction feels about them (Kurbus: "Fearsome Intruders, Angry (-46)",
    /// the Intruders' relation to Kurbus); how they feel about it too, for the tooltip.
    /// </summary>
    private static List<object> OtherRelations(Galaxy galaxy, Empire other, HashSet<int> metIds, HashSet<int> metColonies)
    {
        var rows = new List<object>();
        foreach (var rel in Copy(Safe(() => other.Relations)))
        {
            if (!rel.HaveMet || rel.IndependentColonyOrbId > 0)
            {
                continue;
            }
            int colony = rel.OtherIndependentColonyOrbId;
            if (colony > 0 ? !metColonies.Contains(colony) : rel.OtherEmpireId == other.EmpireId || !metIds.Contains(rel.OtherEmpireId))
            {
                continue;
            }
            float toward = Safe(() => rel.FactorsCurrent?.OverallEvaluation ?? float.NaN);
            float back = Safe(() => rel.GetOtherRelation(galaxy)?.FactorsCurrent?.OverallEvaluation ?? float.NaN);
            rows.Add(new
            {
                id = colony > 0 ? (int?)null : rel.OtherEmpireId,
                colony = colony > 0 ? colony : (int?)null,
                name = colony > 0 ? Safe(() => galaxy.Orbs.GetById(colony)?.Name) : null,
                atWar = Safe(() => rel.AtWar) ? true : (bool?)null,
                treaties = Treaties(rel),
                back = Clean(back),
                backText = float.IsFinite(back) ? Safe(() => TextHelper.ResolveDescriptionDiplomaticEvaluation(back)) : null,
                toward = Clean(toward),
                towardText = float.IsFinite(toward) ? Safe(() => TextHelper.ResolveDescriptionDiplomaticEvaluation(toward)) : null,
            });
        }
        return rows;
    }

    /// <summary>An independent colony met: the place, its people, how it feels about us and why, treaties, our strategy.</summary>
    private static object Independent(Galaxy galaxy, Empire empire, EmpireRelation ours)
    {
        var orb = Safe(() => galaxy.Orbs.GetById(ours.OtherIndependentColonyOrbId));
        var colony = Safe(() => orb?.Colony);
        var theirs = Safe(() => ours.GetOtherRelation(galaxy));
        return new
        {
            orb = ours.OtherIndependentColonyOrbId,
            name = Safe(() => orb?.Name),
            system = Safe(() => galaxy.Systems.TryGetValue(orb.GetSystemId(galaxy), out var s) ? s.Name : null),
            races = Copy(Safe(() => colony.Population)).Select(p => new { name = Safe(() => p.Race?.Name), population = p.Amount })
                .Where(p => p.name != null).OrderByDescending(p => p.population).ToList(),
            population = Safe(() => (long?)colony?.Population?.TotalAmount),
            them = View(galaxy, theirs),
            us = View(galaxy, ours),
            treaties = Treaties(ours),
            atWar = Safe(() => ours.AtWar),
            strategy = Safe(() => ours.Strategy.ToString()),
            strategyText = Safe(() => TextHelper.ResolveDescription(ours.Strategy, true)),
            strategyExplain = Safe(() => TextHelper.ResolveDescriptionDiplomaticStrategyExplanation(ours.Strategy, true)),
            strategyManual = Safe(() => ours.StrategyIsManuallyControlled),
            firstContact = Safe(() => ours.FirstContactDate),
        };
    }

    /// <summary>
    /// The game's Empire Info row: colonies, population, money, research a year, known military strength (only the
    /// military ships the player's empire has seen; for the player's own empire, its own).
    /// Kurbus on 2026-11-29: 3, 5769M, "112K", 166, 0. Money: see the probe.
    /// </summary>
    internal static EmpireInfo Info(Galaxy galaxy, EmpireRelation ours, Empire e)
    {
        long pop = 0;
        int cols = 0;
        foreach (var orb in Copy(e.Colonies))
        {
            cols++;
            pop += Safe(() => (long?)orb.Colony?.Population?.TotalAmount) ?? 0;
        }
        return new EmpireInfo
        {
            Colonies = cols,
            Population = pop,
            Research = Clean(Safe(() => e.CalculateResearchPoints(true, true))),
            Military = ours == null ? null : Clean(Safe(() => ours.CalculateKnownMilitaryStrength(galaxy))),
        };
    }

    internal sealed class EmpireInfo
    {
        public int Colonies { get; set; }
        public long Population { get; set; }
        public double? Money { get; set; }
        public double? Research { get; set; }
        public double? Military { get; set; }
    }

    // ---- Resources they could supply ----

    /// <summary>Resources the player's empire has none of. To be checked against the game's "can supply our resource shortages".</summary>
    private static HashSet<short> Shortages(Galaxy galaxy, Empire empire)
    {
        var stock = new Dictionary<short, float>();
        foreach (var q in Copy(Safe(() => empire.CalculateTotalCargoLevels(empire.EmpireId))))
        {
            stock[q.ResourceId] = stock.GetValueOrDefault(q.ResourceId) + q.Amount;
        }
        var set = new HashSet<short>();
        foreach (var r in Copy(Safe(() => galaxy.Resources)))
        {
            if (stock.GetValueOrDefault(r.ResourceId) < 1f && (Safe(() => r.IsConstruction) || Safe(() => r.IsLuxury) || Safe(() => r.IsFuel)))
            {
                set.Add(r.ResourceId);
            }
        }
        return set;
    }

    private static List<object> Supply(Galaxy galaxy, Empire other, HashSet<short> shortages)
    {
        var rows = new List<object>();
        var known = new HashSet<short>(Copy(Safe(() => other.ResourcesKnown)).Where(q => q.Amount > 0).Select(q => q.ResourceId));
        foreach (var r in Copy(Safe(() => galaxy.Resources)))
        {
            if (shortages.Contains(r.ResourceId) && known.Contains(r.ResourceId))
            {
                rows.Add(new { id = r.ResourceId, name = Safe(() => r.Name), category = Safe(() => r.IsConstruction) ? "construction" : Safe(() => r.IsFuel) ? "fuel" : "luxury" });
            }
        }
        return rows;
    }

    // ---- Probe ----

    private static object Probe(Galaxy galaxy, Empire empire, EmpireRelation ours, Empire other, HashSet<short> shortages)
    {
        float income = 0;
        Safe(() => other.CalculateCashflowActual(1f, true, out _, out _, out _, out _, out _, out _, out _, out income));
        var names = Copy(Safe(() => galaxy.Resources)).ToDictionary(r => r.ResourceId, r => Safe(() => r.Name));
        string Names(IEnumerable<short> ids) => string.Join(", ", ids.Where(shortages.Contains).Select(id => names.GetValueOrDefault(id)).OrderBy(n => n));
        return new
        {
            id = other.EmpireId,
            name = Safe(() => other.Name),
            money = new
            {
                money = Clean(Safe(() => other.Economy.Money)),
                privateMoney = Clean(Safe(() => other.Economy.PrivateMoney)),
                available = Clean(Safe(() => other.MoneyAvailable)),
                cashflow = Clean(Safe(() => other.CalculateCashflowActual(1f, true))),
                cashflowIncome = Clean(income),
                incomeState = Clean(Safe(() => other.CalculateAnnualIncomeState(1f, true))),
                incomePrivate = Clean(Safe(() => other.CalculateAnnualIncomePrivate(1f, true))),
                forDiplomacy = Clean(Safe(() => other.MoneyAvailableForDiplomacy)),
            },
            supplyKnown = Names(Copy(Safe(() => other.ResourcesKnown)).Where(q => q.Amount > 0).Select(q => q.ResourceId)),
            supplyKnownAll = Names(Copy(Safe(() => other.ResourcesKnown)).Select(q => q.ResourceId)),
            supplyCargo = Names(Copy(Safe(() => other.CalculateTotalCargoLevels(other.EmpireId))).Where(q => q.Amount > 0).Select(q => q.ResourceId)),
            shortages = Names(shortages),
            criticalShortages = string.Join(", ", Copy(Safe(() => empire.DetermineCriticalResourceShortages())).Select(q => names.GetValueOrDefault(q.ResourceId))),
            tradeable = Safe(() => TextHelper.ResolveDescription(galaxy, ours.ResolveTradeableItems(galaxy, other, null, empire, null, ours.GetOtherRelation(galaxy), false), " / ", " | ", true)),
            menace = Safe(() => ours.IsMenace(galaxy)),
        };
    }

    private static double? NonZero(float value) => Math.Abs(value) > 0.001f ? Clean(value) : null;

    private static double? Clean(float value) => float.IsFinite(value) ? Math.Round(value, 2) : null;

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";
}
