using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Reference tab: what things are in the game (resources, planet types, races, governments) and the
/// Galactopedia's own articles, read from the definitions the game has loaded, so changes made by other mods
/// show as the game uses them. The catalog only changes with the galaxy, so it is built once per loaded game
/// (on the game thread) and kept as JSON; the empire's side (stock, colonies, races) comes from the other
/// endpoints and /api/info.
/// </summary>
internal static class Reference
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private static readonly object gate = new();
    private static int cachedFor;   // RuntimeHelpers.GetHashCode of the galaxy the cache was built for
    private static string cachedJson;
    private static List<Article> fileArticles;

    /// <summary>GET /api/reference: the catalog for the loaded game, built on the game thread the first time.</summary>
    public static string Json()
    {
        var built = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (0, (Catalog)null);
            }
            int id = RuntimeHelpers.GetHashCode(galaxy);
            lock (gate)
            {
                if (id == cachedFor && cachedJson != null)
                {
                    return (id, null);
                }
            }
            return (id, Build(galaxy, empire));
        }, 8000);
        if (built.Item1 == 0)
        {
            return "{\"loaded\":false}";
        }
        lock (gate)
        {
            if (built.Item2 != null)
            {
                var catalog = built.Item2;
                var sw = Stopwatch.StartNew();
                MergeArticles(catalog);
                catalog.ArticlesMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                cachedJson = JsonSerializer.Serialize(catalog, json);
                cachedFor = built.Item1;
                Log.Info($"Reference catalog: {catalog.Resources.Count} resources, {catalog.OrbTypes.Count} planet types, {catalog.Races.Count} races, "
                    + $"{catalog.Governments.Count} governments, {catalog.Components.Count} components, {catalog.Research.Count} research projects, {catalog.Articles.Count} articles ({catalog.ArticlesSource}) in {catalog.Ms} ms + {catalog.ArticlesMs} ms; "
                    + $"{cachedJson.Length / 1024} KB. {catalog.Notes}");
            }
            return cachedJson;
        }
    }

    /// <summary>
    /// GET /api/refstate: the empire's side of the research projects, which changes as it plays: researched,
    /// in progress (with how far), not open to this empire, and the hulls each project resolves to for it.
    /// </summary>
    public static string StateJson()
    {
        var state = Commands.OnGameThread(game =>
        {
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (game.Galaxy == null || empire == null) return null;
            var researched = new List<int>();
            var unavailable = new List<int>();
            var progress = new Dictionary<int, double>();
            var hulls = new Dictionary<int, List<int>>();
            foreach (var p in Copy(Safe(() => empire.Research.Projects)))
            {
                if (p.Researched) researched.Add(p.ResearchProjectId);
                else if (!p.Enabled) unavailable.Add(p.ResearchProjectId);
                else if (p.Progress > 0) progress[p.ResearchProjectId] = Math.Round(Safe(() => p.ProgressRatio), 3);
                var ids = Copy(Safe(() => p.ShipHullIdsResolved));
                if (ids.Count > 0) hulls[p.ResearchProjectId] = ids.Select(x => (int)x).ToList();
            }
            return new { loaded = true, researched, unavailable, progress, hulls };
        }, 2000);
        return state == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(state, json);
    }

    // ---- The catalog ----

    internal sealed class Catalog
    {
        public bool Loaded { get; set; } = true;
        public string Key { get; set; }
        public double Ms { get; set; }
        public double ArticlesMs { get; set; }
        public string ArticlesSource { get; set; }
        public string Notes { get; set; }
        public List<ResourceDef> Resources { get; set; } = new();
        public List<OrbTypeDef> OrbTypes { get; set; } = new();
        public List<RaceDef> Races { get; set; } = new();
        public List<GovernmentDef> Governments { get; set; } = new();
        public List<ComponentDef> Components { get; set; } = new();
        public List<ResearchDef> Research { get; set; } = new();
        /// <summary>The game's description of each component category (ComponentDefinition.ResolveComponentCategoryDescription).</summary>
        public Dictionary<string, string> ComponentCategories { get; set; } = new();
        public List<HullDef> Hulls { get; set; } = new();
        public List<FacilityDef> Facilities { get; set; } = new();
        public List<Article> Articles { get; set; } = new();
        [JsonIgnore] public List<Article> GameArticles { get; set; } = new();
    }

    internal sealed class Ref
    {
        public int Id { get; set; }
        public string Name { get; set; }
        /// <summary>Resource on a planet type: how often (0..1) and the abundance range (0..1).</summary>
        public double? Prevalence { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        /// <summary>Component: how much of the resource it needs.</summary>
        public double? Amount { get; set; }
        public string Category { get; set; }
    }

    internal sealed class ResourceDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public List<string> Categories { get; set; }
        public bool HighValue { get; set; }
        public double? BaseCost { get; set; }
        public List<string> Bonuses { get; set; }
        public List<Ref> FoundOn { get; set; }
        public List<Ref> UsedBy { get; set; }
        /// <summary>Races whose colonies grow faster with it (Race.GrowthResources).</summary>
        public List<Ref> GrowthFor { get; set; }
    }

    internal sealed class OrbTypeDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public double? QualityMin { get; set; }
        public double? QualityMedian { get; set; }
        public double? QualityMax { get; set; }
        public bool NonStandard { get; set; }
        public List<Ref> Resources { get; set; }
        public List<RaceFit> Races { get; set; }
    }

    /// <summary>
    /// How a race takes to a planet type, by the Galactopedia's formula: suitability =
    /// (quality - minimum) + modifier, so a typical planet gives (median - minimum) + modifier.
    /// </summary>
    internal sealed class RaceFit
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public double Modifier { get; set; }
        public double Minimum { get; set; }
    }

    internal sealed class RaceDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public bool Playable { get; set; }
        public string Summary { get; set; }
        public List<string[]> Characteristics { get; set; }
        public List<string> Bonuses { get; set; }
        public List<string> Features { get; set; }
        public List<Ref> GrowthResources { get; set; }
        /// <summary>Planet types with a suitability modifier (Race.ColonizationSuitabilityModifiers).</summary>
        public List<RaceFitByType> Suitability { get; set; }
        public List<Ref> PreferredGovernments { get; set; }
        public List<Ref> AllowedGovernments { get; set; }
    }

    internal sealed class RaceFitByType
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public double Modifier { get; set; }
        public double Minimum { get; set; }
    }

    internal sealed class ComponentDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Category { get; set; }
        public string Family { get; set; }
        public int Size { get; set; }
        public double? Price { get; set; }
        public bool FighterOnly { get; set; }
        public List<string> Bonuses { get; set; }
        public List<Ref> Resources { get; set; }
        /// <summary>The game's own labels and values (TextHelper.ResolveDescription(ComponentStats)), at the first and the last tech level.</summary>
        public List<string[]> Stats { get; set; }
        public List<string[]> StatsMax { get; set; }
        public int Levels { get; set; }
        /// <summary>The research projects that bring it, each with the level it brings (0 = the component itself).</summary>
        public List<Ref> Research { get; set; }
    }

    internal sealed class ResearchDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public double? Size { get; set; }
        public List<Ref> Components { get; set; }
        public List<string> Bonuses { get; set; }
        /// <summary>What it is mostly about, from what it brings (the game has no field for a project): Weapons, Ship hulls, Diplomacy…</summary>
        public string Field { get; set; }
        /// <summary>The game's own summary of what it gives, for the player's empire (ResearchProject.ResolveBenefitDescription).</summary>
        public string Benefit { get; set; }
        /// <summary>Hulls as the game names them: a role and a level; each race has its own hull for them.</summary>
        public List<string[]> Hulls { get; set; }
        public List<int> Facilities { get; set; }
        public List<Ref> Colonization { get; set; }
        public List<string> Troops { get; set; }
        /// <summary>The projects it comes after in the tree (any one of them), and the ones it also needs (all).</summary>
        public List<Ref> Parents { get; set; }
        public List<Ref> Prerequisites { get; set; }
    }

    internal sealed class HullDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int RaceId { get; set; }
        public string Race { get; set; }
        /// <summary>The role as an id (ShipRole) and as the game writes it.</summary>
        public string RoleId { get; set; }
        public string Role { get; set; }
        public int Level { get; set; }
        public int Size { get; set; }
        public int MaximumSize { get; set; }
        public int EngineLimit { get; set; }
        public double? BaseCost { get; set; }
        public double? Cargo { get; set; }
        public double? Armor { get; set; }
        public double? IonDefense { get; set; }
        public double? Countermeasures { get; set; }
        public double? Targeting { get; set; }
        public double? Stealth { get; set; }
        public double? DamageReduction { get; set; }
        public double? BuildSpeed { get; set; }
        public double? BuildCost { get; set; }
        public List<string> Bonuses { get; set; }
        public List<Ref> Resources { get; set; }
        /// <summary>The game's own lines for the component bays (TextHelper.ResolveDescription(ComponentBayList, engineLimit)).</summary>
        public List<string[]> Bays { get; set; }
    }

    internal sealed class FacilityDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Cost { get; set; }
        public double? Maintenance { get; set; }
        public List<string> Bonuses { get; set; }
        public List<string> EmpireBonuses { get; set; }
        public int MaxPerEmpire { get; set; }
        public int MaxPerGalaxy { get; set; }
    }

    internal sealed class GovernmentDef
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string LeaderTitle { get; set; }
        public double? Stability { get; set; }
        public bool CanColonize { get; set; }
        public string SpecialMode { get; set; }
        public List<string> Bonuses { get; set; }
        public List<string> Features { get; set; }
    }

    internal sealed class Article
    {
        public string Title { get; set; }
        /// <summary>Concepts, Screens or Hints.</summary>
        public string Category { get; set; }
        public string Text { get; set; }
        public List<string> Related { get; set; }
    }

    private static Catalog Build(Galaxy galaxy, Empire empire)
    {
        var sw = Stopwatch.StartNew();
        var notes = new List<string>();
        var c = new Catalog { Key = $"{Safe(() => galaxy.RandomSeed)}" };

        // The galaxy's own copies first (they travel with the save), the loaded static data if missing.
        var resources = Copy(Safe(() => galaxy.Resources));
        if (resources.Count == 0) { resources = Copy(Galaxy.ResourcesStatic); notes.Add("resources from ResourcesStatic"); }
        var orbTypes = Copy(Safe(() => galaxy.OrbTypes));
        if (orbTypes.Count == 0) { orbTypes = Copy(Galaxy.OrbTypesStatic); notes.Add("orb types from OrbTypesStatic"); }
        var races = Copy(Safe(() => galaxy.Races));
        if (races.Count == 0) { races = Copy(Galaxy.RacesStatic); notes.Add("races from RacesStatic"); }
        var governments = Copy(Galaxy.GovernmentTypesStatic);
        var components = Copy(Galaxy.ComponentsStatic);
        notes.Add($"static counts: resources {Copy(Galaxy.ResourcesStatic).Count}, orb types {Copy(Galaxy.OrbTypesStatic).Count}, races {Copy(Galaxy.RacesStatic).Count}, components {components.Count}");

        var resourceName = resources.GroupBy(r => (int)r.ResourceId).ToDictionary(g => g.Key, g => Safe(() => g.First().Name));
        var orbTypeName = orbTypes.GroupBy(o => (int)o.OrbTypeId).ToDictionary(g => g.Key, g => Safe(() => g.First().Name));
        var governmentName = governments.GroupBy(o => (int)o.GovernmentId).ToDictionary(g => g.Key, g => Safe(() => g.First().Name));

        // Where each resource occurs, from the planet types' possible resources.
        var foundOn = new Dictionary<int, List<Ref>>();
        foreach (var ot in orbTypes)
        {
            var list = new List<Ref>();
            foreach (var p in Copy(Safe(() => ot.PossibleResources)))
            {
                var r = new Ref
                {
                    Id = p.ResourceId,
                    Name = resourceName.GetValueOrDefault(p.ResourceId),
                    Prevalence = Clean(p.Prevalence),
                    Min = Clean(p.AbundanceMinimum),
                    Max = Clean(p.AbundanceMaximum),
                };
                list.Add(r);
                if (!foundOn.TryGetValue(p.ResourceId, out var at)) foundOn[p.ResourceId] = at = new();
                at.Add(new Ref { Id = ot.OrbTypeId, Name = orbTypeName.GetValueOrDefault(ot.OrbTypeId), Prevalence = r.Prevalence, Min = r.Min, Max = r.Max, Category = ot.Category.ToString() });
            }
            c.OrbTypes.Add(new OrbTypeDef
            {
                Id = ot.OrbTypeId,
                Name = Safe(() => ot.Name),
                Category = ot.Category.ToString(),
                Description = Text(Safe(() => ot.Description)),
                QualityMin = Clean(ot.QualityRangeMinimum),
                QualityMedian = Clean(ot.QualityRangeMedian),
                QualityMax = Clean(ot.QualityRangeMaximum),
                NonStandard = Safe(() => ot.IsNonStandard),
                Resources = list.OrderByDescending(r => r.Prevalence ?? 0).ToList(),
            });
        }

        // Components that need each resource.
        var usedBy = new Dictionary<int, List<Ref>>();
        foreach (var comp in components)
        {
            foreach (var q in Copy(Safe(() => comp.ResourcesRequired)))
            {
                if (!usedBy.TryGetValue(q.ResourceId, out var list)) usedBy[q.ResourceId] = list = new();
                list.Add(new Ref { Id = comp.ComponentId, Name = Safe(() => comp.Name), Amount = Clean(q.Amount), Category = Safe(() => TextHelper.ResolveDescription(comp.Category)) ?? comp.Category.ToString() });
            }
        }

        // Races: growth resources and suitability per planet type.
        var growthFor = new Dictionary<int, List<Ref>>();
        foreach (var race in races)
        {
            var growth = new List<Ref>();
            foreach (var q in Copy(Safe(() => race.GrowthResources)))
            {
                growth.Add(new Ref { Id = q.ResourceId, Name = resourceName.GetValueOrDefault(q.ResourceId), Amount = Clean(q.Amount) });
                if (!growthFor.TryGetValue(q.ResourceId, out var list)) growthFor[q.ResourceId] = list = new();
                list.Add(new Ref { Id = race.RaceId, Name = Safe(() => race.Name) });
            }
            var suit = new List<RaceFitByType>();
            foreach (var ot in orbTypes)
            {
                float mod = Safe(() => race.GetOrbSuitabilityModifiers(ot.OrbTypeId));
                float min = Safe(() => race.GetOrbMinimumColonizationSuitability(ot.OrbTypeId));
                var def = c.OrbTypes.First(o => o.Id == ot.OrbTypeId);
                (def.Races ??= new()).Add(new RaceFit { Id = race.RaceId, Name = Safe(() => race.Name), Modifier = Clean(mod) ?? 0, Minimum = Clean(min) ?? 0 });
                if (mod != 0f || (min != 0.5f && min != 0f))
                {
                    suit.Add(new RaceFitByType { Id = ot.OrbTypeId, Name = orbTypeName.GetValueOrDefault(ot.OrbTypeId), Modifier = Clean(mod) ?? 0, Minimum = Clean(min) ?? 0 });
                }
            }
            c.Races.Add(new RaceDef
            {
                Id = race.RaceId,
                Name = Safe(() => race.Name),
                Description = Text(Safe(() => race.Description)),
                Playable = race.IsPlayable,
                Summary = Text(Safe(() => TextHelper.ResolveRaceSummary(race))),
                Characteristics = Copy(Safe(() => TextHelper.GenerateRaceCharacteristics(race)))
                    .Select(v => new[] { Text(v.Text), Text(v.Text2), Text(v.Text3) }).ToList(),
                Bonuses = Bonuses(Safe(() => race.Bonuses)),
                Features = Copy(Safe(() => race.FeatureExplanations)).Select(Text).Where(s => s != null).ToList(),
                GrowthResources = growth,
                Suitability = suit.OrderByDescending(s => s.Modifier).ToList(),
                PreferredGovernments = Copy(Safe(() => race.PreferredGovernmentIds)).Select(id => new Ref { Id = id, Name = governmentName.GetValueOrDefault(id) }).ToList(),
                AllowedGovernments = Copy(Safe(() => race.AllowableGovernmentIds)).Select(id => new Ref { Id = id, Name = governmentName.GetValueOrDefault(id) }).ToList(),
            });
        }

        foreach (var r in resources)
        {
            var cats = new List<string>();
            if (Safe(() => r.IsFuel)) cats.Add("Fuel");
            if (Safe(() => r.IsConstruction)) cats.Add("Construction");
            if (Safe(() => r.IsLuxury)) cats.Add("Luxury");
            c.Resources.Add(new ResourceDef
            {
                Id = r.ResourceId,
                Name = Safe(() => r.Name),
                Description = Text(Safe(() => r.Description)),
                Categories = cats,
                HighValue = Safe(() => r.IsHighValue),
                BaseCost = Clean(r.BaseCost),
                Bonuses = Bonuses(r.Bonuses),
                FoundOn = foundOn.GetValueOrDefault(r.ResourceId)?.OrderByDescending(x => x.Prevalence ?? 0).ToList(),
                UsedBy = usedBy.GetValueOrDefault(r.ResourceId)?.OrderBy(x => x.Category).ThenBy(x => x.Name).ToList(),
                GrowthFor = growthFor.GetValueOrDefault(r.ResourceId),
            });
        }

        foreach (var g in governments)
        {
            c.Governments.Add(new GovernmentDef
            {
                Id = g.GovernmentId,
                Name = Safe(() => g.Name),
                Description = Text(Safe(() => g.Description)),
                LeaderTitle = Text(g.LeaderTitle),
                Stability = Clean(g.Stability),
                CanColonize = g.CanColonize,
                SpecialMode = g.SpecialMode.ToString() == "Undefined" ? null : g.SpecialMode.ToString(),
                Bonuses = Bonuses(g.Bonuses),
                Features = Copy(Safe(() => g.FeatureExplanations)).Select(Text).Where(s => s != null).ToList(),
            });
        }

        // Research projects, and which bring each component (and at which level).
        var research = Copy(Galaxy.ResearchProjectsStatic);
        var componentName = components.GroupBy(x => (int)x.ComponentId).ToDictionary(g => g.Key, g => Safe(() => g.First().Name));
        var componentById = components.GroupBy(x => (int)x.ComponentId).ToDictionary(g => g.Key, g => g.First());
        var projectName = research.GroupBy(x => (int)x.ResearchProjectId).ToDictionary(g => g.Key, g => Text(g.First().Name));
        var empireProjects = Copy(Safe(() => empire.Research.Projects)).GroupBy(x => (int)x.ResearchProjectId).ToDictionary(g => g.Key, g => g.First());
        // A project's field: the bay its first component goes in (Weapons, Defenses, Engines…), else what else it brings.
        string Field(ResearchProjectDefinition project)
        {
            var first = Copy(Safe(() => project.Components)).FirstOrDefault();
            if (first != null && componentById.TryGetValue(first.ComponentId, out var def))
            {
                var bay = Safe(() => ComponentBay.ResolveBayTypeForComponentCategory(def.Category));
                return Text(Safe(() => TextHelper.ResolveDescription(bay))) ?? bay.ToString();
            }
            if (Copy(Safe(() => project.ShipHulls)).Count > 0) return "Ship hulls";
            if (Copy(Safe(() => project.PlanetaryFacilityIds)).Count > 0) return "Planetary facilities";
            if (Copy(Safe(() => project.ColonizationSuitabilityModifiers)).Count > 0 || Copy(Safe(() => project.MinimumColonizationSuitabilityModifiers)).Count > 0) return "Colonization";
            if (Copy(Safe(() => project.TroopTechs)).Count > 0) return "Troops";
            if (Copy(Safe(() => project.DiplomacyFactors)).Count > 0) return "Diplomacy";
            if (Copy(Safe(() => project.EmpireBonuses)).Count > 0) return "Empire bonuses";
            return "Other";
        }
        string Percent(float factor) => factor == 1f || factor == 0f || !float.IsFinite(factor) ? null : $"{(factor > 1 ? "+" : "")}{(factor - 1) * 100:0}%";
        var broughtBy = new Dictionary<int, List<Ref>>();
        foreach (var project in research)
        {
            var brings = new List<Ref>();
            foreach (var comp in Copy(Safe(() => project.Components)))
            {
                brings.Add(new Ref { Id = comp.ComponentId, Name = componentName.GetValueOrDefault(comp.ComponentId) ?? Safe(() => comp.Name), Amount = comp.Level });
                if (!broughtBy.TryGetValue(comp.ComponentId, out var list)) broughtBy[comp.ComponentId] = list = new();
                list.Add(new Ref { Id = project.ResearchProjectId, Name = Text(project.Name), Amount = comp.Level });
            }
            c.Research.Add(new ResearchDef
            {
                Id = project.ResearchProjectId,
                Name = Text(project.Name),
                Description = Text(project.Description),
                Size = Clean(project.Size),
                Components = brings.Count > 0 ? brings : null,
                Bonuses = Bonuses(Safe(() => project.EmpireBonuses)),
                Field = Field(project),
                Benefit = Text(Safe(() => empireProjects.GetValueOrDefault(project.ResearchProjectId)?.ResolveBenefitDescription(galaxy, "\n"))),
                Hulls = Copy(Safe(() => project.ShipHulls)).Select(h => new[] { h.Role.ToString(), h.Level.ToString(), Text(Safe(() => TextHelper.ResolveDescription(h.Role))) }).ToList() is { Count: > 0 } hl ? hl : null,
                Facilities = Copy(Safe(() => project.PlanetaryFacilityIds)).Select(x => (int)x).ToList() is { Count: > 0 } fl ? fl : null,
                Colonization = Copy(Safe(() => project.ColonizationSuitabilityModifiers)).Select(f => new Ref { Id = f.OrbTypeId, Name = orbTypeName.GetValueOrDefault(f.OrbTypeId), Amount = Clean(f.Factor), Category = "modifier" })
                    .Concat(Copy(Safe(() => project.MinimumColonizationSuitabilityModifiers)).Select(f => new Ref { Id = f.OrbTypeId, Name = orbTypeName.GetValueOrDefault(f.OrbTypeId), Amount = Clean(f.Factor), Category = "minimum" }))
                    .ToList() is { Count: > 0 } cl ? cl : null,
                Troops = Copy(Safe(() => project.TroopTechs)).Select(t =>
                {
                    var parts = new[] { ("attack", Percent(t.AttackStrengthFactor)), ("defense", Percent(t.DefendStrengthFactor)), ("recovery", Percent(t.RecoveryRateFactor)), ("maintenance", Percent(t.MaintenanceFactor)) }
                        .Where(x => x.Item2 != null).Select(x => $"{x.Item1} {x.Item2}");
                    return $"{Text(Safe(() => TextHelper.ResolveDescription(t.Type))) ?? t.Type.ToString()}: {string.Join(", ", parts)}";
                }).ToList() is { Count: > 0 } tl ? tl : null,
                Parents = Copy(Safe(() => project.ParentProjects)).Select(x => new Ref { Id = x.ResearchProjectId, Name = projectName.GetValueOrDefault(x.ResearchProjectId) }).ToList() is { Count: > 0 } pl ? pl : null,
                Prerequisites = Copy(Safe(() => project.PrerequisiteProjects)).Select(x => new Ref { Id = x.ResearchProjectId, Name = projectName.GetValueOrDefault(x.ResearchProjectId) }).ToList() is { Count: > 0 } ql ? ql : null,
            });
        }
        // Hulls (every race's) and planetary facilities, for the projects that bring them.
        var raceName = races.GroupBy(r => (int)r.RaceId).ToDictionary(g => g.Key, g => Safe(() => g.First().Name));
        foreach (var h in Copy(Galaxy.ShipHullsStatic))
        {
            List<string[]> bays = null;
            try
            {
                TextHelper.ResolveDescription(h.ComponentBays, h.EngineLimit, out string[] labels, out string[] values);
                bays = Enumerable.Range(0, Math.Min(labels?.Length ?? 0, values?.Length ?? 0)).Select(i => new[] { Text(labels[i]), Text(values[i]) }).Where(r => r[0] != null || r[1] != null).ToList();
            }
            catch (Exception e)
            {
                if (c.Hulls.Count == 0) notes.Add("hull bays: " + e.Message);
            }
            c.Hulls.Add(new HullDef
            {
                Id = h.ShipHullId,
                Name = Text(Safe(() => h.Name)),
                Description = Text(Safe(() => h.Description)) ?? Text(h.MarketingDescription),
                RaceId = h.RaceId,
                Race = raceName.GetValueOrDefault(h.RaceId),
                RoleId = h.Role.ToString(),
                Role = Text(Safe(() => TextHelper.ResolveDescription(h.Role))),
                Level = h.Level,
                Size = h.Size,
                MaximumSize = h.MaximumSize,
                EngineLimit = h.EngineLimit,
                BaseCost = Clean(h.BaseCost),
                Cargo = Clean(h.CargoCapacity),
                Armor = Clean(h.ArmorReactiveRating),
                IonDefense = Clean(h.IonDefense),
                Countermeasures = Clean(h.CountermeasuresBonus),
                Targeting = Clean(h.TargetingBonus),
                Stealth = Clean(h.Stealth),
                DamageReduction = Clean(h.DamageReduction),
                BuildSpeed = Clean(h.BuildSpeedFactor),
                BuildCost = Clean(h.BuildCostFactor),
                Bonuses = Bonuses(h.Bonuses),
                Resources = Copy(Safe(() => h.ResourcesRequired)).Select(q => new Ref { Id = q.ResourceId, Name = resourceName.GetValueOrDefault(q.ResourceId), Amount = Clean(q.Amount) }).ToList(),
                Bays = bays,
            });
        }
        foreach (var f in Copy(Galaxy.PlanetaryFacilitiesStatic))
        {
            c.Facilities.Add(new FacilityDef
            {
                Id = f.PlanetaryFacilityDefinitionId,
                Name = Text(Safe(() => f.Name)),
                Description = Text(Safe(() => f.Description)),
                Cost = Text(Safe(() => TextHelper.ResolveDescription(f.BuildCost, ", "))),
                Maintenance = Clean(f.MaintenanceCost),
                Bonuses = Bonuses(f.ItemBonuses),
                EmpireBonuses = Bonuses(f.EmpireBonuses),
                MaxPerEmpire = f.MaximumBuildCountPerEmpire,
                MaxPerGalaxy = f.MaximumBuildCountPerGalaxy,
            });
        }
        notes.Add($"hulls {c.Hulls.Count} (sample bays: {string.Join("; ", c.Hulls.FirstOrDefault(h => h.Bays?.Count > 0)?.Bays.Take(6).Select(b => b[0] + "=" + b[1]) ?? Array.Empty<string>())}), facilities {c.Facilities.Count} ({c.Facilities.Count(f => f.Description != null)} with a description); "
            + $"research fields: {string.Join(", ", c.Research.GroupBy(r => r.Field).Select(g => $"{g.Key}={g.Count()}"))}; benefit sample: {c.Research.FirstOrDefault(r => r.Benefit != null)?.Benefit?.Replace("\n", " | ")}");

        int statErrors = 0;
        List<string[]> Stats(ComponentStats stats)
        {
            if (stats == null) return null;
            try
            {
                TextHelper.ResolveDescription(stats, galaxy, out string[] labels, out string[] values, out float[] _, out List<int> _);
                var rows = new List<string[]>();
                for (int i = 0; i < Math.Min(labels?.Length ?? 0, values?.Length ?? 0); i++)
                {
                    if (!string.IsNullOrWhiteSpace(labels[i]) || !string.IsNullOrWhiteSpace(values[i])) rows.Add(new[] { Text(labels[i]), Text(values[i]) });
                }
                return rows.Count > 0 ? rows : null;
            }
            catch (Exception e)
            {
                if (statErrors++ < 3) notes.Add("component stats: " + e.Message);
                return null;
            }
        }
        foreach (var comp in components)
        {
            var levels = Copy(Safe(() => comp.Values));
            string cat = Safe(() => TextHelper.ResolveDescription(comp.Category)) ?? comp.Category.ToString();
            if (!c.ComponentCategories.ContainsKey(cat))
            {
                c.ComponentCategories[cat] = Text(Safe(() => ComponentDefinition.ResolveComponentCategoryDescription(comp.Category)));
            }
            c.Components.Add(new ComponentDef
            {
                Id = comp.ComponentId,
                Name = Safe(() => comp.Name),
                Description = Text(Safe(() => comp.Description)),
                Category = cat,
                Family = Text(comp.Family),
                Size = comp.Size,
                Price = Clean(comp.Price),
                FighterOnly = comp.IsFighterOnly,
                Bonuses = Bonuses(comp.Bonuses),
                Resources = Copy(Safe(() => comp.ResourcesRequired)).Select(q => new Ref { Id = q.ResourceId, Name = resourceName.GetValueOrDefault(q.ResourceId), Amount = Clean(q.Amount) }).ToList(),
                Stats = levels.Count > 0 ? Stats(levels[0]) : null,
                StatsMax = levels.Count > 1 ? Stats(levels[^1]) : null,
                Levels = levels.Count,
                Research = broughtBy.GetValueOrDefault(comp.ComponentId)?.OrderBy(x => x.Amount).ToList(),
            });
        }
        var withDescription = c.Components.Count(x => x.Description != null);
        notes.Add($"components: {c.Components.Count}, {withDescription} with a description, {c.Components.Count(x => x.Stats != null)} with stats; research projects {c.Research.Count}, {c.Research.Count(x => x.Description != null)} with a description");
        var sample = c.Components.FirstOrDefault(x => x.Stats != null);
        if (sample != null) notes.Add($"sample {sample.Name}: {string.Join("; ", sample.Stats.Take(12).Select(r => r[0] + "=" + r[1]))}; description '{sample.Description}'");

        // The Galactopedia as the game loaded it (with any mod's topics), when its dialog exists.
        var topics = Copy(Safe(() => DistantWorlds.UI.UserInterfaceController.GalactopediaDialog?.Topics));
        notes.Add($"Galactopedia dialog topics: {topics.Count} ({string.Join(", ", topics.GroupBy(t => t.Category).Select(g => $"{g.Key}={g.Count()}"))})");
        foreach (var t in topics)
        {
            string cat = t.Category switch
            {
                GalactopediaCategory.GameConcepts => "Concepts",
                GalactopediaCategory.GameScreens => "Screens",
                GalactopediaCategory.Hints => "Hints",
                _ => null,
            };
            if (cat == null || t.IsCategoryHeading || string.IsNullOrWhiteSpace(t.Text))
            {
                continue;
            }
            c.GameArticles.Add(new Article { Title = Text(t.Title), Category = cat, Text = t.Text, Related = Copy(t.RelatedTopics) is { Count: > 0 } rel ? rel : null });
        }

        c.Ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
        c.Notes = string.Join("; ", notes);
        return c;
    }

    private static List<string> Bonuses(BonusList bonuses)
    {
        var list = new List<string>();
        foreach (var b in Copy(bonuses))
        {
            string text = Safe(() => TextHelper.ResolveDescription(b));
            list.Add(Text(text) ?? $"{b.Type} {(b.Amount >= 0 ? "+" : "")}{b.Amount:0.##}");
        }
        return list.Count > 0 ? list : null;
    }

    private static string Text(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static double? Clean(float value) => float.IsFinite(value) ? Math.Round(value, 4) : null;

    // ---- Galactopedia articles ----

    /// <summary>
    /// The game's topics when it has them; the text files in data\Galactopedia otherwise, and to mend a topic
    /// whose text lost its quotes (the files mix UTF-8 and Windows-1252: a ’ read as UTF-8 comes out as �).
    /// </summary>
    private static void MergeArticles(Catalog c)
    {
        fileArticles ??= ReadFiles();
        var byTitle = fileArticles.GroupBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        if (c.GameArticles.Count(a => a.Category != "Hints") >= 10)
        {
            int mended = 0;
            foreach (var a in c.GameArticles)
            {
                if (a.Text.Contains('�') && byTitle.TryGetValue(a.Title ?? "", out var f))
                {
                    a.Text = f.Text;
                    mended++;
                }
            }
            c.Articles = c.GameArticles;
            c.ArticlesSource = $"game{(mended > 0 ? $", {mended} mended from the files" : "")}";
            if (!c.Articles.Any(a => a.Category == "Hints"))
            {
                c.Articles.AddRange(fileArticles.Where(a => a.Category == "Hints"));
            }
        }
        else
        {
            c.Articles = fileArticles;
            c.ArticlesSource = "files";
        }
    }

    private static List<Article> ReadFiles()
    {
        var list = new List<Article>();
        string data = Path.Combine(Path.GetDirectoryName(typeof(DWGame).Assembly.Location) ?? AppContext.BaseDirectory, "data");
        var pt = Translation();
        foreach (var (folder, cat) in new[] { ("GameConcepts", "Concepts"), ("GameScreens", "Screens") })
        {
            string dir = Path.Combine(data, "Galactopedia", folder);
            if (!Directory.Exists(dir))
            {
                continue;
            }
            foreach (string file in Directory.GetFiles(dir, "*.txt").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string title = Path.GetFileNameWithoutExtension(file);
                // The translation's article of the same name, when there is one; its title from its titles.json.
                string own = pt.Dir == null ? null : Path.Combine(pt.Dir, "Galactopedia", folder, Path.GetFileName(file));
                string text = Safe(() => Decode(File.ReadAllBytes(own != null && File.Exists(own) ? own : file)))?.Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    list.Add(new Article { Title = pt.Titles.TryGetValue(title, out string ptTitle) ? ptTitle : title, Category = cat, Text = text });
                }
            }
        }
        string hints = Path.Combine(data, "Hints_eng.txt");
        if (!File.Exists(hints)) hints = Path.Combine(data, "Hints.txt");
        if (File.Exists(hints))
        {
            int n = 0;
            foreach (string line in (Safe(() => Decode(File.ReadAllBytes(hints))) ?? "").Split('\n'))
            {
                string t = line.Trim();
                if (t.Length > 0)
                {
                    list.Add(new Article { Title = $"Hint {++n}", Category = "Hints", Text = pt.Hints.TryGetValue(t, out string ptHint) ? ptHint : t });
                }
            }
        }
        return list;
    }

    /// <summary>
    /// The Brazilian Portuguese translation mod (DW2PtBr), when it is loaded: its text folder, Galactopedia titles and
    /// hints. The game's own topics are translated by it only once the Galactopedia has been opened; until then the
    /// articles come from the files, so they are read from the translation too (its articles have the game's file
    /// names). Found by reflection (DW2PtBr.Core.ModDir), so nothing here depends on that mod being there.
    /// </summary>
    private static (string Dir, Dictionary<string, string> Titles, Dictionary<string, string> Hints) Translation()
    {
        var none = (Dir: (string)null, Titles: new Dictionary<string, string>(), Hints: new Dictionary<string, string>());
        try
        {
            var core = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "DW2PtBr")?.GetType("DW2PtBr.Core");
            string modDir = core?.GetProperty("ModDir", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as string;
            string dir = modDir == null ? null : Path.Combine(modDir, "text");
            if (dir == null || !Directory.Exists(Path.Combine(dir, "Galactopedia")))
            {
                return none;
            }
            static Dictionary<string, string> Map(string path) => File.Exists(path)
                ? (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new()).Where(kv => !kv.Key.StartsWith("_")).ToDictionary(kv => kv.Key, kv => kv.Value)
                : new Dictionary<string, string>();
            var result = (Dir: dir, Titles: Map(Path.Combine(dir, "Galactopedia", "titles.json")), Hints: Map(Path.Combine(dir, "Hints.json")));
            Log.Info($"Reference: Galactopedia files from the translation in {dir} ({result.Titles.Count} titles, {result.Hints.Count} hints)");
            return result;
        }
        catch (Exception e)
        {
            Log.Info("Reference: the translation's Galactopedia could not be read: " + e.Message);
            return none;
        }
    }

    /// <summary>UTF-8 when the bytes are valid UTF-8 (with or without BOM), Windows-1252 otherwise.</summary>
    internal static string Decode(byte[] bytes)
    {
        try
        {
            string s = new UTF8Encoding(false, true).GetString(bytes);
            return s.Length > 0 && s[0] == '﻿' ? s[1..] : s;
        }
        catch (DecoderFallbackException)
        {
            var sb = new StringBuilder(bytes.Length);
            foreach (byte b in bytes)
            {
                sb.Append(b is >= 0x80 and <= 0x9F ? Cp1252High[b - 0x80] : (char)b);
            }
            return sb.ToString();
        }
    }

    // Windows-1252 0x80..0x9F (the rest is Latin-1); undefined bytes stay as they are.
    private static readonly char[] Cp1252High =
    {
        '€', '\u0081', '‚', 'ƒ', '„', '…', '†', '‡', 'ˆ', '‰', 'Š', '‹', 'Œ', '\u008D', 'Ž', '\u008F',
        '\u0090', '‘', '’', '“', '”', '•', '–', '—', '˜', '™', 'š', '›', 'œ', '\u009D', 'ž', 'Ÿ',
    };
}
