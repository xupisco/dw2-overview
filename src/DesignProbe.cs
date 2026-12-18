using System.Reflection;
using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// Developer probe, GET /api/probe/design?name=part of a design name: what the game keeps ready about a design, to
/// match against its design screen (SHIP/BASE OVERVIEW, MOVEMENT, WEAPONS, DEFENSE, ENERGY, COMPLETE BONUSES) before a
/// page shows any of it. Design.Summary is a ShipSummary with ~140 ready values (speeds, shields, armor, weapons,
/// crew, energy...); a few numbers on that screen look computed (fuel range, the ratings), so the parameterless
/// ShipSummary.Calculate* methods are called too. One ship built from each design is shown beside it, to see
/// whether a ship's summary differs from its design's. 2026-12-18.
/// </summary>
internal static class DesignProbe
{
    private static readonly JsonSerializerOptions json = new() { WriteIndented = false };

    private static object Read(Func<object> read)
    {
        try
        {
            var v = read();
            return v is float f && !float.IsFinite(f) ? f.ToString() : v;
        }
        catch (Exception e)
        {
            return "error: " + (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message;
        }
    }

    /// <summary>Every field of the summary, by name; zeros left out to keep it readable.</summary>
    private static Dictionary<string, object> Fields(ShipSummary summary)
    {
        var result = new SortedDictionary<string, object>(StringComparer.Ordinal);
        if (summary == null)
        {
            return new Dictionary<string, object>();
        }
        foreach (var f in typeof(ShipSummary).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            var v = Read(() => f.GetValue(summary));
            if (v is float x && x == 0f || v is int i && i == 0 || v is short s && s == 0)
            {
                continue;
            }
            result[f.Name] = v;
        }
        return new Dictionary<string, object>(result);
    }

    /// <summary>The parameterless Calculate* / *Modified-free helpers of ShipSummary (fuel range, ratings).</summary>
    private static Dictionary<string, object> Calculated(ShipSummary summary)
    {
        var result = new Dictionary<string, object>();
        if (summary == null)
        {
            return result;
        }
        foreach (var m in typeof(ShipSummary).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                     .Where(m => m.GetParameters().Length == 0 && m.ReturnType != typeof(void)
                         && (m.Name.StartsWith("Calculate") || m.Name == "FuelUnitPerEnergyUnit")))
        {
            result[m.Name] = Read(() => m.Invoke(summary, null));
        }
        return result;
    }

    private static string Bonuses(BonusList list) => list == null ? null : Safe(() => TextHelper.ResolveDescription(list, " | ", true));

    /// <summary>The numbers of a hull (the CASCO section shows the hull's own values, the summary adds components).</summary>
    private static Dictionary<string, object> Numbers(object item)
    {
        var result = new SortedDictionary<string, object>(StringComparer.Ordinal);
        if (item == null)
        {
            return new Dictionary<string, object>();
        }
        foreach (var f in item.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(short) || f.FieldType == typeof(byte))
            {
                var v = Read(() => f.GetValue(item));
                if (!(v is float x && x == 0f || v is int i && i == 0 || v is short s && s == 0 || v is byte b && b == 0))
                {
                    result[f.Name] = v;
                }
            }
        }
        return new Dictionary<string, object>(result);
    }

    /// <summary>Attack and defense ratings with each candidate bonus list, to see which one gives the screen's numbers.</summary>
    private static Dictionary<string, object> Ratings(Galaxy galaxy, Empire empire, Design d, ShipHull hull, Ship ship)
    {
        var role = Safe(() => d.GetRole(galaxy));
        var weapons = d.Weapons;
        float fighters = d.Summary?.FighterCapacity ?? 0f;
        var both = new BonusList();
        foreach (var b in Copy(Safe(() => hull?.Bonuses))) both.Add(b);
        foreach (var b in Copy(Safe(() => empire.BonusesDerived))) both.Add(b);
        var lists = new List<(string, BonusList)>
        {
            ("none", new BonusList()), ("hull", hull?.Bonuses), ("empire", empire.BonusesDerived), ("hull+empire", both),
        };
        if (ship != null)
        {
            lists.Add(("shipComplete", Safe(() => ship.CalculateBonuses(true, empire))));
        }
        var result = new Dictionary<string, object>();
        foreach (var (name, list) in lists)
        {
            result[name] = new
            {
                attack = Read(() => d.Summary.CalculateAttack(empire, galaxy, role, weapons, list, true, fighters)),
                defense = Read(() => d.Summary.CalculateDefense(empire, galaxy, weapons, list, true, fighters)),
            };
        }
        return result;
    }

    /// <summary>
    /// A copy of the design recalculated with a bonus list (Design.Clone + ReDefine; the real design is not touched):
    /// the summary keeps no empire bonuses, the design screen seems to apply them.
    /// </summary>
    private static object Redefined(Galaxy galaxy, Empire empire, Design d, ShipHull hull, BonusList bonuses)
    {
        try
        {
            var copy = d.Clone(galaxy);
            copy.ReDefine(galaxy, empire, bonuses);
            float maintenance = float.NaN;
            var cost = Read(() => Design.CalculateCosts(galaxy, empire, copy, out maintenance));
            var before = Fields(d.Summary);
            var after = Fields(copy.Summary);
            var changed = after.Keys.Union(before.Keys)
                .Where(k => !Equals(before.GetValueOrDefault(k), after.GetValueOrDefault(k)))
                .ToDictionary(k => k, k => (object)new[] { before.GetValueOrDefault(k), after.GetValueOrDefault(k) });
            return new
            {
                buildCost = copy.BuildCost,
                maintenanceCost = copy.MaintenanceCost,
                calculateCosts = new { cost, maintenance = Read(() => maintenance) },
                ratings = Ratings(galaxy, empire, copy, hull, null),
                changed,
            };
        }
        catch (Exception e)
        {
            return "error: " + e.GetType().Name + ": " + e.Message;
        }
    }

    public static string Json(string nameQuery) => Json(nameQuery, null);

    public static string Json(string nameQuery, string shipQuery)
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            string q = (nameQuery ?? "").Trim();
            var ships = Copy(Safe(() => empire.Ships));
            string sq = (shipQuery ?? "").Trim();
            var designs = sq.Length > 0
                ? ships.Where(x => x != null && (Safe(() => x.Name) ?? "").Contains(sq, StringComparison.OrdinalIgnoreCase))
                    .Select(x => Safe(() => x.GetDesign()) ?? Safe(() => empire.Designs.GetById(x.DesignId))).Where(x => x != null)
                    .GroupBy(x => x.DesignId).Select(g => g.First()).Take(3).ToList()
                : Copy(Safe(() => empire.Designs))
                    .Where(d => d != null && (q.Length == 0 || (Safe(() => d.Name) ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)))
                    .Take(q.Length == 0 ? 5 : 3).ToList();
            var list = designs.Select(d =>
            {
                var ship = (sq.Length > 0 ? ships.FirstOrDefault(s => s != null && Safe(() => s.DesignId) == d.DesignId
                        && (Safe(() => s.Name) ?? "").Contains(sq, StringComparison.OrdinalIgnoreCase)) : null)
                    ?? ships.FirstOrDefault(s => s != null && Safe(() => s.DesignId) == d.DesignId);
                var hull = Safe(() => d.GetShipHull(galaxy));
                float maintenance = float.NaN;
                var costs = Read(() => Design.CalculateCosts(galaxy, empire, d, out maintenance));
                return new
                {
                    id = d.DesignId,
                    name = Safe(() => d.Name),
                    hull = Safe(() => d.GetShipHullName(galaxy)),
                    role = Read(() => d.GetRole(galaxy).ToString()),
                    buildCost = d.BuildCost,
                    maintenanceCost = d.MaintenanceCost,
                    calculateCosts = new { cost = costs, maintenance = Read(() => maintenance) },
                    hullNumbers = Numbers(hull),
                    hullBonuses = Bonuses(Safe(() => hull?.Bonuses)),
                    empireBonuses = Bonuses(Safe(() => empire.BonusesDerived)),
                    ratings = Ratings(galaxy, empire, d, hull, ship),
                    redefinedEmpire = Redefined(galaxy, empire, d, hull, Safe(() => empire.BonusesDerived)),
                    redefinedNone = Redefined(galaxy, empire, d, hull, new BonusList()),
                    components = Copy(Safe(() => d.Components))
                        .GroupBy(c => Safe(() => Galaxy.ComponentsStatic.FirstOrDefault(x => x != null && x.ComponentId == c.ComponentId)?.Name) ?? c.ComponentId.ToString())
                        .ToDictionary(g => g.Key, g => g.Count()),
                    summary = Fields(d.Summary),
                    calculated = Calculated(d.Summary),
                    ship = ship == null ? null : new
                    {
                        name = Safe(() => ship.Name),
                        summary = Fields(Safe(() => ship.Summary)),
                        calculated = Calculated(Safe(() => ship.Summary)),
                        maintenance = Read(() => ship.GetMaintenanceCost()),
                        maintenanceBonus = Read(() => ship.MaintenanceBonusComplete()),
                        bonusesComplete = Bonuses(Safe(() => ship.CalculateBonuses(true, empire))),
                        bonusesNoEmpire = Bonuses(Safe(() => ship.CalculateBonuses(false, empire))),
                    },
                };
            }).ToList();
            Log.Info($"Design probe: query \"{q}\", {list.Count} designs.");
            return new { loaded = true, designs = list };
        }, 5000);
        return result == null ? "{\"loaded\":false,\"busy\":true}" : JsonSerializer.Serialize(result, json);
    }

    // ---- The design screen itself: what it hands UserInterfaceHelper.DrawShipSummary (the right column), kept from
    // the last call, to compare with /api/design (GET /api/probe/designscreen). The prefix only keeps references.
    private static Design screenDesign;
    private static ShipSummary screenSummary;
    private static WeaponList screenWeapons;
    private static BonusList screenBonuses;
    private static ResourceQuantityList screenResources;
    private static bool screenIsDesign;
    private static DateTime screenAt;

    public static void Install(Harmony harmony)
    {
        // Several overloads: the design screen's is the one that takes the Design.
        var method = typeof(UserInterfaceHelper).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .First(m => m.Name == nameof(UserInterfaceHelper.DrawShipSummary) && m.GetParameters().Any(p => p.ParameterType == typeof(Design)));
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(DesignProbe), nameof(DrawShipSummaryPrefix)));
    }

    private static void DrawShipSummaryPrefix(Design design, ShipSummary summary, WeaponList weapons, BonusList bonuses, ResourceQuantityList resources, bool isDesign)
    {
        screenDesign = design;
        screenSummary = summary;
        screenWeapons = weapons;
        screenBonuses = bonuses;
        screenResources = resources;
        screenIsDesign = isDesign;
        screenAt = DateTime.UtcNow;
    }

    public static string ScreenJson()
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            var d = screenDesign;
            if (galaxy == null || empire == null || d == null || screenSummary == null)
            {
                return (object)new { seen = false };
            }
            var hull = Safe(() => d.GetShipHull(galaxy));
            var (copy, _) = DesignView.Recalculated(galaxy, empire, d, hull);
            var screen = Fields(screenSummary);
            var ours = Fields(copy.Summary);
            var stored = Fields(d.Summary);
            var diff = screen.Keys.Union(ours.Keys)
                .Where(k => !Equals(screen.GetValueOrDefault(k), ours.GetValueOrDefault(k)))
                .ToDictionary(k => k, k => (object)new { screen = screen.GetValueOrDefault(k), ours = ours.GetValueOrDefault(k), stored = stored.GetValueOrDefault(k) });
            float ion = 0f, ionOurs = 0f;
            return new
            {
                seen = true,
                ago = (DateTime.UtcNow - screenAt).TotalSeconds,
                isDesign = screenIsDesign,
                id = d.DesignId,
                name = Safe(() => d.Name),
                sameObjectAsEmpireDesign = ReferenceEquals(d, Safe(() => empire.Designs.GetById(d.DesignId))),
                sameSummaryAsDesign = ReferenceEquals(screenSummary, d.Summary),
                diff,
                weapons = new
                {
                    screenCount = Copy(screenWeapons).Count,
                    oursCount = Copy(copy.Weapons).Count,
                    screenMaxEnergy = Read(() => screenWeapons.MaximumEnergyUsage),
                    oursMaxEnergy = Read(() => copy.Weapons.MaximumEnergyUsage),
                    screenLongest = Read(() => screenWeapons.GetLongestRange(out ion)),
                    oursLongest = Read(() => copy.Weapons.GetLongestRange(out ionOurs)),
                    screenList = Copy(screenWeapons).Select(w => new { w.ComponentId, w.Range, w.InterceptRange, w.Damage, w.FireRate, w.EnergyPerShot }).ToList(),
                    oursList = Copy(copy.Weapons).Select(w => new { w.ComponentId, w.Range, w.InterceptRange, w.Damage, w.FireRate, w.EnergyPerShot }).ToList(),
                },
                bonuses = Bonuses(screenBonuses),
                bonusTypes = Copy(screenBonuses).Select(b => b.Type + " " + b.Amount + " " + b.AppliesTo).ToList(),
                resources = Copy(screenResources).Select(q => new { q.ResourceId, q.Amount }).ToList(),
            };
        }, 5000);
        return result == null ? "{\"seen\":false,\"busy\":true}" : JsonSerializer.Serialize(result, json);
    }
}
