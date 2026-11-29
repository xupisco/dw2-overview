using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Diplomacy tab: every empire the player has met, as the game's diplomacy screen shows it. How they feel about
/// us and why (the factors of their relation to us), how we feel about them, treaties, the strategy chosen, war
/// weariness, trade with them, what the empire knows of their colonies and strength, and their treaties with the
/// other empires we have met. Only empires with EmpireRelation.HaveMet; numbers through the game's "known" reads.
/// Runs on the game thread (Commands.OnGameThread), only when the page asks.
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
    private static string probedGame;

    /// <summary>GET /api/diplomacy (?probe=1 adds the raw candidates the game exposes, for development).</summary>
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

    /// <summary>The empires the player has met, as relations from the player's side (pirates and independents included, menaces too).</summary>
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
        var rows = new List<object>();
        var probes = probe ? new List<object>() : null;
        foreach (var (ours, other) in met)
        {
            var theirs = Safe(() => ours.GetOtherRelation(galaxy));
            var known = KnownNumbers(galaxy, empire, ours, other);
            var trade = Safe(() => empire.Economy);
            rows.Add(new
            {
                id = other.EmpireId,
                name = Safe(() => other.Name),
                color = Safe(() => Hex(other.PrimaryColor)),
                pirate = Safe(() => other.IsPirate) ? true : (bool?)null,
                race = Safe(() => galaxy.Races.GetById(other.DominantRaceId)?.Name),
                government = Safe(() => other.GetGovernment()?.Name),
                leader = Safe(() => ours.GetResolvedLeaderTitleAndName()),
                // The game's panel shows every race of the empire, with its total population on hover.
                races = Copy(Safe(() => other.GetColonyRaces())).Select(p => new { name = Safe(() => p.Race?.Name), population = p.Amount })
                    .Where(p => p.name != null).OrderByDescending(p => p.population).ToList(),
                firstContact = Safe(() => ours.FirstContactDate),
                // How they feel about us: their relation to us. How we feel about them: ours.
                them = View(galaxy, theirs),
                us = View(galaxy, ours),
                strategy = Safe(() => ours.Strategy.ToString()),
                strategyText = Safe(() => TextHelper.ResolveDescription(ours.Strategy)),
                strategyExplain = Safe(() => TextHelper.ResolveDescriptionDiplomaticStrategyExplanation(ours.Strategy, false, Safe(() => other.IsPirate), Safe(() => empire.IsPirate))),
                strategyManual = Safe(() => ours.StrategyIsManuallyControlled),
                treaties = Treaties(ours),
                atWar = Safe(() => ours.AtWar),
                subjugated = Safe(() => ours.Subjugated) ? true : (bool?)null,
                warWearinessGrowth = Clean(Safe(() => ours.WarWearinessGrowthRate)),
                resourceSupplied = Safe(() => ours.TreatyResourceSupply) ? Safe(() => Copy(galaxy.Resources).FirstOrDefault(r => r.ResourceId == ours.ResourceIdSupplied)?.Name) : null,
                tribute = NonZero(Safe(() => ours.TributePerMonth)),
                tradeIncome = Clean(Safe(() => trade.GetTradeIncomeAllPeriods(other.EmpireId))),
                tradeExpense = Clean(Safe(() => trade.GetTradeExpenseAllPeriods(other.EmpireId))),
                known,
                offer = Safe(() => TextHelper.ResolveDescription(galaxy, ours.ResolveTradeableItems(galaxy, other, null, empire, null, theirs, true), "\n", "\n\n", false)),
                others = OtherRelations(galaxy, other, empire, metIds),
            });
            if (probe)
            {
                probes.Add(Probe(galaxy, empire, ours, theirs, other));
            }
        }
        long ms = sw.ElapsedMilliseconds;
        string gameKey = $"{Safe(() => galaxy.RandomSeed)}_{empire.EmpireId}";
        if (probedGame != gameKey)
        {
            probedGame = gameKey;
            Log.Info($"Diplomacy: {met.Count} empires met, read in {ms} ms: " + string.Join("; ", met.Select(m =>
                $"{Safe(() => m.other.Name)} (them {Safe(() => m.ours.GetOtherRelation(galaxy)?.FactorsCurrent?.OverallEvaluation):0.#}, us {Safe(() => m.ours.FactorsCurrent?.OverallEvaluation):0.#}, {Safe(() => m.ours.Strategy)})")));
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
                warWeariness = Clean(Safe(() => empire.WarWeariness)),
                warWearinessLimit = Clean(Safe(() => empire.WarWearinessLimit)),
                warWearinessText = Safe(() => TextHelper.ResolveDescriptionWarWeariness(empire.WarWeariness)),
                reputation = Factors(Safe(() => empire.Reputation)),
                known = OwnNumbers(galaxy, empire),
            },
            empires = rows,
            probe = probes,
        };
    }

    /// <summary>One side of a relation: the evaluation (level and the game's word for it), where it is heading, and the factors behind it.</summary>
    private static object View(Galaxy galaxy, EmpireRelation rel)
    {
        var f = Safe(() => rel?.FactorsCurrent);
        if (f == null)
        {
            return null;
        }
        float level = Safe(() => f.OverallEvaluation);
        float future = Safe(() => f.ProjectFutureEvaluation(1f));
        return new
        {
            level = Clean(level),
            text = Safe(() => TextHelper.ResolveDescriptionDiplomaticEvaluation(level)),
            future = Clean(future),
            factors = Factors(Safe(() => f.GetAllAsIncidentFactors(galaxy, rel.GetThisEmpire(galaxy)))),
        };
    }

    /// <summary>The factors as the game lists them: its own labels and formatted values (TextHelper.ResolveDescription of the list).</summary>
    private static List<object> Factors(EmpireIncidentFactorList list)
    {
        var rows = new List<object>();
        if (list == null)
        {
            return rows;
        }
        try
        {
            var copy = list.GetRolledupByType() ?? list;
            TextHelper.ResolveDescription(copy, out string[] labels, out string[] formatted, out float[] values);
            for (int i = 0; i < (labels?.Length ?? 0); i++)
            {
                float v = values != null && i < values.Length ? values[i] : 0f;
                if (Math.Abs(v) < 0.05f && string.IsNullOrEmpty(formatted?[i]))
                {
                    continue;
                }
                rows.Add(new { label = labels[i], value = Clean(v), text = formatted != null && i < formatted.Length ? formatted[i] : null });
            }
        }
        catch (Exception e)
        {
            Log.Warn("Diplomacy factors: " + e.Message);
        }
        return rows;
    }

    private static List<object> Treaties(EmpireRelation rel)
    {
        var rows = new List<object>();
        foreach (var t in Copy(Safe(() => rel.GetTreatiesAsTypeList(true, false, true))))
        {
            rows.Add(new { type = t.ToString(), name = Safe(() => TextHelper.ResolveDescriptionShort(t)) ?? t.ToString() });
        }
        return rows;
    }

    /// <summary>Their treaties with the other empires we have met (a name we do not know stays out).</summary>
    private static List<object> OtherRelations(Galaxy galaxy, Empire other, Empire empire, HashSet<int> metIds)
    {
        var rows = new List<object>();
        foreach (var rel in Copy(Safe(() => other.Relations)))
        {
            if (!rel.HaveMet || rel.OtherEmpireId == other.EmpireId || !metIds.Contains(rel.OtherEmpireId) || rel.IndependentColonyOrbId > 0 || rel.OtherIndependentColonyOrbId > 0)
            {
                continue;
            }
            // The game's "Relationship With Others": treaties, and how each side feels about the other.
            var treaties = Treaties(rel);
            float toward = Safe(() => rel.FactorsCurrent?.OverallEvaluation ?? float.NaN);
            float back = Safe(() => rel.GetOtherRelation(galaxy)?.FactorsCurrent?.OverallEvaluation ?? float.NaN);
            rows.Add(new
            {
                id = rel.OtherEmpireId,
                atWar = Safe(() => rel.AtWar) ? true : (bool?)null,
                treaties,
                toward = Clean(toward),
                towardText = float.IsFinite(toward) ? Safe(() => TextHelper.ResolveDescriptionDiplomaticEvaluation(toward)) : null,
                back = Clean(back),
                backText = float.IsFinite(back) ? Safe(() => TextHelper.ResolveDescriptionDiplomaticEvaluation(back)) : null,
            });
        }
        return rows;
    }

    /// <summary>
    /// What the player's empire knows of another one: its known colonies (EmpireRelation.GetKnownColonies, as the
    /// Galaxy tab), their population, its known military strength. To be checked against the game's panel.
    /// </summary>
    internal static Known KnownNumbers(Galaxy galaxy, Empire empire, EmpireRelation ours, Empire other)
    {
        var colonies = Copy(Safe(() => ours.GetKnownColonies(galaxy, empire)));
        long pop = 0;
        foreach (var orb in colonies)
        {
            pop += Safe(() => (long?)orb.Colony?.Population?.TotalAmount) ?? 0;
        }
        return new Known
        {
            Colonies = colonies.Count,
            Population = pop,
            Strength = Clean(Safe(() => other.CalculateKnownStrength(galaxy, empire))),
            Military = Clean(Safe(() => ours.CalculateKnownMilitaryStrength(galaxy))),
        };
    }

    internal static Known OwnNumbers(Galaxy galaxy, Empire empire)
    {
        long pop = 0;
        int cols = 0;
        foreach (var orb in Copy(empire.Colonies))
        {
            cols++;
            pop += Safe(() => (long?)orb.Colony?.Population?.TotalAmount) ?? 0;
        }
        return new Known
        {
            Colonies = cols,
            Population = pop,
            Strength = Clean(Safe(() => empire.CalculateKnownStrength(galaxy, empire))),
        };
    }

    internal sealed class Known
    {
        public int Colonies { get; set; }
        public long Population { get; set; }
        public double? Strength { get; set; }
        public double? Military { get; set; }
    }

    /// <summary>Raw candidates, to compare with the game's panel before choosing what the page shows.</summary>
    private static object Probe(Galaxy galaxy, Empire empire, EmpireRelation ours, EmpireRelation theirs, Empire other)
    {
        long otherPop = 0;
        foreach (var orb in Copy(other.Colonies))
        {
            otherPop += Safe(() => (long?)orb.Colony?.Population?.TotalAmount) ?? 0;
        }
        var f = Safe(() => ours.FactorsCurrent);
        var tf = Safe(() => theirs?.FactorsCurrent);
        return new
        {
            id = other.EmpireId,
            name = Safe(() => other.Name),
            summary = Safe(() => other.ResolveDrawableSummaryListDescription(empire.EmpireId)),
            treatyText = Safe(() => ours.ResolveTreatyDescription(false)),
            theirStrategy = Safe(() => theirs?.Strategy.ToString()),
            mood = Safe(() => ours.GetOtherEmpireMood(galaxy).ToString()),
            actual = new
            {
                colonies = Safe(() => other.Colonies.Count),
                population = otherPop,
                money = Clean(Safe(() => other.Economy.Money)),
                cashflow = Clean(Safe(() => other.CalculateCashflowActual(1f, true))),
                research = Clean(Safe(() => other.CalculateResearchPoints(true, true))),
                warWeariness = Clean(Safe(() => other.WarWeariness)),
                ships = Safe(() => other.Ships.Count),
            },
            knownActualStrength = Clean(Safe(() => other.CalculateKnownActualStrength(galaxy, empire))),
            knownStrengthResearch = Clean(Safe(() => other.CalculateKnownStrength(galaxy, empire, true))),
            relativeStrength = Clean(Safe(() => ours.CalculateRelativeStrength(galaxy, empire, other, false))),
            relativeStrengthKnown = Clean(Safe(() => ours.CalculateRelativeStrength(galaxy, empire, other, true))),
            powerRatio = Clean(Safe(() => empire.CalculateKnownPowerRatio(galaxy, other, false))),
            ours = Raw(f),
            theirs = Raw(tf),
            oursFuture = new[] { 0.1f, 0.25f, 1f }.Select(y => Clean(Safe(() => f.ProjectFutureEvaluation(y)))).ToList(),
            theirsFuture = new[] { 0.1f, 0.25f, 1f }.Select(y => Clean(Safe(() => tf.ProjectFutureEvaluation(y)))).ToList(),
            oursIncidents = Incidents(Safe(() => f?.IncidentFactors)),
            theirsIncidents = Incidents(Safe(() => tf?.IncidentFactors)),
            factorsHistory = Copy(Safe(() => ours.Factors)).Select(x => Clean(Safe(() => x.OverallEvaluation))).ToList(),
            theirFactorsHistory = Copy(Safe(() => theirs.Factors)).Select(x => Clean(Safe(() => x.OverallEvaluation))).ToList(),
            offerOurs = Safe(() => TextHelper.ResolveDescription(galaxy, ours.ResolveTradeableItems(galaxy, empire, null, other, null, ours, true), " / ", " | ", false)),
            ambassadors = Safe(() => ours.CheckAmbassadorsAssignedToOtherEmpire(galaxy)),
        };
    }

    private static object Raw(EmpireRelationFactors f) => f == null ? null : new
    {
        overall = Clean(Safe(() => f.OverallEvaluation)),
        bias = Clean(Safe(() => f.BiasFactored)),
        blockades = Clean(Safe(() => f.BlockadesFactored)),
        territory = Clean(Safe(() => f.TerritoryCompetitionFactored)),
        friendsPos = Clean(Safe(() => f.RelationshipWithFriendsPositiveFactored)),
        friendsNeg = Clean(Safe(() => f.RelationshipWithFriendsNegativeFactored)),
        enemiesPos = Clean(Safe(() => f.RelationshipWithEnemiesPositiveFactored)),
        government = Clean(Safe(() => f.GovernmentAffinityFactored)),
        racial = Clean(Safe(() => f.RacialAffinityFactored)),
        envy = Clean(Safe(() => f.EnvyFactored)),
        treatyBenefits = Clean(Safe(() => f.TreatyBenefitsFactored)),
        reputation = Clean(Safe(() => f.ReputationEvaluationFactored)),
        disinformation = Clean(Safe(() => f.DisinformationFactored)),
        diplomacyBonus = Clean(Safe(() => f.DiplomacyBonusFactor)),
    };

    private static List<object> Incidents(EmpireIncidentFactorList list) => Copy(list).Select(i => (object)new
    {
        type = i.Type.ToString(),
        amount = Clean(i.Amount),
        decay = Clean(i.DecayRate),
        target = Clean(i.TargetValue),
        description = i.Description,
        full = Safe(() => TextHelper.ResolveDescriptionFull(i)),
    }).ToList();

    private static double? NonZero(float value) => Math.Abs(value) > 0.001f ? Clean(value) : null;

    private static double? Clean(float value) => float.IsFinite(value) ? Math.Round(value, 2) : null;

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";
}
