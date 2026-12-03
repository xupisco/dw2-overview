using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The page's Follow panel (/api/follow?keys=ship:12,fleet:3,colony:45,research:7): live cards for what the player
/// pinned, and the battles our ships are in. Collected once a second, only while a page keeps asking.
///
/// Battles: a ship of ours with Ship.InBattle is fighting. Ours are grouped by the system they are in; the other
/// side is who attacks them (BattleData.AttackerShips / AttackerCreatures) and what they shoot at
/// (Ship.CurrentTarget). Everyone seen in a battle stays in it, so a ship destroyed (IsDestroyed) counts as lost,
/// and one that left keeps its last reading. A battle ends when none of ours there is fighting for EndAfterSeconds,
/// and its summary stays for KeepEndedSeconds.
/// </summary>
internal static class Follow
{
    private const double KeepCollectingSeconds = 10.0;
    private const double EndAfterSeconds = 15.0;
    private const double KeepEndedSeconds = 600.0;
    private const int MaxKeys = 40;
    private const int MaxSide = 60;
    private const double DateUnitsPerDay = Constants.YearDateUnits / 365.0;

    private static readonly Stopwatch clock = Stopwatch.StartNew();
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static double lastRequest = double.NegativeInfinity;
    /// <summary>Each key with when a page last asked for it: two pages (two browsers, a phone) each keep their pins.</summary>
    private static readonly Dictionary<string, double> keys = new();
    private const double KeepKeySeconds = 5.0;
    private static readonly List<Battle> battles = new();
    private static int battleSeq;
    private static bool logged;

    public static volatile string Json = "{\"loaded\":false,\"items\":[],\"battles\":[]}";

    /// <summary>The page asked, with what it follows.</summary>
    public static void Touch(string list)
    {
        double now = clock.Elapsed.TotalSeconds;
        lock (keys)
        {
            foreach (string key in (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(MaxKeys))
            {
                keys[key] = now;
            }
        }
        Volatile.Write(ref lastRequest, now);
        Snapshot.Touch();
    }

    public static bool Wanted => clock.Elapsed.TotalSeconds - Volatile.Read(ref lastRequest) < KeepCollectingSeconds;

    public static void Reset()
    {
        Json = "{\"loaded\":false,\"items\":[],\"battles\":[]}";
        battles.Clear();
        logKey = null;
        lastDate = long.MinValue;
    }

    /// <summary>
    /// Every collection tick while a game is loaded, page open or not: battles are tracked all the time, so the
    /// battle log (the Wars view) has the ones fought while no page was open.
    /// </summary>
    public static void Tick(Galaxy galaxy, Empire empire)
    {
        try
        {
            long date = Safe(() => galaxy.StarDate);
            string game = History.GameKey;
            if (game != null && game != logKey)
            {
                OpenLog(game);
                // The save loaded may be earlier than battles the log kept from another session.
                RewindLog(date);
            }
            if (lastDate != long.MinValue && date < lastDate)
            {
                RewindLog(date);
            }
            lastDate = date;
            TrackBattles(galaxy, empire, date);
        }
        catch (Exception e)
        {
            if (tickErrors++ < 10)
            {
                Log.Error("Battles: " + e);
            }
        }
    }

    private static int tickErrors;

    public static void Collect(Galaxy galaxy, Empire empire, List<ColonyRow> colonies, List<ResearchRow> research)
    {
        var sw = Stopwatch.StartNew();
        var items = new List<object>();
        List<string> wanted;
        lock (keys)
        {
            double now = clock.Elapsed.TotalSeconds;
            foreach (string old in keys.Where(kv => now - kv.Value > KeepKeySeconds).Select(kv => kv.Key).ToList())
            {
                keys.Remove(old);
            }
            wanted = keys.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).Take(MaxKeys).ToList();
        }
        foreach (string key in wanted)
        {
            try
            {
                items.Add(Item(galaxy, empire, key, colonies, research));
            }
            catch (Exception e)
            {
                items.Add(new { key, found = false });
                Log.Warn($"Follow {key}: {e.Message}");
            }
        }
        long date = Safe(() => galaxy.StarDate);
        Json = JsonSerializer.Serialize(new
        {
            loaded = true,
            starDate = date,
            items,
            battles = battles.Where(b => b.Shown).Select(b => b.ToJson(date)).ToList(),
        }, json);
        if (!logged)
        {
            logged = true;
            Log.Info($"First follow: {items.Count} items, {battles.Count} battles in {sw.Elapsed.TotalMilliseconds:0.00} ms");
        }
    }

    private static object Item(Galaxy galaxy, Empire empire, string key, List<ColonyRow> colonies, List<ResearchRow> research)
    {
        int colon = key.IndexOf(':');
        string kind = colon > 0 ? key[..colon] : key;
        int id = colon > 0 && int.TryParse(key[(colon + 1)..], out int i) ? i : -1;
        switch (kind)
        {
            case "ship":
            {
                var ship = Safe(() => galaxy.Ships.GetById(id));
                if (ship == null || Safe(() => ship.IsDestroyed) || Safe(() => ship.GetEmpire()) != empire)
                {
                    return new { key, kind, found = false };
                }
                return new { key, kind, found = true, inBattle = Safe(() => ship.InBattle), ship = Views.ShipRowOf(galaxy, empire, ship) };
            }
            case "fleet":
            {
                var fleet = Copy(Safe(() => empire.Fleets)).FirstOrDefault(f => f.FleetId == id);
                if (fleet == null)
                {
                    return new { key, kind, found = false };
                }
                var ships = Copy(Safe(() => fleet.Ships)).Where(s => s != null && !Safe(() => s.IsDestroyed)).ToList();
                return new
                {
                    key,
                    kind,
                    found = true,
                    inBattle = ships.Count(s => Safe(() => s.InBattle)),
                    fleet = Views.FleetRowOf(galaxy, empire, fleet),
                    ships = ships.Select(s => Views.ShipRowOf(galaxy, empire, s)).ToList(),
                };
            }
            case "colony":
            {
                var colony = colonies.FirstOrDefault(c => c.OrbId == id);
                return colony == null ? new { key, kind, found = false } : new { key, kind, found = true, colony };
            }
            case "war":
            {
                var war = WarsView.One(galaxy, empire, id);
                return war == null ? new { key, kind, found = false } : new { key, kind, found = true, war };
            }
            case "research":
            {
                var project = research.FirstOrDefault(r => r.Id == id);
                return project == null ? new { key, kind, found = false } : new { key, kind, found = true, research = project };
            }
        }
        return new { key, kind, found = false };
    }

    // ---- Battles ----

    private sealed class Fighter
    {
        public StellarObject Obj;
        public string Type;
        public int Id;
        public string Name;
        public string Role;
        public string Empire;
        public string Color;
        public double? Hull;
        public double? Shields;
        public double Strength;
        /// <summary>The most it had in this battle: what the side put in, and what a loss cost.</summary>
        public double MaxStrength;
        public int EmpireId = -1;
        /// <summary>Ours: the fleet it is in (the panel groups a side by fleet).</summary>
        public string Fleet;
        public int? FleetId;
        public bool Destroyed;
        public bool Fighting;
        /// <summary>Fighters and bombers: the game counts them apart ("5 naves, 6 caças"), and so does the card.</summary>
        public string Craft;
    }

    private sealed class Battle
    {
        public int Id;
        public int SystemId;
        public string System;
        public int? StarId;
        public long StartDate;
        public long LastDate;
        public double LastFighting;
        public bool Ended;
        public double EndedAt;
        public readonly Dictionary<string, Fighter> Ours = new();
        public readonly Dictionary<string, Fighter> Theirs = new();

        /// <summary>Shown (the PiP, Wars, the War map) only once someone was seen on the other side: the game can keep a
        /// lone fighter "in battle" with no attacker for weeks (deep space, 2026-12-01). The log already skips them.</summary>
        public bool Shown => Theirs.Count > 0;

        public object ToJson(long now)
        {
            long end = Ended ? LastDate : now;
            return new
            {
                id = Id,
                system = System,
                systemId = SystemId,
                starId = StarId,
                active = !Ended,
                start = Safe(() => TextHelper.ResolveStarDateDescription(StartDate)),
                days = Math.Round(Math.Max(0, end - StartDate) / DateUnitsPerDay, 1),
                ours = Side(Ours),
                theirs = Side(Theirs),
            };
        }

        private static object Side(Dictionary<string, Fighter> side) => new
        {
            count = side.Values.Count(f => f.Craft == null),
            lost = side.Values.Count(f => f.Craft == null && f.Destroyed),
            craftCount = side.Values.Count(f => f.Craft != null),
            craftLost = side.Values.Count(f => f.Craft != null && f.Destroyed),
            strength = Math.Round(side.Values.Where(f => !f.Destroyed).Sum(f => f.Strength)),
            empires = side.Values.Where(f => f.Empire != null).GroupBy(f => f.Empire)
                .Select(g => new { id = g.First().EmpireId, name = g.Key, color = g.First().Color, count = g.Count() }).ToList(),
            // Any creature on this side (the Wars page marks the creatures' row live).
            creatures = side.Values.Any(f => f.Type == "creature") ? true : (bool?)null,
            // Fighters and bombers in one line per kind: how many, how many lost, their hull on average.
            craft = side.Values.Where(f => f.Craft != null).GroupBy(f => f.Craft).Select(g => new
            {
                kind = g.Key,
                role = g.First().Role,
                count = g.Count(),
                lost = g.Count(f => f.Destroyed),
                hull = g.Any(f => !f.Destroyed) ? Math.Round(g.Where(f => !f.Destroyed).Average(f => f.Hull ?? 0), 3) : 0,
                strength = Math.Round(g.Where(f => !f.Destroyed).Sum(f => f.Strength)),
                fighting = g.Any(f => f.Fighting),
                color = g.First().Color,
            }).ToList(),
            ships = side.Values.Where(f => f.Craft == null)
                .OrderBy(f => f.Destroyed).ThenByDescending(f => f.Fighting).ThenByDescending(f => f.Strength)
                .Take(MaxSide)
                .Select(f => new
                {
                    type = f.Type,
                    id = f.Id,
                    name = f.Name,
                    role = f.Role,
                    empire = f.Empire,
                    color = f.Color,
                    hull = f.Hull,
                    shields = f.Shields,
                    strength = Math.Round(f.Strength),
                    fleet = f.Fleet,
                    fleetId = f.FleetId,
                    destroyed = f.Destroyed,
                    fighting = f.Fighting,
                }).ToList(),
        };
    }

    private static void TrackBattles(Galaxy galaxy, Empire empire, long date)
    {
        double now = clock.Elapsed.TotalSeconds;
        var fighting = new Dictionary<int, List<Ship>>();
        foreach (var ship in Copy(empire.Ships))
        {
            if (ship == null || !Safe(() => ship.InBattle) || Safe(() => ship.IsDestroyed))
            {
                continue;
            }
            int sid = Safe(() => ship.GetSystemId(galaxy));
            if (!fighting.TryGetValue(sid, out var list))
            {
                fighting[sid] = list = new List<Ship>();
            }
            list.Add(ship);
        }

        foreach (var b in battles.Where(b => !b.Ended))
        {
            foreach (var f in b.Ours.Values.Concat(b.Theirs.Values))
            {
                f.Fighting = false;
            }
        }
        foreach (var (sid, ours) in fighting)
        {
            var battle = battles.FirstOrDefault(b => !b.Ended && b.SystemId == sid);
            if (battle == null)
            {
                var system = Safe(() => galaxy.Systems.TryGetValue(sid, out var s) ? s : null);
                battle = new Battle
                {
                    Id = ++battleSeq,
                    SystemId = sid,
                    System = Safe(() => system?.Name),
                    StarId = Safe(() => (int?)system?.Star?.OrbId),
                    StartDate = date,
                };
                battles.Add(battle);
                Log.Info($"Battle {battle.Id} at {battle.System ?? "deep space"} ({sid}): {ours.Count} of ours fighting.");
            }
            battle.LastFighting = now;
            battle.LastDate = date;
            foreach (var ship in ours)
            {
                Upsert(battle.Ours, ship, galaxy, true);
                foreach (var enemy in Copy(Safe(() => ship.BattleData?.AttackerShips)))
                {
                    Enemy(battle, empire, galaxy, enemy);
                }
                foreach (var creature in Copy(Safe(() => ship.BattleData?.AttackerCreatures)))
                {
                    Enemy(battle, empire, galaxy, creature);
                }
                Enemy(battle, empire, galaxy, Safe(() => ship.CurrentTarget));
            }
        }

        foreach (var b in battles)
        {
            if (b.Ended)
            {
                continue;
            }
            foreach (var f in b.Ours.Values.Concat(b.Theirs.Values))
            {
                Read(f, galaxy);
            }
            if (now - b.LastFighting >= EndAfterSeconds)
            {
                b.Ended = true;
                b.EndedAt = now;
                Log.Info($"Battle {b.Id} at {b.System ?? "deep space"} ended: ours {b.Ours.Count} ({b.Ours.Values.Count(f => f.Destroyed)} lost), theirs {b.Theirs.Count} ({b.Theirs.Values.Count(f => f.Destroyed)} lost).");
                SaveRecord(b);
            }
        }
        battles.RemoveAll(b => b.Ended && now - b.EndedAt > KeepEndedSeconds);
        while (battles.Count > 8)
        {
            battles.RemoveAt(0);
        }
    }

    /// <summary>Someone fighting ours: a ship of another empire or a creature (a ship of ours is not an enemy).</summary>
    private static void Enemy(Battle battle, Empire empire, Galaxy galaxy, StellarObject obj)
    {
        if (obj is Ship ship)
        {
            if (Safe(() => ship.GetEmpire()) == empire)
            {
                return;
            }
            Upsert(battle.Theirs, ship, galaxy, true);
        }
        else if (obj is Creature)
        {
            Upsert(battle.Theirs, obj, galaxy, true);
        }
    }

    private static void Upsert(Dictionary<string, Fighter> side, StellarObject obj, Galaxy galaxy, bool fighting)
    {
        string key = obj switch
        {
            Ship s => "s" + s.ShipId,
            Creature c => "c" + c.CreatureId,
            _ => null,
        };
        if (key == null)
        {
            return;
        }
        if (!side.TryGetValue(key, out var f))
        {
            f = new Fighter { Obj = obj };
            if (obj is Ship ship)
            {
                var owner = Safe(() => ship.GetEmpire());
                f.Type = "ship";
                f.Id = ship.ShipId;
                f.Role = Safe(() => TextHelper.ResolveDescription(ship.Role));
                f.Craft = ship.Role switch
                {
                    ShipRole.FighterInterceptor => "interceptor",
                    ShipRole.FighterBomber => "bomber",
                    _ => null,
                };
                f.Empire = Safe(() => owner?.Name);
                f.EmpireId = Safe(() => owner?.EmpireId ?? -1);
                f.Fleet = Safe(() => ship.Fleet?.Name);
                f.FleetId = Safe(() => ship.Fleet?.FleetId);
                f.Color = Safe(() => owner == null ? null : Hex(owner.PrimaryColor));
            }
            else if (obj is Creature creature)
            {
                f.Type = "creature";
                f.Id = creature.CreatureId;
            }
            side[key] = f;
        }
        f.Fighting |= fighting;
        Read(f, galaxy);
    }

    private static void Read(Fighter f, Galaxy galaxy)
    {
        if (f.Destroyed)
        {
            return;
        }
        switch (f.Obj)
        {
            case Ship ship:
                f.Name = Safe(() => ship.Name) ?? f.Name;
                f.Destroyed = Safe(() => ship.IsDestroyed);
                f.Hull = f.Destroyed ? 0 : Level(Safe(() => ship.HullHealthLevel));
                float capacity = Safe(() => ship.Summary?.ShieldCapacity ?? 0f);
                f.Shields = f.Destroyed ? 0 : capacity > 0 ? Level(Safe(() => (float)ship.Shields) / capacity) : null;
                // The cached value is -1 until the game works it out (an escort or a frigate in a 1-on-1 kept it so a
                // whole battle, 2026-12-01): then it is asked for.
                float strength = Safe(() => ship.StrengthCached);
                if (!(strength > 0) && !f.Destroyed)
                {
                    strength = Safe(() => ship.CalculateStrength());
                    if (probedStrength.Add(Safe(() => ship.ShipId)) && probedStrength.Count <= 10)
                    {
                        Log.Info($"Ship {f.Name}: StrengthCached not set; CalculateStrength {strength}");
                    }
                }
                if (!f.Destroyed && float.IsFinite(strength) && strength > 0)
                {
                    f.Strength = strength;
                    f.MaxStrength = Math.Max(f.MaxStrength, strength);
                }
                break;
            case Creature creature:
                f.Name = Safe(() => creature.Name) ?? f.Name;
                f.Destroyed = Safe(() => creature.IsDestroyed);
                f.Hull = f.Destroyed ? 0 : Level(Safe(() => creature.HealthLevel));
                // The game's FORÇA for a creature (its selection panel: Vordikar 5,041, 2026-12-01).
                float power = Safe(() => creature.CalculateStrength(creature.Weapons));
                if (!f.Destroyed && float.IsFinite(power) && power > 0)
                {
                    f.Strength = power;
                    f.MaxStrength = Math.Max(f.MaxStrength, power);
                }
                if (probedCreatures.Add(creature.CreatureId) && probedCreatures.Count <= 10)
                {
                    Log.Info($"Creature {f.Name}: HealthLevel {Safe(() => creature.HealthLevel)} Health {Safe(() => creature.Health)} FullHealth {Safe(() => creature.FullHealth)} strength {power}");
                }
                break;
        }
    }

    // ---- The battle log: every finished battle of this game, for the Wars view ----
    // One JSON line per battle in history\<game>.battles.jsonl (beside the charts' file). Loading an earlier save
    // drops the battles that started after its date, as the charts do.

    internal sealed class SideRecord
    {
        public int Ships { get; set; }
        public int Lost { get; set; }
        public int Craft { get; set; }
        public int CraftLost { get; set; }
        /// <summary>The strength the side brought (each one's most in the battle) and what it lost of it.</summary>
        public double Strength { get; set; }
        public double LostStrength { get; set; }
        /// <summary>At the end: the strength of the ones still there times their hull (the panel's "who is ahead").</summary>
        public double? Alive { get; set; }
        public List<string> LostNames { get; set; }
        /// <summary>The other side: who, by empire (-1 for creatures).</summary>
        public List<WhoRecord> By { get; set; }
    }

    internal sealed class WhoRecord
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Color { get; set; }
        public int Count { get; set; }
        public int Lost { get; set; }
    }

    internal sealed class BattleRecord
    {
        public string Id { get; set; }
        public string System { get; set; }
        public int SystemId { get; set; }
        public int? StarId { get; set; }
        public long Start { get; set; }
        public long End { get; set; }
        public SideRecord Ours { get; set; }
        public SideRecord Theirs { get; set; }
    }

    private static readonly JsonSerializerOptions lineJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly List<BattleRecord> records = new();
    private static string logKey;
    private static string logPath;
    private static long lastDate = long.MinValue;

    /// <summary>The finished battles of the game being played, oldest first (game thread only).</summary>
    public static IReadOnlyList<BattleRecord> Records => records;

    private static void OpenLog(string game)
    {
        logKey = game;
        Directory.CreateDirectory(History.Folder);
        logPath = Path.Combine(History.Folder, game + ".battles.jsonl");
        records.Clear();
        battles.Clear();
        if (File.Exists(logPath))
        {
            foreach (string line in File.ReadLines(logPath))
            {
                try
                {
                    var r = JsonSerializer.Deserialize<BattleRecord>(line, lineJson);
                    if (r != null)
                    {
                        records.Add(r);
                    }
                }
                catch (JsonException)
                {
                }
            }
        }
        records.Sort((a, b) => a.Start.CompareTo(b.Start));
        Log.Info($"Battle log: {records.Count} battles in {logPath}");
    }

    private static void RewindLog(long date)
    {
        int before = records.Count;
        // A battle that ended after the loaded date did not happen in this game (it may have started before it, and
        // be fought again from the save: the Vordikar at Alurthas, 2026-12-01).
        records.RemoveAll(r => r.End > date);
        battles.Clear();
        if (logPath != null && before != records.Count)
        {
            File.WriteAllLines(logPath, records.Select(r => JsonSerializer.Serialize(r, lineJson)));
            Log.Info($"Battle log: back to {date} (an earlier save), {before - records.Count} later battles dropped");
        }
    }

    private static void SaveRecord(Battle b)
    {
        // A brush is not a battle: under half a day with no one lost (a fighter crossing a creature in deep space,
        // 2026-12-01).
        bool lost = b.Ours.Values.Concat(b.Theirs.Values).Any(x => x.Destroyed);
        if (!lost && (b.LastDate - b.StartDate) < DateUnitsPerDay / 2)
        {
            return;
        }
        if (b.Theirs.Count == 0 || logPath == null)
        {
            return;
        }
        SideRecord Side(Dictionary<string, Fighter> side, bool names) => new()
        {
            Ships = side.Values.Count(f => f.Craft == null),
            Lost = side.Values.Count(f => f.Craft == null && f.Destroyed),
            Craft = side.Values.Count(f => f.Craft != null),
            CraftLost = side.Values.Count(f => f.Craft != null && f.Destroyed),
            Strength = Math.Round(side.Values.Sum(f => f.MaxStrength)),
            LostStrength = Math.Round(side.Values.Where(f => f.Destroyed).Sum(f => f.MaxStrength)),
            LostNames = names ? side.Values.Where(f => f.Destroyed && f.Craft == null).Select(f => f.Name).Take(12).ToList() : null,
            Alive = Math.Round(side.Values.Where(f => !f.Destroyed).Sum(f => f.Strength * (f.Hull ?? 1))),
        };
        var record = new BattleRecord
        {
            Id = $"{b.StartDate}_{b.SystemId}",
            System = b.System,
            SystemId = b.SystemId,
            StarId = b.StarId,
            Start = b.StartDate,
            End = b.LastDate,
            Ours = Side(b.Ours, true),
            Theirs = Side(b.Theirs, false),
        };
        record.Theirs.By = b.Theirs.Values.GroupBy(f => f.Type == "creature" ? -1 : f.EmpireId)
            .Select(g => new WhoRecord
            {
                Id = g.Key,
                Name = g.Key == -1 ? string.Join(", ", g.Select(f => f.Name).Distinct().Take(3)) : g.First().Empire,
                Color = g.First().Color,
                Count = g.Count(),
                Lost = g.Count(f => f.Destroyed),
            }).ToList();
        records.Add(record);
        try
        {
            File.AppendAllText(logPath, JsonSerializer.Serialize(record, lineJson) + "\n");
        }
        catch (Exception e)
        {
            Log.Warn("Battle log: " + e.Message);
        }
    }

    /// <summary>The systems with a battle of ours going on now, for the map's War mode (game thread).</summary>
    public static IEnumerable<int> ActiveSystems => battles.Where(b => !b.Ended && b.Shown).Select(b => b.SystemId).Distinct().ToList();

    /// <summary>The battles going on now, for the Wars view (game thread).</summary>
    public static List<object> Active(long date) => battles.Where(b => !b.Ended && b.Shown).Select(b => b.ToJson(date)).ToList();

    private static readonly HashSet<int> probedCreatures = new();
    private static readonly HashSet<int> probedStrength = new();

    private static double? Level(float value) => float.IsFinite(value) ? Math.Round(Math.Clamp(value, 0f, 1f), 3) : null;

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";
}
