using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// Empire › Chronicle (/api/chronicle): the story of the game as a timeline.
///
/// Most of it comes from the characters' own histories (Character.Events, dated from the start of the game: the
/// leader's holds colonizations, wars, treaties, research breakthroughs, spy missions, colonies conquered or lost),
/// first contacts (EmpireRelation.FirstContactDate), and the game's news and story messages. Those are kept in a file
/// per game (history\&lt;game&gt;.chronicle.jsonl), because a character who dies takes their events along and messages
/// expire. Battles with losses come from the battle log and the colony and population milestones from the monthly
/// recorder, at request time. Loading an earlier save drops what came after its date.
/// </summary>
internal static class Chronicle
{
    private const double ScanSeconds = 10.0;

    internal sealed class Entry
    {
        public string Key { get; set; }
        public long D { get; set; }
        /// <summary>colony, war, diplomacy, research, spy, character, battle, galaxy, contact, milestone</summary>
        public string K { get; set; }
        public string T { get; set; }
        public List<string> Who { get; set; }
        public string RefType { get; set; }
        public int? RefId { get; set; }
    }

    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly Stopwatch clock = Stopwatch.StartNew();
    private static readonly Dictionary<string, Entry> entries = new();
    private static string key, path;
    private static double nextScan;
    private static long lastDate = long.MinValue;
    private static int errors;
    private static bool logged, placeLogged;

    private static readonly Dictionary<CharacterEventType, string> kinds = new()
    {
        [CharacterEventType.ColonizationSuccess] = "colony",
        [CharacterEventType.ColonyConquered] = "colony",
        [CharacterEventType.ColonyInvasionRepulsed] = "colony",
        [CharacterEventType.ColonyLost] = "colony",
        [CharacterEventType.ColonyRebellion] = "colony",
        [CharacterEventType.ColonyDestroyed] = "colony",
        [CharacterEventType.ColonyLostDestroyed] = "colony",
        [CharacterEventType.ColonyDestroyedBombardment] = "colony",
        [CharacterEventType.WarStart] = "war",
        [CharacterEventType.WarEnd] = "war",
        [CharacterEventType.EliminateEmpire] = "war",
        [CharacterEventType.EliminateEmpirePirate] = "war",
        [CharacterEventType.RaidColonyAttackerWin] = "war",
        [CharacterEventType.RaidColonyDefenderLoss] = "war",
        [CharacterEventType.RaidColonyDefenderWin] = "war",
        [CharacterEventType.RaidBaseDefenderLoss] = "war",
        [CharacterEventType.TreatySigned] = "diplomacy",
        [CharacterEventType.TreatyCancelled] = "diplomacy",
        [CharacterEventType.ResearchBreakthrough] = "research",
        [CharacterEventType.ResearchCriticalSuccess] = "research",
        [CharacterEventType.ResearchCriticalFailure] = "research",
        [CharacterEventType.IntelligenceMissionSuccess] = "spy",
        [CharacterEventType.IntelligenceMissionFailure] = "spy",
        [CharacterEventType.IntelligenceMissionPrevented] = "spy",
        [CharacterEventType.IntelligenceMissionAgainstUs] = "spy",
        [CharacterEventType.CharacterAppearance] = "character",
        [CharacterEventType.CharacterDeath] = "character",
        [CharacterEventType.NewTrait] = "character",
        [CharacterEventType.EmpireDirectionChange] = "character",
        [CharacterEventType.DestroyBase] = "battle",
        [CharacterEventType.CaptureBase] = "battle",
        [CharacterEventType.LoseBase] = "battle",
        [CharacterEventType.DestroyCreature] = "battle",
    };

    /// <summary>Every collection tick while a game is loaded; scans every ScanSeconds.</summary>
    public static void Tick(Galaxy galaxy, Empire empire)
    {
        try
        {
            long date = Safe(() => galaxy.StarDate);
            string game = History.GameKey;
            if (game != null && game != key)
            {
                Open(game);
                Rewind(date);
                nextScan = 0;
            }
            else if (lastDate != long.MinValue && date < lastDate)
            {
                Rewind(date);
            }
            lastDate = date;
            double now = clock.Elapsed.TotalSeconds;
            if (now < nextScan || path == null)
            {
                return;
            }
            nextScan = now + ScanSeconds;
            Scan(galaxy, empire);
        }
        catch (Exception e)
        {
            if (errors++ < 10)
            {
                Log.Error("Chronicle: " + e);
            }
        }
    }

    public static void Reset()
    {
        key = null;
        lastDate = long.MinValue;
    }

    private static void Open(string game)
    {
        key = game;
        Directory.CreateDirectory(History.Folder);
        path = Path.Combine(History.Folder, game + ".chronicle.jsonl");
        entries.Clear();
        if (File.Exists(path))
        {
            foreach (string line in File.ReadLines(path))
            {
                try
                {
                    var e = JsonSerializer.Deserialize<Entry>(line, json);
                    if (e?.Key != null)
                    {
                        entries[e.Key] = e;
                    }
                }
                catch (JsonException)
                {
                }
            }
        }
        Log.Info($"Chronicle: {entries.Count} entries in {path}");
    }

    private static void Rewind(long date)
    {
        int before = entries.Count;
        foreach (var k in entries.Where(kv => kv.Value.D > date).Select(kv => kv.Key).ToList())
        {
            entries.Remove(k);
        }
        if (before != entries.Count && path != null)
        {
            File.WriteAllLines(path, entries.Values.OrderBy(e => e.D).Select(e => JsonSerializer.Serialize(e, json)));
            Log.Info($"Chronicle: back to {date} (an earlier save), {before - entries.Count} later entries dropped");
        }
    }

    private static void Add(List<string> lines, Entry e)
    {
        if (e.T == null || entries.ContainsKey(e.Key))
        {
            return;
        }
        entries[e.Key] = e;
        lines.Add(JsonSerializer.Serialize(e, json));
    }

    private static void Scan(Galaxy galaxy, Empire empire)
    {
        var sw = Stopwatch.StartNew();
        var lines = new List<string>();
        bool rewrite = false;
        int unplaced = 0;
        var probe = new List<string>();
        // The characters' histories: the same event can be in several (the leader and the governor of a new colony),
        // so it is kept once, with everyone who had it.
        foreach (var c in Copy(Safe(() => empire.Characters)))
        {
            if (c == null)
            {
                continue;
            }
            string name = Safe(() => c.Name);
            foreach (var ev in Copy(Safe(() => c.Events)))
            {
                if (ev == null || !kinds.TryGetValue(ev.Type, out string kind))
                {
                    continue;
                }
                var where = ev.StellarObject;
                int whereId = where is Ship ws ? ws.ShipId : where is Orb wo ? wo.OrbId : -1;
                string k = $"ev:{(int)ev.Type}:{ev.StarDate}:{whereId}:{ev.Index}:{(int)ev.TraitType}";
                if (kind == "character")
                {
                    k += ":" + c.CharacterId;
                }
                var (refType, refId) = Place(ev);
                if (entries.TryGetValue(k, out var had))
                {
                    if (name != null && had.Who != null && !had.Who.Contains(name) && had.Who.Count < 4)
                    {
                        had.Who.Add(name);
                    }
                    // Kept before the place was looked for elsewhere: it gets one now.
                    if (had.RefId == null && refId != null)
                    {
                        had.RefType = refType;
                        had.RefId = refId;
                        rewrite = true;
                    }
                    continue;
                }
                Add(lines, new Entry
                {
                    Key = k,
                    D = ev.StarDate,
                    K = kind,
                    T = Safe(() => TextHelper.ResolveDescriptionCharacterEvent(galaxy, ev.Type, ev.StellarObject, ev.Index, ev.SkillType, ev.TraitType, ev.Mission)),
                    Who = name == null ? null : new List<string> { name },
                    RefType = refType,
                    RefId = refId,
                });
                if (refId == null && !placeLogged && unplaced++ < 12)
                {
                    probe.Add($"{ev.Type} index {ev.Index} mission {Safe(() => ev.Mission?.MissionType.ToString())}");
                }
            }
        }
        // First contacts.
        foreach (var (ours, other) in DiplomacyView.Met(galaxy, empire))
        {
            long d = Safe(() => ours.FirstContactDate);
            if (d <= 0)
            {
                continue;
            }
            string otherName = Safe(() => other.Name);
            Add(lines, new Entry
            {
                Key = "contact:" + other.EmpireId,
                D = d,
                K = "contact",
                T = otherName,
                RefType = "empire",
                RefId = other.EmpireId,
            });
        }
        // The game's news and story messages (they expire, so they are kept as they come).
        foreach (var m in Copy(Safe(() => empire.Messages)))
        {
            if (m == null || (m.Type != EmpireMessageType.GalaxyNews && m.Type != EmpireMessageType.Story))
            {
                continue;
            }
            var (refType, refId) = Ref(m.RelatedObject);
            if (refId == null && m.LocationId > 0 && Safe(() => galaxy.Orbs.GetById(m.LocationId)) != null)
            {
                (refType, refId) = ("orb", m.LocationId);
            }
            if (refId == null && !placeLogged && unplaced++ < 12)
            {
                probe.Add($"message {m.SubType} location {m.LocationId} sender {m.SenderEmpireId} extra {m.ExtraValue}");
            }
            string mk = $"msg:{m.StarDate}:{m.Title}";
            if (entries.TryGetValue(mk, out var hadMsg))
            {
                if (hadMsg.RefId == null && refId != null)
                {
                    hadMsg.RefType = refType;
                    hadMsg.RefId = refId;
                    rewrite = true;
                }
                continue;
            }
            Add(lines, new Entry
            {
                Key = mk,
                D = m.StarDate,
                K = "galaxy",
                T = string.IsNullOrWhiteSpace(m.Title) ? m.Text : m.Title,
                RefType = refType,
                RefId = refId,
            });
        }
        if (rewrite && path != null)
        {
            File.WriteAllLines(path, entries.Values.OrderBy(e => e.D).Select(e => JsonSerializer.Serialize(e, json)));
        }
        else if (lines.Count > 0 && path != null)
        {
            File.AppendAllLines(path, lines);
        }
        if (!placeLogged)
        {
            placeLogged = true;
            Log.Info($"Chronicle places: {entries.Values.Count(e => e.RefId != null)} of {entries.Count} with a place"
                + (probe.Count > 0 ? "; without: " + string.Join(" | ", probe) : ""));
        }
        if (!logged)
        {
            logged = true;
            Log.Info($"Chronicle scan: {entries.Count} entries ({lines.Count} new) in {sw.Elapsed.TotalMilliseconds:0.0} ms; kinds "
                + string.Join(", ", entries.Values.GroupBy(e => e.K).Select(g => $"{g.Key}={g.Count()}")));
        }
    }

    private static (string, int?) Ref(StellarObject o) => o is Ship s ? ("ship", s.ShipId) : o is Orb b ? ("orb", b.OrbId) : (null, null);

    /// <summary>Where an event happened: its object, else the mission's target, else the nearest orb, else the
    /// empire the mission was against (opened on the Diplomacy tab).</summary>
    private static (string, int?) Place(CharacterEvent ev)
    {
        var r = Ref(ev.StellarObject);
        if (r.Item2 == null)
        {
            r = Ref(Safe(() => ev.Mission?.TargetStellarObject));
        }
        if (r.Item2 == null)
        {
            r = Ref(ev.NearestOrb);
        }
        if (r.Item2 == null && Safe(() => ev.Mission?.TargetEmpire) is { } target)
        {
            r = ("empire", target.EmpireId);
        }
        return r;
    }

    // ---- The page ----

    public static string Json()
    {
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            return galaxy == null || empire == null ? null : Build(galaxy, empire);
        }, 3000);
        return result == null ? "{\"loaded\":false,\"items\":[]}" : JsonSerializer.Serialize(result, json);
    }

    private static readonly int[] colonySteps = { 2, 5, 10, 20, 50, 100, 200 };
    private static readonly long[] popSteps = { 1_000_000_000, 5_000_000_000, 10_000_000_000, 25_000_000_000, 50_000_000_000, 100_000_000_000, 250_000_000_000 };

    internal sealed class Row
    {
        public string Date { get; set; }
        public long D { get; set; }
        public string Kind { get; set; }
        public string Text { get; set; }
        public List<string> Who { get; set; }
        public string RefType { get; set; }
        public int? RefId { get; set; }
        public string Color { get; set; }
        /// <summary>Battles: ships and fighters lost by each side.</summary>
        public int? LostOurs { get; set; }
        public int? LostTheirs { get; set; }
        /// <summary>Milestones: what and how much ("colonies", 10).</summary>
        public string What { get; set; }
        public long? Amount { get; set; }
    }

    private static object Build(Galaxy galaxy, Empire empire)
    {
        string Date(long d) => Safe(() => TextHelper.ResolveStarDateDescription(d));
        var items = entries.Values.Select(e => new Row
        {
            Date = Date(e.D),
            D = e.D,
            Kind = e.K,
            Text = e.T,
            Who = e.Who,
            RefType = e.RefType,
            RefId = e.RefId,
            Color = e.K == "contact" && e.RefId != null ? Safe(() => Hex(galaxy.Empires.GetById((short)e.RefId.Value)?.PrimaryColor)) : null,
        }).ToList();
        // Battles of the log where someone was lost.
        foreach (var r in Follow.Records)
        {
            int ours = r.Ours.Lost + r.Ours.CraftLost, theirs = r.Theirs.Lost + r.Theirs.CraftLost;
            if (ours + theirs == 0)
            {
                continue;
            }
            items.Add(new Row
            {
                Date = Date(r.Start),
                D = r.Start,
                Kind = "battle",
                Text = r.System,
                Who = r.Theirs.By?.Select(w => w.Name).Where(n => n != null).ToList(),
                RefType = r.StarId != null ? "orb" : null,
                RefId = r.StarId,
                Color = r.Theirs.By?.FirstOrDefault()?.Color,
                LostOurs = ours,
                LostTheirs = theirs,
            });
        }
        // Milestones and the years, from the monthly recorder.
        var months = History.Months();
        int colBest = 0;
        long popBest = 0;
        foreach (var (d, cols, pop) in months)
        {
            foreach (int step in colonySteps.Where(s => cols >= s && colBest < s))
            {
                items.Add(new Row { Date = Date(d), D = d, Kind = "milestone", What = "colonies", Amount = step });
            }
            foreach (long step in popSteps.Where(s => pop >= s && popBest < s))
            {
                items.Add(new Row { Date = Date(d), D = d, Kind = "milestone", What = "population", Amount = step });
            }
            colBest = Math.Max(colBest, cols);
            popBest = Math.Max(popBest, pop);
        }
        var years = months.GroupBy(m => Year(Date(m.date))).Where(g => g.Key != null).Select(g => new
        {
            year = g.Key,
            coloniesFrom = g.First().colonies,
            coloniesTo = g.Last().colonies,
            populationFrom = g.First().population,
            populationTo = g.Last().population,
        }).ToList();
        return new
        {
            loaded = true,
            empire = Safe(() => empire.Name),
            color = Safe(() => Hex(empire.PrimaryColor)),
            // The header: who the empire is, since when, under whom.
            race = Safe(() => galaxy.Races.GetById(empire.DominantRaceId)?.Name),
            leader = Copy(Safe(() => empire.Characters)).Where(c => c != null && Safe(() => c.Active) && c.PrimaryRole == CharacterRole.Leader).Select(c => Safe(() => c.Name)).FirstOrDefault(),
            leaderRole = Safe(() => TextHelper.ResolveDescription(CharacterRole.Leader, empire)),
            since = items.Count > 0 ? Date(items.Min(i => i.D)) : null,
            now = Date(Safe(() => galaxy.StarDate)),
            colonies = Copy(empire.Colonies).Count,
            population = Copy(empire.Colonies).Sum(o => Safe(() => (long?)o.Colony?.Population?.TotalAmount) ?? 0),
            items = items.OrderBy(i => i.D).ToList(),
            years,
        };
    }

    private static string Year(string date) => string.IsNullOrEmpty(date) ? null : date.Split('.')[0];

    private static string Hex(Stride.Core.Mathematics.Color? c) => c is { } v && v.A != 0 ? $"#{v.R:x2}{v.G:x2}{v.B:x2}" : null;
}
