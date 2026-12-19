using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// One of our designs as the game's design screen shows it (its right column: overview, movement, weapons, defense,
/// energy, hull, complete bonuses, rating), for the page's design modal (/api/design?id=). Design.Summary keeps the
/// hull's bonuses but not the empire's; the screen's numbers are a copy of the design recalculated with both
/// (Design.Clone + ReDefine with hull.Bonuses + empire.BonusesDerived), checked on Battleaxe and SSP-17
/// (FINDINGS, "Projetos"). The real design is not touched. Read on demand.
/// </summary>
internal static class DesignView
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly HashSet<int> logged = new();

    public static string Json(int designId)
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            var design = Safe(() => empire.Designs.GetById(designId)) ?? Safe(() => galaxy.Designs.GetById(designId));
            return design == null ? new { loaded = true, missing = true } : Build(galaxy, empire, design);
        }, 3000);
        return result == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(result, json);
    }

    private static object Build(Galaxy galaxy, Empire empire, Design design)
    {
        var hull = Safe(() => design.GetShipHull(galaxy));
        var role = Safe(() => design.GetRole(galaxy));
        string hullName = Safe(() => hull?.Name) ?? Safe(() => design.GetShipHullName(galaxy));

        var (copy, both) = Recalculated(galaxy, empire, design, hull);
        var s = copy.Summary ?? design.Summary;
        if (s == null)
        {
            return new { loaded = true, missing = true };
        }
        var weapons = copy.Weapons ?? design.Weapons;

        bool isBase = Safe(() => Galaxy.CheckRoleIsBase(role));
        bool military = Safe(() => Galaxy.CheckRoleIsMilitary(role));
        bool moves = !isBase && s.TopSpeed > 0f;
        int inService = Copy(Safe(() => empire.Ships)).Count(x => Safe(() => x.DesignId) == design.DesignId);

        // Weapons, one row per component (Weapon: its range, damage per shot and fire rate after the empire's tech).
        var weaponRows = Copy(weapons)
            .GroupBy(w => w.ComponentId)
            .Select(g =>
            {
                var w = g.First();
                var comp = Safe(() => w.Component);
                return new
                {
                    id = (int)w.ComponentId,
                    name = Safe(() => comp?.Name) ?? Name(w.ComponentId),
                    count = g.Count(),
                    kind = Kind(w),
                    range = Num(w.Range > 0f ? w.Range : w.InterceptRange),
                    interceptRange = w.InterceptRange > 0f ? Num(w.InterceptRange) : null,
                    damage = Num(w.Damage),
                    fireRate = Num(w.FireRate),
                };
            })
            .ToList();

        // The hull's own values (its CASCO block) and its bonuses.
        var hullBonuses = BonusRows(Safe(() => hull?.Bonuses), null);
        var completeList = Complete(galaxy, empire, hull, hullName, s, weaponRows.Count > 0, isBase, military, role);
        var complete = BonusRows(completeList, null);
        float tradeIncome = Copy(completeList).Where(b => b.Type == BonusType.TradeIncome).Sum(b => b.Amount);

        // Grouped by the hull bay each sits in (General, Engine, Weapon, Defense, Sensor, Hangar), in the game's order,
        // with the colour the design screen gives that bay type.
        var bayTypes = new Dictionary<byte, ComponentBayType>();
        foreach (var bay in Copy(Safe(() => hull?.ComponentBays)))
        {
            bayTypes[bay.ComponentBayId] = bay.Type;
        }
        var components = Copy(Safe(() => design.Components))
            .Select((c, i) => (c, i, bay: bayTypes.TryGetValue(c.ComponentBayId, out var t) ? t : ComponentBayType.Undefined))
            .GroupBy(x => (x.bay, x.c.ComponentId))
            .OrderBy(g => g.Key.bay == ComponentBayType.Undefined ? 99 : (int)g.Key.bay)
            .ThenBy(g => g.Min(x => x.i))
            .Select(g => new
            {
                id = (int)g.Key.ComponentId,
                name = Name(g.Key.ComponentId),
                count = g.Count(),
                bay = g.Key.bay == ComponentBayType.Undefined ? null : g.Key.bay.ToString(),
            })
            .ToList();
        var bayColors = components.Where(c => c.bay != null).Select(c => c.bay).Distinct()
            .ToDictionary(b => b, b => Safe(() => Hex(ColorHelper.GetComponentBayTypeColor(Enum.Parse<ComponentBayType>(b)))));

        float maintenanceCost = Safe(() => copy.MaintenanceCost);
        var result = new
        {
            loaded = true,
            id = design.DesignId,
            name = Safe(() => design.Name),
            hull = hullName,
            role = role.ToString(),
            roleText = Safe(() => TextHelper.ResolveDescription(role)),
            isBase,
            obsolete = design.Obsolete ? true : (bool?)null,
            inService,
            overview = new
            {
                size = Num(s.Size),
                sizeMax = Num(Safe(() => hull?.MaximumSize) ?? 0),
                hullSize = Num(s.HullSize),
                crew = Num(s.CrewRequired),
                crewMax = Num(s.CrewCapacity),
                cost = Num(copy.BuildCost),
                maintenance = Num(maintenanceCost / (1f + s.MaintenanceSavings)),
                maintenanceSavings = Num(s.MaintenanceSavings),
            },
            rating = new
            {
                attack = Num(Safe(() => s.CalculateAttack(empire, galaxy, role, weapons, both, true, s.FighterCapacity))),
                defense = Num(Safe(() => s.CalculateDefense(empire, galaxy, weapons, both, true, s.FighterCapacity))),
                speed = Num(Safe(() => s.CalculateSpeedManeuvering())),
                scanners = Num(Safe(() => s.CalculateScanners())),
            },
            movement = moves ? new
            {
                cruise = Num(s.CruiseSpeed),
                sprint = Num(s.TopSpeed),
                hyper = Num(s.HyperDriveSpeed),
                cruiseEnergy = Num(s.CruiseSpeedEnergyUsage),
                sprintEnergy = Num(s.TopSpeedEnergyUsage),
                hyperEnergy = Num(s.HyperDriveEnergyUsage),
                turnRate = Num(s.TurnRate * 180f / MathF.PI),
                acceleration = Num(s.AccelerationRate),
                jumpInitiation = Num(s.HyperDriveJumpInitiationTime),
                blockingInsulation = Num(s.HyperDriveBlockingInsulation),
                jumpRange = Num(s.HyperDriveJumpRange),
                jumpAccuracy = Num(s.HyperDriveJumpAccuracy),
                fuelRange = Num(Safe(() => s.CalculateMaximumFuelRange())),
                fuelCapacity = Num(s.FuelCapacity),
            } : null,
            weapons = weaponRows.Count > 0 ? new
            {
                range = Num(s.WeaponLongestRange),
                shortest = Num(s.WeaponShortestRange),
                pointDefenseRange = Num(s.WeaponPointDefenseRange),
                bombardMin = Num(s.WeaponBombardRangeMinimum),
                bombardMax = Num(s.WeaponBombardRangeMaximum),
                bombardPower = Num(s.WeaponBombardPower),
                maxEnergy = Num(Safe(() => weapons.MaximumEnergyUsage)),
                dpsZero = Num(s.WeaponDamageRateZeroRange),
                dpsMax = Num(s.WeaponDamageRateLongestRange),
                firepower = Num(s.WeaponFirepower),
                assault = s.AssaultStrength > 0f ? Num(s.AssaultStrength) : null,
                list = weaponRows,
                profile = Profile(weapons, s),
            } : null,
            defense = new
            {
                shields = Num(s.ShieldCapacity),
                shieldRecharge = Num(s.ShieldRechargeRate),
                shieldEnergy = Num(s.ShieldRechargeEnergyUsage),
                damageReduction = Num(s.DamageReduction),
                repair = Num(s.DamageRepairRate),
                armor = Num(s.ArmorStrength),
                armorReactive = Num(s.ArmorReactive),
                ionDefense = Num(s.IonDefense),
                targeting = Num(s.SensorTargetting),
                countermeasures = Num(s.SensorCountermeasures),
            },
            energy = new
            {
                collection = Num(s.EnergyCollection),
                storage = Num(s.ReactorEnergyStorageCapacity),
                output = Num(s.ReactorEnergyOutputPerSecond),
                staticUse = Num(s.StaticEnergyConsumption),
                engines = moves ? Num(s.TopSpeedEnergyUsage) : null,
                shields = Num(s.ShieldRechargeEnergyUsage),
                weapons = Num(Safe(() => weapons?.MaximumEnergyUsage) ?? 0f),
            },
            hullInfo = hull == null ? null : new
            {
                reactive = Num(hull.ArmorReactiveRating),
                ionDefense = Num(hull.IonDefense),
                countermeasures = Num(hull.CountermeasuresBonus),
                targeting = Num(hull.TargetingBonus),
                buildSpeed = hull.BuildSpeedFactor != 1f ? Num(hull.BuildSpeedFactor - 1f) : null,
                buildCost = hull.BuildCostFactor != 1f ? Num(hull.BuildCostFactor - 1f) : null,
                bonuses = hullBonuses,
            },
            bonuses = complete,
            services = Services(s, tradeIncome),
            sensors = new
            {
                longRange = Num(s.ScannerLongRange),
                longRangePower = Num(s.ScannerLongRangePower),
                jumpTracking = Num(s.ScannerJumpTrackingChance),
                jamming = Num(s.ScannerJammingPower),
                exploration = Num(s.ScannerExplorationRange),
                trace = Num(s.ScannerTraceRange),
            },
            fighters = s.FighterCapacity > 0f ? new
            {
                capacity = Num(s.FighterCapacity),
                buildRate = Num(s.FighterBayBuildRate),
                repairRate = Num(s.FighterBayRepairRate),
            } : null,
            resources = Copy(Safe(() => copy.ResourcesRequired ?? design.ResourcesRequired))
                .Where(q => q.Amount > 0f)
                .Select(q => new
                {
                    id = (int)q.ResourceId,
                    name = Safe(() => Galaxy.ResourcesStatic.FirstOrDefault(r => r != null && r.ResourceId == q.ResourceId)?.Name) ?? q.ResourceId.ToString(),
                    amount = Num(q.Amount),
                })
                .OrderByDescending(q => q.amount)
                .ToList(),
            components,
            bayColors,
        };
        if (logged.Add(design.DesignId))
        {
            Log.Info($"Design {design.Name} ({hullName}, {role}): attack {result.rating.attack}, defense {result.rating.defense}, " +
                $"maintenance {result.overview.maintenance}, {weaponRows.Count} weapon kinds, {complete.Count} bonuses, {components.Count} component kinds.");
        }
        return result;
    }

    /// <summary>A copy of the design recalculated with the hull's and the empire's bonuses (what the screen applies).</summary>
    internal static (Design copy, BonusList bonuses) Recalculated(Galaxy galaxy, Empire empire, Design design, ShipHull hull)
    {
        // Summed by type: BonusList keeps one bonus per type, and Add threw "An item with the same key has already been
        // added" when the hull and the empire both had one (design 7, key 77; the modal fell to "needs the newer mod",
        // 2026-12-19). The same merge as Complete.
        var both = new BonusList();
        Safe(() => { if (hull?.Bonuses != null) both.AddAdditiveRangeNewInstance(hull.Bonuses, Safe(() => hull.Name)); return true; });
        Safe(() => { if (empire.BonusesDerived != null) both.AddAdditiveRangeNewInstance(empire.BonusesDerived); return true; });
        var copy = Safe(() =>
        {
            var c = design.Clone(galaxy);
            c.ReDefine(galaxy, empire, both);
            return c;
        }) ?? design;
        return (copy, both);
    }

    private static string Kind(Weapon w) => (Safe(() => w.Component?.Category) ?? ComponentCategory.Undefined) switch
    {
        ComponentCategory.WeaponIntercept => "pd",
        ComponentCategory.WeaponBombard => "bombard",
        ComponentCategory.WeaponIon => "ion",
        ComponentCategory.WeaponArea => "area",
        ComponentCategory.WeaponPsychic => "psychic",
        ComponentCategory.TractorBeam => "tractor",
        ComponentCategory.AssaultPod => "assault",
        _ => w.IsAssaultPod ? "assault" : "standard",
    };

    private const int ProfilePoints = 32;

    /// <summary>
    /// Damage per second against distance, as the design screen's weapons chart draws it (a band that thins as the
    /// damage falls with range): the game's WeaponList.GetDamageRateAtRange for the weapons of each kind, at
    /// ProfilePoints distances from 0 to the longest range; "bombard" is every weapon's bombard damage.
    /// </summary>
    private static object Profile(WeaponList weapons, ShipSummary s)
    {
        var all = Copy(weapons);
        float max = 0f;
        foreach (var w in all)
        {
            max = Math.Max(max, Math.Max(w.Range, w.InterceptRange));
        }
        max = Math.Max(max, s.WeaponBombardRangeMaximum);
        if (all.Count == 0 || max <= 0f)
        {
            return null;
        }
        float energy = s.ReactorEnergyOutputPerSecond;
        var result = new Dictionary<string, List<double?>>();
        void Sample(string key, WeaponList list, bool bombard)
        {
            var points = new List<double?>();
            bool any = false;
            for (int i = 0; i < ProfilePoints; i++)
            {
                float range = max * i / (ProfilePoints - 1);
                float v = Safe(() => list.GetDamageRateAtRange(range, energy, bombard));
                any |= v > 0f;
                points.Add(Num(v));
            }
            if (any)
            {
                result[key] = points;
            }
        }
        foreach (var g in all.GroupBy(Kind))
        {
            var list = new WeaponList();
            foreach (var w in g) list.Add(w);
            Sample(g.Key, list, false);
        }
        if (s.WeaponBombardPower > 0f)
        {
            Sample("bombardment", weapons, true);
        }
        return result.Count == 0 ? null : new { max = Num(max), series = result };
    }

    private static string Hex(Stride.Core.Mathematics.Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static string Name(short componentId) =>
        Safe(() => Galaxy.ComponentsStatic.FirstOrDefault(x => x != null && x.ComponentId == componentId)?.Name) ?? componentId.ToString();

    /// <summary>
    /// The "Complete Bonuses" list: the hull's and the empire's bonuses of the kinds that touch ships
    /// (Bonus.ShipRelatedTypes), kept only when the design has what they act on. The game's own filter is not
    /// readable; this one gives the screen's list for Battleaxe and SSP-17 (FINDINGS, "Projetos").
    /// </summary>
    private static BonusList Complete(Galaxy galaxy, Empire empire, ShipHull hull, string hullName, ShipSummary s,
        bool armed, bool isBase, bool military, ShipRole role)
    {
        var merged = new BonusList();
        Safe(() => { if (hull?.Bonuses != null) merged.AddAdditiveRangeNewInstance(hull.Bonuses, hullName); return true; });
        Safe(() => { if (empire.BonusesDerived != null) merged.AddAdditiveRangeNewInstance(empire.BonusesDerived); return true; });
        bool civilian = !isBase && !military;
        bool moves = !isBase && s.TopSpeed > 0f;
        bool Keeps(BonusType t) => t switch
        {
            BonusType.Targeting or BonusType.Countermeasures or BonusType.DamageControl or BonusType.RepairRate
                or BonusType.ShipEnergyUsage or BonusType.ShipMaintenanceAll => true,
            BonusType.ShipMaintenanceMilitary => military && !isBase,
            BonusType.ShipMaintenanceCivilian => civilian,
            BonusType.ShipMaintenanceBases => isBase,
            BonusType.ShipSpeed or BonusType.ShipManeuvering => moves,
            BonusType.HyperjumpSpeed or BonusType.HyperDriveJumpAccuracy => s.HyperDriveSpeed > 0f,
            BonusType.WeaponsDamage or BonusType.WeaponsRange => armed,
            BonusType.BombardmentDamage => s.WeaponBombardPower > 0f,
            BonusType.ShieldRechargeRate => s.ShieldCapacity > 0f,
            BonusType.ArmorStrength => s.ArmorStrength > 0f,
            BonusType.BoardingAssault => s.AssaultStrength > 0f,
            BonusType.BoardingDefense => s.AssaultDefense > 0f,
            BonusType.MiningRate => s.MiningExtractionRate > 0f,
            BonusType.ConstructionSpeedAllShips => s.ConstructionYardCount > 0,
            BonusType.ConstructionSpeedMilitary => !civilian || s.ConstructionYardCount > 0,
            BonusType.ResearchAll => s.Research > 0f,
            BonusType.TradeIncome => s.TradeBonuses > 0f,
            BonusType.ScannerRange => s.ScannerLongRange > 0f,
            BonusType.ScanExplorationTimeReduction or BonusType.ScanSurveyTimeReduction => s.ScannerExplorationRange > 0f,
            BonusType.ScanFocusing or BonusType.ScanEvasion => true,
            BonusType.PsychicTargeting or BonusType.PsychicCountermeasures => s.WeaponPsychicDamage > 0f || s.WeaponPsychicControl > 0f,
            BonusType.PsychicDefense => s.PsychicDefense > 0f,
            _ => false,
        };
        var list = new BonusList();
        foreach (var b in Copy(merged))
        {
            if (b.Amount != 0f && Bonus.ShipRelatedTypes.Contains(b.Type) && Keeps(b.Type))
            {
                list.Add(b);
            }
        }
        return list;
    }

    /// <summary>Each bonus as the game writes it ("+10%", "Targeting"), with where it comes from for a tooltip.</summary>
    private static List<object> BonusRows(BonusList list, string _)
    {
        var rows = new List<object>();
        foreach (var b in Copy(list))
        {
            if (b.Amount == 0f)
            {
                continue;
            }
            var one = new BonusList { b };
            string[] labels = null, values = null;
            float[] amounts = null;
            Safe(() => { TextHelper.ResolveDescription(one, out labels, out values, out amounts); return true; });
            string label = labels?.FirstOrDefault();
            string value = values?.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(label))
            {
                // Fallback: "+10% Targeting" as one string.
                string text = Safe(() => TextHelper.ResolveDescription(one, "", false));
                label = text;
                value = null;
            }
            string sources = Safe(() => TextHelper.ResolveDescription(one, "", true));
            rows.Add(new
            {
                type = b.Type.ToString(),
                label = label?.Trim(),
                value = value?.Trim(),
                amount = Num(b.Amount),
                sources = sources != null && sources.Contains('(') ? sources.Trim() : null,
            });
        }
        return rows;
    }

    /// <summary>What the design does besides fighting and moving; only what it has.</summary>
    private static object Services(ShipSummary s, float tradeIncome)
    {
        var d = new Dictionary<string, double?>();
        void Add(string key, float v)
        {
            if (v > 0f && float.IsFinite(v))
            {
                d[key] = Num(v);
            }
        }
        Add("medical", s.MedicalCapacity);
        Add("recreation", s.RecreationCapacity);
        Add("research", s.Research);
        Add("cargo", s.CargoCapacity);
        Add("passengers", s.PassengerCapacity);
        Add("troops", s.TroopCapacity);
        Add("fighters", s.FighterCapacity);
        Add("dockingBays", s.DockingBayCount);
        Add("constructionYards", s.ConstructionYardCount);
        Add("constructionSpeed", s.ConstructionYardCount > 0 ? s.ConstructionBuildSpeed : 0f);
        Add("repairSpeed", s.ConstructionYardCount > 0 ? s.ConstructionRepairSpeed : 0f);
        // The screen shows the trade bonus with the empire's Trade Income on top (SSP-17 v2: 0.334 x 1.113 = 37%).
        Add("tradeBonus", s.TradeBonuses * (1f + tradeIncome));
        Add("miningRange", s.MiningRangeAsteroid);
        Add("fuelTransferRange", s.RemoteFuelTransferRange);
        Add("mining", s.MiningExtractionRate);
        Add("colonists", s.ColonizationPopulationAmount);
        Add("assault", s.AssaultStrength);
        Add("tractor", s.TractorBeamPower);
        Add("hyperDeny", s.HyperDenyRange);
        Add("scannerLongRange", s.ScannerLongRange);
        Add("scannerExploration", s.ScannerExplorationRange);
        Add("energyToFuel", s.EnergyFuelProductionRate);
        Add("fuelTransfer", s.RemoteFuelTransferRate);
        return d.Count > 0 ? d : null;
    }

    private static double? Num(float value) => float.IsFinite(value) && Math.Abs(value) < 1e12f ? Math.Round(value, 4) : null;
}
