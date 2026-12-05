using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// One colony of ours in detail, for the page's colony modal (/api/colony?orb=id), after the game's colony panel:
/// the money (CalculateAnnualRevenue's parts: revenue, corruption, base revenue, gross taxes, support costs, net
/// taxes), the reasons behind its approval (CalculateEmpireApprovalRatingFactors, the panel's Population list),
/// its troops, characters and facilities. Read on demand: the snapshot keeps only counts.
/// </summary>
internal static class ColonyDetail
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly HashSet<int> logged = new();

    public static string Json(int orbId)
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            var orb = Copy(empire.Colonies).FirstOrDefault(o => o != null && o.OrbId == orbId);
            var colony = Safe(() => orb?.Colony);
            return orb == null || colony == null ? new { loaded = true, missing = true } : Build(galaxy, empire, orb, colony);
        }, 3000);
        return result == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(result, json);
    }

    private static object Build(Galaxy galaxy, Empire empire, Orb orb, Colony colony)
    {
        // The panel's money block (Mooca, 2026-12-05): Revenue 102,058 = pre-corruption revenue; Corruption -36,249
        // (35.5%); Base Revenue 65,809 = revenue - corruption; Gross Taxes 15,136 = base x tax rate (23%); Support
        // Costs -1,094; Net Taxes 14,042 = gross - support.
        float support = float.NaN, losses = float.NaN, pre = float.NaN;
        float afterCorruption = Safe(() => colony.CalculateAnnualRevenue(orb, empire, colony.Corruption, true, out support, out losses, out pre));
        float taxRate = colony.TaxRate;
        float baseRevenue = pre - losses;
        float gross = baseRevenue * taxRate;
        float taxIncome = float.NaN;
        float taxIncomeSupport = float.NaN;
        taxIncome = Safe(() => colony.CalculateAnnualTaxIncome(orb, empire, out taxIncomeSupport));

        SortableTextValueList factors = null;
        float approval = Safe(() => colony.CalculateEmpireApprovalRatingFactors(orb, empire, empire.GetGovernment(), out factors));
        var reasons = Copy(factors).Where(f => f != null && !string.IsNullOrWhiteSpace(f.Text))
            .Select(f => new { text = f.Text.Trim(), value = Num(f.Value) })
            .ToList();

        // As the game's troop tooltip: type, attack, defense, readiness, upkeep, status. Troops of one name are one
        // row (sums; readiness the lowest of them). Attack and defense are the factored strengths, with the raw ones
        // logged to check against the tooltip (Mooca's 1st brigade: 126 / 189).
        var troops = Copy(Safe(() => colony.Troops)).Where(t => t != null)
            .GroupBy(t => Safe(() => t.Name) ?? t.Type.ToString())
            .Select(g => new
            {
                name = g.Key,
                type = g.First().Type.ToString(),
                typeText = Safe(() => TextHelper.ResolveDescription(g.First().Type)),
                count = g.Count(),
                attack = Num(g.Sum(t => Safe(() => t.AttackStrengthFactored))),
                defend = Num(g.Sum(t => Safe(() => t.DefendStrengthFactored))),
                attackRaw = Num(g.Sum(t => t.AttackStrength)),
                defendRaw = Num(g.Sum(t => t.DefendStrength)),
                readiness = Num(g.Min(t => t.Readiness)),
                maintenance = Num(g.Sum(t => t.MaintenanceCost)),
                recruiting = g.Count(t => t.Recruiting) is int r and > 0 ? r : (int?)null,
                garrisoned = g.Count(t => t.Garrisoned) is int gr and > 0 ? gr : (int?)null,
            })
            .OrderByDescending(t => t.count)
            .ToList();

        var characters = Copy(Safe(() => colony.Characters)).Where(c => c != null)
            .Select(c => new
            {
                id = c.CharacterId,
                name = Safe(() => c.Name),
                role = c.PrimaryRole.ToString(),
                roleText = Safe(() => TextHelper.ResolveDescription(c.PrimaryRole, empire)),
            })
            .ToList();

        var facilities = Copy(Safe(() => orb.Facilities)).Where(f => f != null)
            .Select(f => new
            {
                id = f.PlanetaryFacilityId,
                name = Safe(() => f.Name),
                progress = Safe(() => f.ConstructionProgress) is float p && p < 1f ? Num(p) : null,
                ruins = Safe(() => f.Definition?.IsRuins ?? false) ? true : (bool?)null,
                // The tooltip's "Bombard Resistance 80%" and "Invasion Resistance 70%" (Ruins of the Ancient Human City).
                bombardResistance = Safe(() => f.Definition?.BombardmentResistance ?? 0f) is float br && br > 0 ? Num(br) : null,
                invasionResistance = Safe(() => f.Definition?.GroundCombatResistance ?? 0f) is float gc && gc > 0 ? Num(gc) : null,
                maintenance = Safe(() => f.Definition?.MaintenanceCost ?? 0f) is float fm && fm > 0 ? Num(fm) : null,
                bonuses = Copy(Safe(() => f.Bonuses)).Where(b => b != null)
                    .Select(b => Safe(() => TextHelper.ResolveDescription(b))?.Trim())
                    .Where(t => !string.IsNullOrEmpty(t)).ToList() is { Count: > 0 } list ? list : null,
            })
            .ToList();

        // The panel's "Max Pop." (Mooca: 6670M) is not Colony.MaximumPopulation (6.0B there): candidates, logged.
        var race = Safe(() => colony.Population?.DominantRace);
        long maxResearch = Safe(() => race == null ? 0L : empire.Research.GetOrbMaximumPopulation(orb, race));
        long maxRace = Safe(() => race == null ? 0L : race.GetOrbMaximumPopulation(orb));
        long maxPopulation = maxResearch > 0 ? maxResearch : maxRace > 0 ? maxRace : colony.MaximumPopulation;
        // Mooca (2026-12-05): field and research 6,022M, race 12,136M, the panel 6,670M. More candidates, until one matches.
        var candidates = new Dictionary<string, double>
        {
            ["field"] = colony.MaximumPopulation,
            ["research"] = maxResearch,
            ["race"] = maxRace,
            ["orb"] = Safe(() => orb.CalculateMaximumPopulation()),
            ["orbQuality"] = Safe(() => orb.CalculateMaximumPopulation(orb.Quality)),
            ["orbQualityRaw"] = Safe(() => orb.CalculateMaximumPopulation(orb.QualityRaw)),
            ["quality"] = Safe(() => orb.Quality),
            ["qualityRaw"] = Safe(() => orb.QualityRaw),
            ["qualityBoost"] = colony.QualityBoost,
            ["qualityBoostExtra"] = colony.QualityBoostExtra,
            ["qualityReduction"] = colony.QualityReduction,
        };
        foreach (var p in Copy(Safe(() => colony.Population)).Where(p => p?.Race != null))
        {
            candidates["research:" + p.Race.Name] = Safe(() => empire.Research.GetOrbMaximumPopulation(orb, p.Race));
            candidates["race:" + p.Race.Name] = Safe(() => p.Race.GetOrbMaximumPopulation(orb));
        }

        if (logged.Add(orb.OrbId))
        {
            Log.Info($"Colony detail {Safe(() => orb.Name)}: max population candidates " + string.Join(", ", candidates.Select(c => $"{c.Key} {c.Value:0.###}")));
            Log.Info($"Colony detail {Safe(() => orb.Name)}: troops " + string.Join(", ", troops.Select(t => $"{t.name} attack {t.attack}/{t.attackRaw} defend {t.defend}/{t.defendRaw} readiness {t.readiness}")));
            Log.Info($"Colony detail {Safe(() => orb.Name)}: revenue pre {pre:0} corruption {losses:0} after {afterCorruption:0} support {support:0} tax {taxRate:0.###} gross {gross:0} net {gross - support:0}; " +
                $"CalculateAnnualTaxIncome {taxIncome:0} (support {taxIncomeSupport:0}); approval {approval:0.##} (field {colony.EmpireApprovalRating:0.##}), {reasons.Count} reasons: " +
                string.Join(" | ", reasons.Select(r => $"{r.text} {r.value}")) +
                $"; troops {string.Join(", ", troops.Select(t => $"{t.name} x{t.count}"))}; characters {characters.Count}; facilities {string.Join(", ", facilities.Select(f => f.name))}");
        }

        return new
        {
            loaded = true,
            orbId = orb.OrbId,
            name = Safe(() => orb.Name),
            size = orb.Diameter,
            maxPopulation = maxPopulation > 0 ? maxPopulation : (long?)null,
            maxPopulationCandidates = candidates,
            money = new
            {
                revenue = Num(pre),
                corruption = Num(losses),
                baseRevenue = Num(baseRevenue),
                taxRate = Num(taxRate),
                grossTaxes = Num(gross),
                supportCosts = Num(support),
                netTaxes = Num(gross - support),
            },
            approval = Num(approval),
            reasons,
            troops,
            characters,
            facilities,
        };
    }

    private static double? Num(float value) => float.IsFinite(value) && Math.Abs(value) < 1e12f ? Math.Round(value, 4) : null;
}
