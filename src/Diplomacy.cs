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
/// known military strength), trade, and their relations with the others we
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
        var result = Commands.InSteps(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            return galaxy == null || empire == null ? Enumerable.Empty<object>() : Build(galaxy, empire, probe);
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

    /// <summary>In steps: one faction at a time (a galaxy can have 80).</summary>
    private static IEnumerable<object> Build(Galaxy galaxy, Empire empire, bool probe)
    {
        double ms = 0;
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
        var rows = new List<object>();
        var probes = probe ? new List<object>() : null;
        var ourSurplus = OurSurplus(galaxy, empire);
        var ourSpare = Spare(galaxy, empire);
        foreach (var (ours, other) in met)
        {
            ms += sw.Elapsed.TotalMilliseconds;
            yield return null;
            sw.Restart();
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
                others = OtherRelations(galaxy, other, metIds, metColonies),
                enemies = Enemies(galaxy, other, metIds, EnemyLevel),
                supply = Supply(galaxy, other, ourSurplus),
                needs = Needs(galaxy, other, ourSpare),
            });
            if (probe)
            {
                probes.Add(Probe(galaxy, empire, ours, other));
            }
        }
        ms += sw.Elapsed.TotalMilliseconds;
        string gameKey = $"{Safe(() => galaxy.RandomSeed)}_{empire.EmpireId}";
        if (loggedGame != gameKey)
        {
            loggedGame = gameKey;
            Log.Info($"Diplomacy: {met.Count} factions and {independents.Count} independent colonies met, read in {ms:0.0} ms");
            // To find the level the game's "Their Enemies" tooltip uses: each faction's enemies at several levels.
            foreach (var (_, other) in met)
            {
                Log.Info($"Enemies of {Safe(() => other.Name)}: " + string.Join(" | ", EnemyLevels.Select(l =>
                    $"{l}: {string.Join(", ", Enemies(galaxy, other, metIds, l).Select(e => (e.Name ?? e.Id.ToString()) + (e.Met ? "" : " (not met)")))}")));
            }
        }
        yield return null;
        yield return new
        {
            loaded = true,
            ms = Math.Round(ms, 1),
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
            victory = Victory(galaxy, empire),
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
            // "We are concerned at your friendship with our enemies", in the game's language (the page lists their
            // enemies under it; it used to look for the English words).
            string enemiesLabel = Safe(() => TextResolver.GetText("EmpireRelation Factor RelationshipWithEnemiesPositive"));
            for (int i = 0; i < (labels?.Length ?? 0); i++)
            {
                float v = values != null && i < values.Length ? values[i] : 0f;
                rows.Add(new
                {
                    label = Drawn(labels[i]),
                    value = Clean(v),
                    text = formatted != null && i < formatted.Length ? formatted[i] : null,
                    trend = trends.TryGetValue(labels[i], out float t) && Math.Abs(t) >= 0.05f ? Clean(t) : null,
                    enemies = enemiesLabel != null && labels[i] == enemiesLabel ? true : (bool?)null,
                });
            }
        }
        catch (Exception e)
        {
            Log.Warn("Diplomacy factors: " + e.Message);
        }
        return rows;
    }

    private static Func<string, string> drawnFix;
    private static DateTime drawnLookedUp;

    /// <summary>
    /// A factor text the game keeps in English in the save (language research, events, the Haakonish penalty), as the
    /// translation mod (DW2PtBr) draws it: it swaps those only as they are drawn (DW2PtBr.DrawnTexts.Fix), so they
    /// reach us in English. Found by reflection, looked for again every 30 s until that mod is there.
    /// </summary>
    private static string Drawn(string text)
    {
        if (drawnFix == null && DateTime.UtcNow - drawnLookedUp > TimeSpan.FromSeconds(30))
        {
            drawnLookedUp = DateTime.UtcNow;
            var fix = Safe(() => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "DW2PtBr")
                ?.GetType("DW2PtBr.DrawnTexts")?.GetMethod("Fix", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, new[] { typeof(string) }));
            if (fix != null)
            {
                drawnFix = fix.CreateDelegate<Func<string, string>>();
                Log.Info("Diplomacy: factor texts translated as the DW2PtBr mod draws them");
            }
        }
        return drawnFix == null || text == null ? text : Safe(() => drawnFix(text)) ?? text;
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
    /// "Peace" is the game's own text for it, so it also goes when the game is translated (PtBr: "Paz").
    /// </summary>
    private static List<string> Treaties(EmpireRelation rel)
    {
        string text = Safe(() => rel.ResolveTreatyDescription(false)) ?? "";
        string peace = Safe(() => TextResolver.GetText("EmpireRelationType Peace")) ?? "Peace";
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != "Peace" && t != peace).ToList();
    }

    /// <summary>
    /// The level for EmpireRelationList.GetEnemies ("mutual evaluation level"): a guess until the log's sweep is matched
    /// against the game's "Their Enemies" tooltip (on "We are concerned at your friendship with our enemies").
    /// </summary>
    private const float EnemyLevel = -10f;
    private static readonly float[] EnemyLevels = { -50f, -25f, -10f, -5f, 0f, 5f, 10f };

    /// <summary>
    /// A faction's enemies as the game counts them (Relations.GetEnemies), ourselves included. The game's tooltip names
    /// the ones we have not met too (Kurbus, 2026-11-30: Mortalen Territory, Alurthas Territory...), so they come with
    /// their names and met = false.
    /// </summary>
    private static List<EnemyRow> Enemies(Galaxy galaxy, Empire other, HashSet<int> metIds, float level) =>
        Copy(Safe(() => other.Relations.GetEnemies(galaxy, level)))
            .Where(r => r.OtherIndependentColonyOrbId <= 0 && r.OtherEmpireId != other.EmpireId)
            .DistinctBy(r => r.OtherEmpireId)
            .Select(r => new EnemyRow(r.OtherEmpireId, Safe(() => galaxy.Empires.GetById(r.OtherEmpireId)?.Name), metIds.Contains(r.OtherEmpireId)))
            .ToList();

    private sealed record EnemyRow(int Id, string Name, bool Met);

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
    /// The game's Empire Info row, as the player's empire knows it: the colonies it knows of
    /// (EmpireRelation.GetKnownColonies) and their people, money (see the probe), research a year, known military
    /// strength (only the military ships it has seen). Checked 2026-11-29: Kurbus 3, 5769M, $112K, Lyras 0, 0M, $0K. For the player's own empire (ours null), its own.
    /// </summary>
    internal static EmpireInfo Info(Galaxy galaxy, EmpireRelation ours, Empire e)
    {
        var colonies = ours == null ? Copy(e.Colonies) : Copy(Safe(() => ours.GetKnownColonies(galaxy, ours.GetThisEmpire(galaxy))));
        long pop = 0;
        float money = 0f;
        foreach (var orb in colonies)
        {
            pop += Safe(() => (long?)orb.Colony?.Population?.TotalAmount) ?? 0;
            money += Safe(() => orb.Colony.CalculateAnnualRevenue(orb, e, orb.Colony.Corruption, true));
        }
        return new EmpireInfo
        {
            Colonies = colonies.Count,
            Population = pop,
            // Money: the revenue of the known colonies, support costs included; the same as the game's
            // EmpireRelationList.CalculateKnownEconomy (Kurbus 111,558 = "$112K", Lyras with no known colony "$0K").
            Money = ours == null ? null : Clean(money),
            // Research: only the player's own. The panel's number for others (Kurbus 166, Lyras 62) matched no
            // candidate (CalculateResearchPoints with and without bonuses, from population, from labs).
            Research = ours == null ? Clean(Safe(() => e.CalculateResearchPoints(true, true))) : null,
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

    private static Dictionary<short, float> Amounts(ResourceQuantityList list)
    {
        var amounts = new Dictionary<short, float>();
        foreach (var q in Copy(list))
        {
            amounts[q.ResourceId] = amounts.GetValueOrDefault(q.ResourceId) + q.Amount;
        }
        return amounts;
    }

    // ---- What they could supply ----

    /// <summary>Our production surplus per resource (Empire.CalculateResourceRateSurplus, the Resources tab's): above 0 we make more than we use.</summary>
    private static Dictionary<short, float> OurSurplus(Galaxy galaxy, Empire empire)
    {
        var map = new Dictionary<short, float>();
        foreach (var r in Copy(Safe(() => galaxy.Resources)))
        {
            map[r.ResourceId] = Safe(() => empire.CalculateResourceRateSurplus(r.ResourceId, false));
        }
        return map;
    }

    /// <summary>
    /// The game's "This faction can supply our resource shortages": the resources we do not make more of than we use
    /// (our surplus at most 0) that they have to spare (ResourceList.GetShortage of their empire below 0). Checked on
    /// 2026-11-29 against both panels: Kurbus Nekros Stone, Dyrillium Quartz and 8 luxuries, Lyras Nekros Stone and
    /// 6 luxuries, the same lists in the same groups.
    /// </summary>
    private static List<object> Supply(Galaxy galaxy, Empire other, Dictionary<short, float> ourSurplus)
    {
        var rows = new List<object>();
        var theirs = new Dictionary<short, float>();
        foreach (var q in Copy(Safe(() => galaxy.Resources.GetShortage(other))))
        {
            theirs[q.ResourceId] = theirs.GetValueOrDefault(q.ResourceId) + q.Amount;
        }
        foreach (var r in Copy(Safe(() => galaxy.Resources)))
        {
            if (ourSurplus.TryGetValue(r.ResourceId, out float mine) && mine <= 0f && theirs.TryGetValue(r.ResourceId, out float spare) && spare < 0f)
            {
                rows.Add(new { id = r.ResourceId, name = Safe(() => r.Name), category = Safe(() => r.IsConstruction) ? "construction" : Safe(() => r.IsFuel) ? "fuel" : "luxury" });
            }
        }
        return rows;
    }

    /// <summary>What an empire has to spare: ResourceList.GetShortage below 0 (demand minus supply).</summary>
    private static Dictionary<short, float> Spare(Galaxy galaxy, Empire e)
    {
        var map = new Dictionary<short, float>();
        foreach (var q in Copy(Safe(() => galaxy.Resources.GetShortage(e))))
        {
            map[q.ResourceId] = map.GetValueOrDefault(q.ResourceId) + q.Amount;
        }
        return map;
    }

    /// <summary>
    /// The same rule the other way, as their panel would show it about us: what they do not make more of than they use
    /// (their CalculateResourceRateSurplus at most 0) that we have to spare.
    /// </summary>
    private static List<object> Needs(Galaxy galaxy, Empire other, Dictionary<short, float> ourSpare)
    {
        var rows = new List<object>();
        // Their demand must be real too (their GetShortage above 0): pirates and threats make and use nothing, so their
        // surplus is 0 everywhere and they would be "short" of all we have (seen 2026-11-29).
        var theirs = Spare(galaxy, other);
        foreach (var r in Copy(Safe(() => galaxy.Resources)))
        {
            if (ourSpare.TryGetValue(r.ResourceId, out float spare) && spare < 0f && theirs.GetValueOrDefault(r.ResourceId) > 0f && Safe(() => other.CalculateResourceRateSurplus(r.ResourceId, false)) <= 0f)
            {
                rows.Add(new { id = r.ResourceId, name = Safe(() => r.Name), category = Safe(() => r.IsConstruction) ? "construction" : Safe(() => r.IsFuel) ? "fuel" : "luxury" });
            }
        }
        return rows;
    }

    // ---- Victory conditions ----

    /// <summary>
    /// The game's Victory Conditions Progress screen, which it shows for every empire the player has met (not the
    /// unmet ones): VictoryCondition.GenerateVictoryConditionProgresses(galaxy, galaxy.GlobalVictoryConditions, true).
    /// Sent close to raw (each empire's total, the economy, population and territory parts, the race conditions with
    /// the game's detail) and read by the page, which compares them; the threshold to win and the weights from the
    /// game's settings (GlobalVictoryConditions).
    /// </summary>
    private static object Victory(Galaxy galaxy, Empire empire)
    {
        var set = Safe(() => galaxy.GlobalVictoryConditions);
        if (set == null)
        {
            return null;
        }
        var rows = new List<object>();
        foreach (var p in VictoryProgress.Of(galaxy, empire, set))
        {
            var e = p.Empire;
            if (e == null)
            {
                continue;
            }
            float territory = 0, economy = 0, population = 0, race = 0;
            Safe(() => { p.GetProgressAll(out territory, out economy, out population, out race); return true; });
            rows.Add(new
            {
                id = e.EmpireId,
                total = Clean(Safe(() => p.TotalProgress)),
                portions = Safe(() => p.GetPortionCount()),
                economy = new { on = p.EconomyEnabled, share = Clean(p.EconomyPercent), progress = Clean(p.EconomyProgress), part = Clean(economy) },
                population = new { on = p.PopulationEnabled, share = Clean(p.PopulationPercent), progress = Clean(p.PopulationProgress), part = Clean(population) },
                territory = new { on = p.TerritoryEnabled, share = Clean(p.TerritoryPercent), progress = Clean(p.TerritoryProgress), part = Clean(territory) },
                race = new
                {
                    part = Clean(race),
                    name = Safe(() => galaxy.Races.GetById(e.DominantRaceId)?.Name),
                    conditions = Copy(Safe(() => p.VictoryConditionsProgress)).Select(c => new
                    {
                        text = Safe(() => TextHelper.ResolveDescription(galaxy, e, c.Condition)),
                        portion = Clean(c.ProgressTotalPortion),
                        progress = Clean(c.ThisProgress),
                        detail = c.Detail,
                        best = c.BestEmpireId,
                    }).ToList(),
                },
                bonus = NonZero(p.BonusAmount + p.StandingWonderBonusAmount),
            });
        }
        return new
        {
            threshold = Clean(Safe(() => set.VictoryThresholdPercentage)),
            economyTarget = set.Economy ? Clean(set.EconomyPercent) : null,
            populationTarget = set.Population ? Clean(set.PopulationPercent) : null,
            territoryTarget = set.Territory ? Clean(set.TerritoryPercent) : null,
            raceConditions = set.IncludeRaceVictoryConditions,
            timeLimitYears = set.TimeLimit ? set.TimeLimitYears : (int?)null,
            startDate = set.StartDate,
            empires = rows,
        };
    }

    /// <summary>For the monthly recorder: each empire's victory progress and its shares of the galaxy (economy, population, colonies), from the game's screen.</summary>
    internal static Dictionary<int, (float total, float economy, float population, float territory)> VictoryById(Galaxy galaxy, Empire empire)
    {
        var map = new Dictionary<int, (float, float, float, float)>();
        var set = Safe(() => galaxy.GlobalVictoryConditions);
        if (set == null)
        {
            return map;
        }
        foreach (var p in VictoryProgress.Of(galaxy, empire, set))
        {
            if (p.Empire != null)
            {
                map[p.Empire.EmpireId] = (Safe(() => p.TotalProgress), p.EconomyEnabled ? p.EconomyPercent : float.NaN, p.PopulationEnabled ? p.PopulationPercent : float.NaN, p.TerritoryEnabled ? p.TerritoryPercent : float.NaN);
            }
        }
        return map;
    }

    // ---- Probe ----

    private static object Probe(Galaxy galaxy, Empire empire, EmpireRelation ours, Empire other)
    {
        var names = Copy(Safe(() => galaxy.Resources)).ToDictionary(r => r.ResourceId, r => Safe(() => r.Name));
        string Names(IEnumerable<short> ids) => string.Join(", ", ids.Select(id => names.GetValueOrDefault(id)).OrderBy(n => n));
        var known = Copy(Safe(() => ours.GetKnownColonies(galaxy, empire)));
        float revenue = 0f, revenueSupport = 0f;
        foreach (var orb in known)
        {
            revenue += Safe(() => orb.Colony.CalculateAnnualRevenue(orb, other, orb.Colony.Corruption, false));
            revenueSupport += Safe(() => orb.Colony.CalculateAnnualRevenue(orb, other, orb.Colony.Corruption, true));
        }
        float allRevenue = 0f;
        foreach (var orb in Copy(other.Colonies))
        {
            allRevenue += Safe(() => orb.Colony.CalculateAnnualRevenue(orb, other, orb.Colony.Corruption, false));
        }
        float knownEconomy = Safe(() => { var list = new EmpireRelationList(empire.EmpireId, 0) { ours }; return list.CalculateKnownEconomy(galaxy, empire); });
        float pop = 0, labs = 0, funding = 0, canUse = 0, available = 0;
        float research = Safe(() => other.CalculateResearchPoints(true, true, out pop, out labs, out funding, out canUse, out available));
        return new
        {
            id = other.EmpireId,
            name = Safe(() => other.Name),
            money = new
            {
                knownRevenue = Clean(revenue),
                knownRevenueSupport = Clean(revenueSupport),
                allRevenue = Clean(allRevenue),
                knownEconomy = Clean(knownEconomy),
                incomeState = Clean(Safe(() => other.CalculateAnnualIncomeState(1f, true))),
                incomePrivate = Clean(Safe(() => other.CalculateAnnualIncomePrivate(1f, true))),
            },
            research = new
            {
                total = Clean(research),
                noBonus = Clean(Safe(() => other.CalculateResearchPoints(false, true))),
                fromPopulation = Clean(pop),
                fromLabs = Clean(labs),
                funding = Clean(funding),
                max = Clean(Safe(() => other.CalculateResearchPointsMaximum(true))),
            },
            knownColonies = string.Join(", ", known.Select(o => Safe(() => o.Name))),
            // The game's help: "unique resources ... that you have shortage of, but the other empire can trade with you".
            ourSources = Names(Copy(Safe(() => empire.ResourcesKnown)).Where(q => q.Amount > 0).Select(q => q.ResourceId)),
            theirSources = Names(Copy(Safe(() => other.ResourcesKnown)).Where(q => q.Amount > 0).Select(q => q.ResourceId)),
            // "This faction can supply our resource shortages": the game's own candidates, both sides.
            shortGetShortage = string.Join(", ", Copy(Safe(() => galaxy.Resources.GetShortage(empire))).Select(q => $"{names.GetValueOrDefault(q.ResourceId)} {q.Amount:0.##}")),
            shortDemand = string.Join(", ", Copy(Safe(() => galaxy.Resources.GetDemandRates(empire))).Select(q => $"{names.GetValueOrDefault(q.ResourceId)} {q.Amount:0.##}")),
            shortPlaces = string.Join(", ", Copy(Safe(() => empire.ResourceShortages)).Select(x => $"{Safe(() => (x.StellarObject as Orb)?.Name ?? (x.StellarObject as Ship)?.Name)}:{x.ExtraId}={names.GetValueOrDefault((short)x.ExtraId)}:{x.SortTag:0.##}")),
            ourNotProduced = Names(names.Keys.Where(id => Amounts(Safe(() => empire.ResourceRatesCurrent)).GetValueOrDefault(id) <= 0f)),
            ourStockZero = Names(names.Keys.Where(id => Amounts(Safe(() => empire.CalculateTotalCargoLevels(empire.EmpireId))).GetValueOrDefault(id) < 1f)),
            theirSurplus = Names(Amounts(Safe(() => other.CalculateTotalCargoLevels(other.EmpireId))).Where(kv => kv.Value > Amounts(Safe(() => other.CalculateTotalStockLevels(false))).GetValueOrDefault(kv.Key)).Select(kv => kv.Key)),
            theirProduced = Names(Amounts(Safe(() => other.ResourceRatesCurrent)).Where(kv => kv.Value > 0f).Select(kv => kv.Key)),
            // The cargo panel's "Resource Shortages" (Goma: 17): resources a colony wants to keep (StockLevels) and holds
            // less of, colony by colony; ours, and theirs (the same rule on their colonies).
            ourPlaceShort = PlaceShortages(Copy(empire.Colonies), names),
            theirPlaceShort = PlaceShortages(Copy(other.Colonies), names),
            theirGetShortage = string.Join(", ", Copy(Safe(() => galaxy.Resources.GetShortage(other))).Where(q => Math.Abs(q.Amount) > 0.001f).Select(q => $"{names.GetValueOrDefault(q.ResourceId)} {q.Amount:0.##}")),
            theirStock = Names(Amounts(Safe(() => other.CalculateTotalCargoLevels(other.EmpireId))).Where(kv => kv.Value >= 1f).Select(kv => kv.Key)),
        };
    }

    private static string PlaceShortages(List<Orb> colonies, Dictionary<short, string> names)
    {
        var parts = new List<string>();
        foreach (var orb in colonies)
        {
            var colony = Safe(() => orb.Colony);
            if (colony == null)
            {
                continue;
            }
            var levels = Copy(Safe(() => colony.StockLevels));
            var shortList = levels.Where(q => q.Amount > 0f && Safe(() => colony.GetResourceAmountAvailable(q.ResourceId, false)) < q.Amount)
                .Select(q => $"{names.GetValueOrDefault(q.ResourceId)} {Safe(() => colony.GetResourceAmountAvailable(q.ResourceId, false)):0}/{q.Amount:0}").ToList();
            parts.Add($"{Safe(() => orb.Name)} [{shortList.Count} of {levels.Count}]: {string.Join(", ", shortList)}");
        }
        return string.Join(" || ", parts);
    }

    private static double? NonZero(float value) => Math.Abs(value) > 0.001f ? Clean(value) : null;

    private static double? Clean(float value) => float.IsFinite(value) ? Math.Round(value, 2) : null;

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";
}
