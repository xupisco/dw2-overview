using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Galaxy tab: the star systems the empire knows and, per system, the planets, moons and asteroids it has
/// explored, with who holds them and what is known there. Everything goes through the empire's own knowledge
/// (VisibilityMap, ExplorationMap, known colonies and bases), so the page shows no more than the game's map.
/// Both reads run on the game thread (Commands.OnGameThread), only when the page asks.
/// </summary>
internal static class GalaxyView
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
    private static bool listLogged;
    private static readonly HashSet<int> systemLogged = new();

    // ---- The list: every known system, for the map ----

    /// <summary>GET /api/galaxy: the known systems (position, owner as far as the empire knows, own presence) and the known orbs' names for the search.</summary>
    public static string ListJson()
    {
        lock (gate)
        {
            if (cachedJson != null && (DateTime.UtcNow - cachedAt).TotalSeconds < 4)
            {
                return cachedJson;
            }
        }
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            return galaxy == null || empire == null ? null : BuildList(galaxy, empire);
        }, 3000);
        if (result == null)
        {
            return "{\"loaded\":false,\"systems\":[]}";
        }
        string text = JsonSerializer.Serialize(result, json);
        lock (gate)
        {
            cachedJson = text;
            cachedAt = DateTime.UtcNow;
        }
        return text;
    }

    private static object BuildList(Galaxy galaxy, Empire empire)
    {
        var sw = Stopwatch.StartNew();
        var vis = Safe(() => empire.VisibilityMap);
        var map = Safe(() => empire.ExplorationMap);
        var empires = EmpireTable(galaxy, empire);
        var all = Copy(Safe(() => galaxy.Systems?.Values));
        var knownIds = new HashSet<int>(Copy(Safe(() => vis?.GetKnownSystems(galaxy))).Select(s => s.SystemId));

        // Own presence per system: colonies and bases.
        var ownColonies = new Dictionary<int, int>();
        foreach (var orb in Copy(empire.Colonies))
        {
            int sid = Safe(() => orb.GetSystemId(galaxy));
            ownColonies[sid] = ownColonies.GetValueOrDefault(sid) + 1;
        }
        var ownBases = new Dictionary<int, int>();
        foreach (var ship in Copy(empire.Ships))
        {
            if (!ship.IsBase)
            {
                continue;
            }
            int sid = Safe(() => ship.GetSystemId(galaxy));
            ownBases[sid] = ownBases.GetValueOrDefault(sid) + 1;
        }
        var dangerous = new HashSet<int>(Copy(Safe(() => empire.DangerousSystems)).Select(s => s.SystemId));

        // The War mode: battles of the mod's log and the ones going on, own colonies under attack, and enemy fleets
        // the empire knows are coming (Empire.IncomingEnemyFleets: fleet, target, target system).
        long nowDate = Safe(() => galaxy.StarDate);
        var war = new Dictionary<int, WarRow>();
        WarRow WarAt(int sid) => war.TryGetValue(sid, out var w) ? w : war[sid] = new WarRow();
        foreach (var r in Follow.Records)
        {
            var w = WarAt(r.SystemId);
            w.Battles++;
            if (r.End >= (w.LastDate ?? long.MinValue))
            {
                w.LastDate = r.End;
                w.Last = Safe(() => TextHelper.ResolveStarDateDescription(r.Start));
            }
            w.OursLost += r.Ours.Lost;
            w.TheirsLost += r.Theirs.Lost;
        }
        foreach (int sid in Follow.ActiveSystems)
        {
            WarAt(sid).Live = true;
        }
        foreach (var orb in Copy(empire.Colonies))
        {
            int attackers = Safe(() => orb.Colony?.Attackers?.Count ?? 0);
            if (attackers > 0)
            {
                WarAt(Safe(() => orb.GetSystemId(galaxy))).Attacked++;
            }
        }
        foreach (var incoming in Copy(Safe(() => empire.IncomingEnemyFleets)))
        {
            if (incoming?.Fleet == null)
            {
                continue;
            }
            int sid = incoming.TargetSystemId >= 0 ? incoming.TargetSystemId : Safe(() => incoming.Target?.GetSystemId(galaxy) ?? -1);
            if (sid < 0)
            {
                continue;
            }
            var w = WarAt(sid);
            w.Incoming++;
            float str = Safe(() => incoming.Fleet.StrengthCached);
            w.IncomingStrength += float.IsFinite(str) ? Math.Round(str) : 0;
            string who = Safe(() => incoming.Fleet.Empire.Resolve(galaxy)?.Name);
            if (who != null && (w.From == null || !w.From.Contains(who)))
            {
                (w.From ??= new List<string>()).Add(who);
            }
        }
        if (!warLogged && war.Count > 0)
        {
            warLogged = true;
            Log.Info($"Galaxy war: {war.Count} systems; incoming fleets {war.Values.Sum(w => w.Incoming)}, colonies attacked {war.Values.Sum(w => w.Attacked)}, battle systems {war.Values.Count(w => w.Battles > 0)}, live {war.Values.Count(w => w.Live)}");
        }

        // For the map's modes. Where the empire mines (its colonies, finished mining stations, mining ships' targets);
        // the colonies it knows of (a planet with one is not free to colonize); its own ships per system by what they
        // do, and how many are damaged.
        var minedOrbs = new HashSet<int>(Copy(empire.Colonies).Select(o => o.OrbId));
        var routes = new Dictionary<(int, int), int>();
        var shipStats = new Dictionary<int, Dictionary<string, int>>();
        foreach (var ship in Copy(empire.Ships))
        {
            if (ship.IsBase)
            {
                if (ship.Role.ToString().Contains("Mining") && ship.Parent.Type == ItemType.Orb && Safe(() => ship.ConstructionLevel) >= 1f)
                {
                    minedOrbs.Add(ship.Parent.Id);
                }
                continue;
            }
            var mission = Safe(() => ship.Mission);
            if (mission != null && (mission.Type == ShipMissionType.Mine || mission.Type == ShipMissionType.MineLoad) && Safe(() => mission.PrimaryTarget.Resolve(galaxy)) is Orb minedAt)
            {
                minedOrbs.Add(minedAt.OrbId);
            }
            // Supply routes: the leg a freighter or mining ship is flying now, from one system to another.
            var role = ship.Role;
            if (mission != null && (role is ShipRole.FreighterSmall or ShipRole.FreighterMedium or ShipRole.FreighterLarge or ShipRole.MiningShip)
                && Safe(() => mission.GetCurrentTarget(galaxy)) is StellarObject to)
            {
                int from = Safe(() => ship.GetSystemId(galaxy, true)), dest = Safe(() => to.GetSystemId(galaxy, true));
                if (from >= 0 && dest >= 0 && from != dest)
                {
                    routes[(from, dest)] = routes.GetValueOrDefault((from, dest)) + 1;
                }
            }
            int sid = Safe(() => ship.GetSystemId(galaxy));
            if (sid < 0)
            {
                continue;
            }
            string m = Views.MissionName(ship) ?? "";
            string what = Safe(() => ship.Fleet) != null ? "fleet"
                : m == "Idle" ? "idle"
                : m.StartsWith("Explore") || m == "Scout" ? "explore"
                : m.StartsWith("Mine") ? "mine"
                : m is "Build" or "Colonize" or "EstablishOutpost" or "UnderConstruction" or "InRepair" ? "build"
                : m is "Transport" or "LoadCargo" or "UnloadCargo" or "Pickup" or "PickupLocation" or "UnloadPassengers" or "LoadPopulation" or "TransferFuel" ? "transport"
                : "other";
            if (!shipStats.TryGetValue(sid, out var stat))
            {
                shipStats[sid] = stat = new();
            }
            stat[what] = stat.GetValueOrDefault(what) + 1;
            if (Safe(() => ship.HullDamageLevel) >= 0.25f)
            {
                stat["damaged"] = stat.GetValueOrDefault("damaged") + 1;
            }
        }
        var knownColonyOrbs = new HashSet<int>();
        foreach (var system in all)
        {
            if (knownIds.Contains(system.SystemId))
            {
                knownColonyOrbs.UnionWith(Copy(Safe(() => system.GetKnownColonies(galaxy, empire))).Select(o => o.OrbId));
            }
        }

        // Known orbs, grouped by system: the count per system and the search's names; per system the known resources
        // (best abundance, mined by the empire there or not) and the best quality of a planet or moon with no colony known.
        var knownOrbs = Copy(Safe(() => map?.GetAllKnownOrbs(galaxy, empire, 1)));
        var orbsBySystem = new Dictionary<int, int>();
        var orbRows = new List<object[]>();
        // The look of each orb type once (name, surface, atmosphere, gas), for the search's thumbnails.
        var orbTypes = new Dictionary<string, object[]>();
        var resBySystem = new Dictionary<int, Dictionary<short, (int abundance, bool mined)>>();
        var freeQuality = new Dictionary<int, (double q, string name)>();
        var resNames = new Dictionary<short, string>();
        foreach (var orb in knownOrbs)
        {
            int sid = Safe(() => orb.GetSystemId(galaxy));
            orbsBySystem[sid] = orbsBySystem.GetValueOrDefault(sid) + 1;
            if (orb.Category == OrbCategory.Star)
            {
                continue;
            }
            // [id, name, system, category, type id, rings]
            orbRows.Add(new object[] { orb.OrbId, Safe(() => orb.Name), sid, orb.Category.ToString(), (int)orb.TypeId, orb.HasRings ? 1 : 0 });
            string typeKey = orb.TypeId.ToString();
            if (!orbTypes.ContainsKey(typeKey))
            {
                var type = Safe(() => galaxy.OrbTypes.GetById(orb.TypeId));
                orbTypes[typeKey] = new object[]
                {
                    Safe(() => type?.Name), Safe(() => type?.SurfaceDrawType.ToString()),
                    Safe(() => type == null ? null : Hex(type.AtmosphereColor)), Safe(() => type == null ? null : Hex(type.GasGradientPrimaryColor)),
                };
            }
            bool mined = minedOrbs.Contains(orb.OrbId);
            foreach (var r in ResourcesView.KnownResources(empire, orb, map))
            {
                resNames[r.Id] = r.Name;
                if (!resBySystem.TryGetValue(sid, out var res))
                {
                    resBySystem[sid] = res = new();
                }
                var had = res.GetValueOrDefault(r.Id);
                res[r.Id] = (Math.Max(had.abundance, r.Abundance), had.mined || mined);
            }
            if (orb.Category is OrbCategory.Planet or OrbCategory.Moon && Safe(() => orb.Colony) is var colony
                && (colony == null || !(colony.EmpireId == empire.EmpireId || knownColonyOrbs.Contains(orb.OrbId))))
            {
                float q = Safe(() => orb.Quality);
                if (float.IsFinite(q) && q > 0 && q > freeQuality.GetValueOrDefault(sid).q)
                {
                    freeQuality[sid] = (Math.Round(q, 3), Safe(() => orb.Name));
                }
            }
        }

        var statusCount = new Dictionary<string, int>();
        var rows = new List<SystemRow>();
        foreach (var system in all)
        {
            var status = Safe(() => vis.GetSystemVisibilityStatus(system));
            bool known = knownIds.Contains(system.SystemId) || ownColonies.ContainsKey(system.SystemId) || ownBases.ContainsKey(system.SystemId);
            string statusName = known ? StatusName(status) : "unknown";
            string logName = known ? statusName : "unknown/" + StatusName(status);
            statusCount[logName] = statusCount.GetValueOrDefault(logName) + 1;
            if (!known)
            {
                // The game's map shows every star with its name; nothing else about it until it is explored.
                rows.Add(new SystemRow { Id = system.SystemId, Name = Safe(() => system.Name), X = system.GalaxyX, Y = system.GalaxyY, Status = statusName });
                continue;
            }
            int owner = Safe(() => system.GetSystemEmpireIdFromKnownColonies(empire, true, true, false));
            var star = Safe(() => system.Star);
            var starType = star == null ? null : Safe(() => galaxy.OrbTypes.GetById(star.TypeId));
            rows.Add(new SystemRow
            {
                Id = system.SystemId,
                Name = Safe(() => system.Name),
                X = system.GalaxyX,
                Y = system.GalaxyY,
                Status = statusName,
                Owner = empires.ContainsKey(owner) ? owner : null,
                StarOrbId = star?.OrbId,
                Star = Safe(() => starType?.Name),
                StarColor = Safe(() => starType == null ? null : Hex(starType.StarColor)),
                Known = orbsBySystem.GetValueOrDefault(system.SystemId),
                Colonies = ownColonies.TryGetValue(system.SystemId, out int c) ? c : null,
                Bases = ownBases.TryGetValue(system.SystemId, out int b) ? b : null,
                Danger = dangerous.Contains(system.SystemId) ? true : null,
                Res = resBySystem.TryGetValue(system.SystemId, out var res) ? res.Select(kv => new[] { (int)kv.Key, kv.Value.abundance, kv.Value.mined ? 1 : 0 }).ToList() : null,
                Ships = shipStats.GetValueOrDefault(system.SystemId),
                FreeQ = freeQuality.TryGetValue(system.SystemId, out var fq) ? fq.q : null,
                FreeAt = freeQuality.TryGetValue(system.SystemId, out var fa) ? fa.name : null,
                War = war.GetValueOrDefault(system.SystemId),
            });
        }
        sw.Stop();
        if (!listLogged)
        {
            listLogged = true;
            Log.Info($"Galaxy list: {all.Count} systems in the galaxy, {knownIds.Count} in GetKnownSystems, {rows.Count(r => r.Status != "unknown")} known; status "
                + string.Join(", ", statusCount.Select(kv => $"{kv.Key}={kv.Value}"))
                + $"; {knownOrbs.Count} known orbs; owners " + string.Join(", ", rows.GroupBy(r => r.Owner).Select(g => $"{(g.Key == null ? "none" : empires[g.Key.Value].Name)}={g.Count()}"))
                + $"; galaxy {Safe(() => galaxy.SizeX)}x{Safe(() => galaxy.SizeY)}; {sw.Elapsed.TotalMilliseconds:0.0} ms.");
            var levels = knownOrbs.GroupBy(o => Safe(() => map.CheckExplorationLevel(o))).OrderBy(g => g.Key);
            Log.Info("Galaxy: exploration levels of known orbs: " + string.Join(", ", levels.Select(g => $"{g.Key}={g.Count()}")));
        }
        return new
        {
            loaded = true,
            ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1),
            empireId = (int)empire.EmpireId,
            sizeX = Safe(() => galaxy.SizeX),
            sizeY = Safe(() => galaxy.SizeY),
            empires = empires.Values.Where(e => e.Own || rows.Any(r => r.Owner == e.Id) || e.Met).OrderByDescending(e => e.Own).ThenBy(e => e.Name).ToList(),
            systems = rows,
            orbs = orbRows,
            orbTypes,
            resources = resNames.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
            // [from system, to system, ships]: own freighters and mining ships between systems right now.
            routes = routes.Select(kv => new[] { kv.Key.Item1, kv.Key.Item2, kv.Value }).ToList(),
        };
    }

    private static string StatusName(VisibilityStatus status) => status switch
    {
        VisibilityStatus.Visible => "visible",
        VisibilityStatus.Explored => "explored",
        VisibilityStatus.Unexplored => "unexplored",
        _ => "known",
    };

    /// <summary>Every empire in the galaxy by id: name, colour, met or not. The page names only the ones the list uses.</summary>
    private static Dictionary<int, EmpireRow> EmpireTable(Galaxy galaxy, Empire empire)
    {
        var table = new Dictionary<int, EmpireRow>();
        foreach (var e in Copy(Safe(() => galaxy.Empires)))
        {
            var relation = e.EmpireId == empire.EmpireId ? null : Safe(() => empire.Relations?.ObtainRelation(galaxy, e.EmpireId));
            table[e.EmpireId] = new EmpireRow
            {
                Id = e.EmpireId,
                Name = Safe(() => e.Name),
                Color = Safe(() => Hex(e.PrimaryColor)),
                Color2 = Safe(() => Hex(e.SecondaryColor)),
                Own = e.EmpireId == empire.EmpireId,
                Met = relation != null && relation.HaveMet,
                Pirate = e.IsPirate ? true : null,
            };
        }
        return table;
    }

    // ---- One system: its orbs as the empire knows them ----

    /// <summary>GET /api/system?id=N (or ?orb=N: the system of that orb).</summary>
    public static string SystemJson(int systemId, int orbId)
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (galaxy == null || empire == null)
            {
                return (object)new { loaded = false };
            }
            bool byOrb = systemId < 0 && orbId >= 0;
            if (byOrb)
            {
                var orb = Safe(() => galaxy.Orbs.GetById(orbId));
                systemId = orb == null ? -1 : Safe(() => orb.GetSystemId(galaxy));
            }
            if (systemId < 0 || !galaxy.Systems.TryGetValue(systemId, out var system))
            {
                return new { loaded = true, missing = true };
            }
            return BuildSystem(galaxy, empire, system, byOrb);
        }, 3000);
        return result == null ? "{\"loaded\":false}" : JsonSerializer.Serialize(result, json);
    }

    private static object BuildSystem(Galaxy galaxy, Empire empire, StarSystem system, bool byOrb)
    {
        var sw = Stopwatch.StartNew();
        var vis = Safe(() => empire.VisibilityMap);
        var map = Safe(() => empire.ExplorationMap);
        var empires = EmpireTable(galaxy, empire);
        bool known = Copy(Safe(() => vis?.GetKnownSystems(galaxy))).Any(s => s.SystemId == system.SystemId)
            || Copy(empire.Colonies).Any(o => Safe(() => o.GetSystemId(galaxy)) == system.SystemId)
            || Copy(empire.Ships).Any(s => s.IsBase && Safe(() => s.GetSystemId(galaxy)) == system.SystemId);
        if (!known)
        {
            // A star on the map, no more: its name and place (asked by an orb in it, not even that).
            return byOrb ? new { loaded = true, missing = true }
                : new { loaded = true, id = system.SystemId, name = Safe(() => system.Name), x = system.GalaxyX, y = system.GalaxyY, status = "unknown", orbs = new List<OrbRow>(), bases = new List<BaseRow>() };
        }
        var status = Safe(() => vis.GetSystemVisibilityStatus(system));
        int owner = Safe(() => system.GetSystemEmpireIdFromKnownColonies(empire, true, true, false));

        // Colonies the empire knows of here (its own always), and the bases (its own and the ones it has seen).
        var knownColonies = new HashSet<int>(Copy(Safe(() => system.GetKnownColonies(galaxy, empire))).Select(o => o.OrbId));
        var bases = new Dictionary<int, Ship>();
        foreach (var ship in Copy(Safe(() => system.GetKnownBases(empire))))
        {
            bases[ship.ShipId] = ship;
        }
        foreach (var ship in Copy(empire.Ships))
        {
            if (ship.IsBase && Safe(() => ship.GetSystemId(galaxy)) == system.SystemId)
            {
                bases[ship.ShipId] = ship;
            }
        }
        var basesByOrb = new Dictionary<int, List<BaseRow>>();
        var looseBases = new List<BaseRow>();
        foreach (var ship in bases.Values)
        {
            var parent = Safe(() => ship.Parent);
            var row = new BaseRow
            {
                Id = ship.ShipId,
                Name = Safe(() => ship.Name),
                Role = Safe(() => ship.Role.ToString()),
                RoleName = Safe(() => TextHelper.ResolveDescription(ship.Role)),
                Empire = empires.ContainsKey(ship.EmpireId) ? ship.EmpireId : null,
                Own = ship.EmpireId == empire.EmpireId,
                X = ship.GalaxyX,
                Y = ship.GalaxyY,
                Loc = Safe(() => ship.LocationId),
            };
            if (row.Own)
            {
                float level = Safe(() => ship.ConstructionLevel);
                row.Building = float.IsFinite(level) && level < 1f ? Math.Round(Math.Max(level, 0f), 3) : null;
            }
            if (parent.Type == ItemType.Orb)
            {
                if (!basesByOrb.TryGetValue(parent.Id, out var list))
                {
                    basesByOrb[parent.Id] = list = new();
                }
                list.Add(row);
            }
            else
            {
                looseBases.Add(row);
            }
        }

        // Own ships working on a place here (mining, building, colonizing, exploring, attacking...), by that place;
        // freighters and the like are left out (they come and go all the time). A Build mission's primary target is
        // where the materials come from, so the place is its secondary one. And the own ships in the system now.
        var miners = new Dictionary<int, List<OnRow>>();
        var shipsHere = new List<ShipHere>();
        foreach (var ship in Copy(empire.Ships))
        {
            if (ship.IsBase)
            {
                continue;
            }
            var mission = Safe(() => ship.Mission);
            if (Safe(() => ship.GetSystemId(galaxy)) == system.SystemId)
            {
                shipsHere.Add(new ShipHere
                {
                    Id = ship.ShipId,
                    Name = Safe(() => ship.Name),
                    Role = Safe(() => ship.Role.ToString()),
                    RoleName = Safe(() => TextHelper.ResolveDescription(ship.Role)),
                    Mission = Views.MissionName(ship),
                    Fleet = Safe(() => ship.Fleet?.Name),
                    Near = Safe(() => ship.GetNearestOrb(galaxy, false, true, out _)?.OrbId),
                    X = ship.GalaxyX,
                    Y = ship.GalaxyY,
                    Loc = Safe(() => ship.LocationId),
                });
                // Where it is going right now (ShipMission.GetCurrentTarget), for the system map's travel lines.
                if (mission != null && mission.Type != ShipMissionType.Undefined && Safe(() => mission.GetCurrentTarget(galaxy)) is StellarObject to && to != ship)
                {
                    var here = shipsHere[^1];
                    here.TX = to.GalaxyX;
                    here.TY = to.GalaxyY;
                    here.TSys = Safe(() => (int?)to.GetSystemId(galaxy));
                }
            }
            if (mission == null || !OnPlaceMissions.Contains(mission.Type))
            {
                continue;
            }
            var target = mission.Type == ShipMissionType.Build ? Safe(() => mission.SecondaryTarget.Resolve(galaxy)) ?? Safe(() => mission.PrimaryTarget.Resolve(galaxy))
                : Safe(() => mission.PrimaryTarget.Resolve(galaxy));
            if (target is Orb at && Safe(() => at.GetSystemId(galaxy)) == system.SystemId)
            {
                if (!miners.TryGetValue(at.OrbId, out var list))
                {
                    miners[at.OrbId] = list = new();
                }
                list.Add(new OnRow { Id = ship.ShipId, Name = Safe(() => ship.Name), Mission = mission.Type.ToString() });
            }
        }

        // Ruins and wonders the empire knows of, by orb.
        var ruins = new Dictionary<int, List<object>>();
        foreach (var f in Copy(Safe(() => system.GetRuinsWonders(empire))))
        {
            if (!ruins.TryGetValue(f.ParentOrbId, out var list))
            {
                ruins[f.ParentOrbId] = list = new();
            }
            list.Add(new { name = Safe(() => f.Name), investigated = Safe(() => f.Investigated) });
        }

        var orbs = new List<OrbRow>();
        var levelCount = new Dictionary<int, int>();
        foreach (var orb in Copy(Safe(() => system.GetOrbs())))
        {
            byte level = Safe(() => map.CheckExplorationLevel(orb));
            levelCount[level] = levelCount.GetValueOrDefault(level) + 1;
            bool isOwnColony = Safe(() => orb.Colony != null && orb.Colony.EmpireId == empire.EmpireId);
            bool hasKnownBase = basesByOrb.ContainsKey(orb.OrbId);
            if (level < 1 && orb.Category != OrbCategory.Star && !isOwnColony && !hasKnownBase)
            {
                continue;   // not explored: the game does not show it either
            }
            var type = Safe(() => galaxy.OrbTypes.GetById(orb.TypeId));
            var row = new OrbRow
            {
                Id = orb.OrbId,
                Name = Safe(() => orb.Name),
                Category = orb.Category.ToString(),
                Type = Safe(() => type?.Name),
                Parent = Safe(() => orb.ParentId),
                X = orb.GalaxyX,
                Y = orb.GalaxyY,
                Orbit = orb.OrbitalDistance,
                Loc = Safe(() => orb.LocationId),
                Level = level,
                Diameter = orb.Diameter,
                Rings = orb.HasRings ? true : null,
                Surface = Safe(() => type?.SurfaceDrawType.ToString()),
                Atmosphere = Safe(() => type == null ? null : Hex(type.AtmosphereColor)),
                Gas = Safe(() => type == null ? null : Hex(type.GasGradientPrimaryColor)),
                StarColor = orb.Category == OrbCategory.Star ? Safe(() => type == null ? null : Hex(type.StarColor)) : null,
                Bases = basesByOrb.GetValueOrDefault(orb.OrbId),
                Ruins = ruins.GetValueOrDefault(orb.OrbId),
                On = miners.GetValueOrDefault(orb.OrbId),
            };
            if (orb.Category != OrbCategory.Star && level >= 1)
            {
                // Unknown (null, no mark either way) when the call fails, rather than read as nothing hidden.
                bool? hidden = Safe(() => (bool?)orb.CheckHiddenItemsBetweenExplorationLevels(empire, level, byte.MaxValue));
                row.Complete = hidden == null ? null : level > 1 && hidden == false;
            }
            if (level >= 1 && orb.Category is OrbCategory.Planet or OrbCategory.Moon)
            {
                float q = Safe(() => orb.Quality);
                row.Quality = float.IsFinite(q) && q > 0 ? Math.Round(q, 3) : null;
            }
            if (level >= 1 || isOwnColony)
            {
                row.Resources = ResourcesView.KnownResources(empire, orb, map).OrderByDescending(r => r.Abundance).ToList();
            }
            row.Bonuses = KnownBonuses(empire, orb, level);
            var colony = Safe(() => orb.Colony);
            if (colony != null && (isOwnColony || knownColonies.Contains(orb.OrbId)))
            {
                short ce = Safe(() => colony.EmpireId);
                row.Colony = new ColonyInfo
                {
                    Empire = empires.ContainsKey(ce) ? ce : null,
                    Own = isOwnColony,
                    Population = isOwnColony ? Safe(() => (long?)colony.Population?.TotalAmount) : null,
                    Race = isOwnColony ? Safe(() => colony.Population?.DominantRace?.Name) : null,
                    Facilities = isOwnColony ? Copy(Safe(() => orb.Facilities)).Where(f => Safe(() => f.ConstructionProgress) >= 1f).Select(f => Safe(() => f.Name)).Where(n => n != null).ToList() : null,
                };
            }
            // Who mines it, as far as the empire knows: its own colony or station, its own ships, or another empire's station.
            if (isOwnColony)
            {
                row.MinedBy = "colony";
            }
            else if (row.Bases?.Any(b => b.Own && (b.Role ?? "").Contains("Mining") && b.Building == null) == true)
            {
                row.MinedBy = "station";
            }
            else if (row.On?.Any(o => o.Mission is "Mine" or "MineLoad") == true)
            {
                row.MinedBy = "ships";
            }
            else if (row.Bases?.FirstOrDefault(b => !b.Own && (b.Role ?? "").Contains("Mining")) is BaseRow other)
            {
                row.MinedBy = "other";
                row.MinedByEmpire = other.Empire;
            }
            orbs.Add(row);
        }
        sw.Stop();
        if (systemLogged.Add(system.SystemId) && systemLogged.Count <= 12)
        {
            Log.Info($"Galaxy system {system.Name} ({system.SystemId}): status {status}, owner {owner}, {orbs.Count} orbs shown; levels "
                + string.Join(", ", levelCount.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}"))
                + $"; known colonies {knownColonies.Count}, bases {bases.Count} ({looseBases.Count} not at an orb), ruins {ruins.Values.Sum(l => l.Count)}; {sw.Elapsed.TotalMilliseconds:0.0} ms. "
                + string.Join(" | ", orbs.Take(8).Select(o => $"{o.Name} {o.Category} {o.Type} lvl={o.Level} q={o.Quality} res={o.Resources?.Count} col={o.Colony?.Empire} bases={o.Bases?.Count} on={o.On?.Count}")));
        }
        return new
        {
            loaded = true,
            ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1),
            id = system.SystemId,
            name = Safe(() => system.Name),
            x = system.GalaxyX,
            y = system.GalaxyY,
            status = StatusName(status),
            owner = empires.ContainsKey(owner) ? owner : (int?)null,
            danger = Copy(Safe(() => empire.DangerousSystems)).Any(s => s.SystemId == system.SystemId) ? true : (bool?)null,
            empires = empires.Values.Where(e => e.Own || e.Id == owner || orbs.Any(o => o.Colony?.Empire == e.Id || o.MinedByEmpire == e.Id || o.Bases?.Any(b => b.Empire == e.Id) == true) || looseBases.Any(b => b.Empire == e.Id)).ToList(),
            orbs,
            bases = looseBases,
            ships = shipsHere.OrderBy(x => x.Fleet == null).ThenBy(x => x.Fleet).ThenBy(x => x.Name).ToList(),
        };
    }

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static string lastSelectedType;

    /// <summary>
    /// The game's selection (ScaledRenderer.SelectedObject) as the Galaxy tab can follow it: the orb, the ship or the
    /// fleet selected, with its system. Runs on the game thread (the snapshot tick). Each new kind is logged once.
    /// </summary>
    public static object Selected(Galaxy galaxy, ScaledRenderer renderer)
    {
        // A system picked by its name on the galaxy map shows in the selection panel (at the bottom) without being
        // the renderer's selected object (2026-11-29): the panel's item comes first when it is a system.
        // With nothing selected (a system clicked by its name on the galaxy map, 2026-11-29: SelectedObject and the
        // selection panel's item both empty), the system summary at the bottom of the screen shows the system:
        // DWRendererBase.SystemSummary.System.
        var selected = Safe(() => renderer?.SelectedObject);
        var panel = Safe(() => DistantWorlds.UI.UserInterfaceController.SelectionPanel?.Item);
        var summary = Safe(() => DWRendererBase.SystemSummary?.System);
        var obj = panel is StarSystem ? panel : selected ?? panel ?? summary;
        string sig = $"{selected?.GetType().Name}/{panel?.GetType().Name}/{(summary != null && obj == summary ? "summary" : "")}";
        if (sig != lastSelectedType)
        {
            lastSelectedType = sig;
            Log.Info($"Galaxy: the game's selection: selected object {selected?.GetType().Name} ({(selected as INamed)?.Name}), selection panel {panel?.GetType().Name} ({(panel as INamed)?.Name ?? (panel as StarSystem)?.Name}), system summary {summary?.Name}.");
        }
        if (obj == null)
        {
            return null;
        }
        string typeName = obj.GetType().Name;
        return obj switch
        {
            Orb o => new { kind = o.Category == OrbCategory.Star ? "star" : "orb", id = o.OrbId, sys = Safe(() => (int?)o.GetSystemId(galaxy)) },
            Ship s => new { kind = "ship", id = s.ShipId, sys = Safe(() => (int?)s.GetSystemId(galaxy)) },
            Fleet f => new { kind = "fleet", id = f.FleetId, sys = Safe(() => (int?)f.LeadShip?.GetSystemId(galaxy)) },
            StarSystem y => new { kind = "system", id = y.SystemId, sys = (int?)y.SystemId },
            _ => (object)new { kind = typeName },
        };
    }

    internal sealed class EmpireRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Color { get; set; }
        /// <summary>Empire.SecondaryColor: the primary one is near black for some empires (2026-11-29: Kurbus #1a2529, Lyras #171f26).</summary>
        public string Color2 { get; set; }
        public bool Own { get; set; }
        public bool Met { get; set; }
        public bool? Pirate { get; set; }
    }

    internal sealed class SystemRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        /// <summary>visible (in sight now), explored, unexplored (known, not explored yet).</summary>
        public string Status { get; set; }
        /// <summary>The owner as far as the empire knows (StarSystem.GetSystemEmpireIdFromKnownColonies).</summary>
        public int? Owner { get; set; }
        public int? StarOrbId { get; set; }
        public string Star { get; set; }
        public string StarColor { get; set; }
        /// <summary>How many of its orbs the empire has explored (the star included).</summary>
        public int Known { get; set; }
        public int? Colonies { get; set; }
        public int? Bases { get; set; }
        public bool? Danger { get; set; }
        /// <summary>Known resources here: [resource id, best abundance, 1 if the empire mines it in this system].</summary>
        public List<int[]> Res { get; set; }
        /// <summary>Own ships here by what they do (fleet, idle, explore, mine, build, transport, other) and how many are damaged.</summary>
        public Dictionary<string, int> Ships { get; set; }
        /// <summary>The best quality of a planet or moon here with no colony the empire knows of, and which.</summary>
        public double? FreeQ { get; set; }
        public string FreeAt { get; set; }
        /// <summary>The War mode's: battles here, colonies under attack, enemy fleets coming; null when none.</summary>
        public WarRow War { get; set; }
    }

    internal sealed class WarRow
    {
        /// <summary>Battles of the mod's log fought here, the last one's date, and the ships each side lost here.</summary>
        public int Battles { get; set; }
        public string Last { get; set; }
        public long? LastDate { get; set; }
        public int OursLost { get; set; }
        public int TheirsLost { get; set; }
        /// <summary>A battle of ours going on here now.</summary>
        public bool Live { get; set; }
        /// <summary>Own colonies here with attackers (Colony.Attackers).</summary>
        public int Attacked { get; set; }
        /// <summary>Enemy fleets the empire knows are coming here (Empire.IncomingEnemyFleets), their strength and empires.</summary>
        public int Incoming { get; set; }
        public double IncomingStrength { get; set; }
        public List<string> From { get; set; }
    }

    private static bool warLogged;

    /// <summary>
    /// A place's bonuses as the game's "Location Bonus" tooltip on it: its own (JP393: +27% Shields Research, from
    /// its "Powerful Magnetic Storms", in Orb.Bonuses) and those its resources give (Omeihus, 2026-12-06: "+12%
    /// Colony Development (+12% from Resources)", not in Orb.Bonuses). Orb.CalculateBonuses with the empire's
    /// exploration level and the resources, resources combined into one source as the tooltip writes them; when
    /// that call fails, Orb.Bonuses up to that level. A few places a session are logged with both, and with the
    /// bonuses that apply to the empire, to check the choice.
    /// </summary>
    private static readonly HashSet<int> bonusLogged = new();
    internal static List<string> KnownBonuses(Empire empire, Orb orb, byte level)
    {
        var own = Copy(Safe(() => orb.Bonuses)).Where(b => b != null && b.DiscoveryLevel <= level).ToList();
        var calc = Safe(() => orb.CalculateBonuses(empire, level, BonusAppliesTo.Item, false, true, true));
        var known = new BonusList();
        foreach (var b in calc != null ? Copy(calc).Where(b => b != null && b.Amount != 0f) : own)
        {
            known.Add(b);
        }
        bool fromResources = calc != null && known.Count > own.Count;
        if (bonusLogged.Count < 15 && (fromResources || bonusLogged.Count < 8) && bonusLogged.Add(orb.OrbId))
        {
            string calcEmpire = Safe(() => TextHelper.ResolveDescription(orb.CalculateBonuses(empire, level, BonusAppliesTo.Empire, true, true, true), " | ", true));
            Log.Info($"Galaxy bonuses at {Safe(() => orb.Name)} (level {level}): own "
                + string.Join("; ", own.Select(b => $"{b.Type} {b.Amount} lvl={b.DiscoveryLevel}"))
                + $" || shown{(calc == null ? " (own, the calculation failed)" : "")}: {Safe(() => TextHelper.ResolveDescription(known, " | ", true))}"
                + $" || with sources: {Safe(() => TextHelper.ResolveDescription(orb.CalculateBonuses(empire, level, BonusAppliesTo.Item, true, true, true), " | ", true))} || (Empire): {calcEmpire}");
        }
        if (known.Count == 0)
        {
            return null;
        }
        string text = Safe(() => TextHelper.ResolveDescription(known, "\n", false));
        var lines = (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return lines.Count > 0 ? lines : null;
    }

    internal sealed class OrbRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Type { get; set; }
        public int Parent { get; set; }
        /// <summary>Where it is now (galaxy coordinates; orbs move along their orbits) and its orbit's radius.</summary>
        public int X { get; set; }
        public int Y { get; set; }
        public int Orbit { get; set; }
        /// <summary>The game's location (StellarObject.LocationId): a planet with the asteroids around it and what is there; its overview panel shows one.</summary>
        public int Loc { get; set; }
        public int Level { get; set; }
        /// <summary>
        /// The game's "Completely Explored" (its tooltip's green mark): surveyed (level above 1, not only seen) and
        /// nothing hidden above that level (Orb.CheckHiddenItemsBetweenExplorationLevels). Checked 2026-12-02 against
        /// the tooltip on AU936 before and after a survey, Danuur 7, Zoudegles and Mooca. Not sent for stars.
        /// </summary>
        public bool? Complete { get; set; }
        public int Diameter { get; set; }
        public bool? Rings { get; set; }
        public string Surface { get; set; }
        public string Atmosphere { get; set; }
        public string Gas { get; set; }
        public string StarColor { get; set; }
        public double? Quality { get; set; }
        public ColonyInfo Colony { get; set; }
        public List<BaseRow> Bases { get; set; }
        public List<DepositResource> Resources { get; set; }
        /// <summary>The place's bonuses the empire knows, one line each in the game's words ("+27% Shields Research").</summary>
        public List<string> Bonuses { get; set; }
        public List<object> Ruins { get; set; }
        /// <summary>Own ships whose mission is about this place (mining, building, colonizing...), with the mission type.</summary>
        public List<OnRow> On { get; set; }
        /// <summary>colony, station, ships (own), other (another empire's station), or null.</summary>
        public string MinedBy { get; set; }
        public int? MinedByEmpire { get; set; }
    }

    private static readonly HashSet<ShipMissionType> OnPlaceMissions = new()
    {
        ShipMissionType.Mine, ShipMissionType.MineLoad, ShipMissionType.Build, ShipMissionType.Colonize, ShipMissionType.EstablishOutpost,
        ShipMissionType.Explore, ShipMissionType.ExploreSurvey, ShipMissionType.ExploreSystem, ShipMissionType.ExploreLocation, ShipMissionType.Scout,
        ShipMissionType.Attack, ShipMissionType.AttackPrepare, ShipMissionType.Bombard, ShipMissionType.BombardPrepare, ShipMissionType.Invade,
        ShipMissionType.InvadePrepare, ShipMissionType.Capture, ShipMissionType.CapturePrepare, ShipMissionType.Raid, ShipMissionType.RaidPrepare,
        ShipMissionType.Blockade, ShipMissionType.Repair,
    };

    internal sealed class OnRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Mission { get; set; }
    }

    internal sealed class ShipHere
    {
        public int Id { get; set; }
        public string Name { get; set; }
        /// <summary>The internal role (ShipRole: FreighterSmall...), for grouping; RoleName follows the game's language.</summary>
        public string Role { get; set; }
        public string RoleName { get; set; }
        /// <summary>Views.MissionName: the mission type, or Idle.</summary>
        public string Mission { get; set; }
        public string Fleet { get; set; }
        /// <summary>The orb it is nearest to (StellarObject.GetNearestOrb), so a planet's page lists the ships at it.</summary>
        public int? Near { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        /// <summary>Its current destination (galaxy coordinates) and that destination's system.</summary>
        public int Loc { get; set; }
        public int? TX { get; set; }
        public int? TY { get; set; }
        public int? TSys { get; set; }
    }

    internal sealed class ColonyInfo
    {
        public int? Empire { get; set; }
        public bool Own { get; set; }
        public long? Population { get; set; }
        public string Race { get; set; }
        public List<string> Facilities { get; set; }
    }

    internal sealed class BaseRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Role { get; set; }
        public string RoleName { get; set; }
        public int? Empire { get; set; }
        public bool Own { get; set; }
        public double? Building { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Loc { get; set; }
    }
}
