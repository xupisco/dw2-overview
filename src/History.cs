using System.Globalization;
using System.Text;
using System.Text.Json;
using DistantWorlds.Types;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The empire over time, for the page's charts: one point every game month (Constants.YearDateUnits / 12 of
/// Galaxy.StarDate, 50 s at speed 1), recorded whether or not a page is open, so the series has no gaps.
///
/// One JSON Lines file per game in data\Logs\DW2Overview\history, named after the galaxy's RandomSeed and the
/// player's empire id. Loading an earlier save of the same game cuts the points after its date: that future
/// did not happen in the game now being played.
///
/// A point: {"d": star date, "cash", "flow" (cashflow a year), "priv" (private sector cash), "pop", "cols",
///           "res" (research a year), "resmax" (the most it could be with full funding; from 2026-12-03),
///           "r": {"resource id": [stock, rate in /s, rate used /s, level to maintain, sell price,
///                  the part of the stock at the colonies (from 2026-12-21)]},
///           "e": {"empire id": [their evaluation of us, ours of them, known colonies, their population, known money, known military strength,
///                  and for the empires in the game's victory screen: victory progress, share of the galaxy's economy, population, colonies]},
///           "vic": the player's own [victory progress, economy, population, colonies share]}
/// "e" holds the empires and pirates met by then, with the numbers the game's diplomacy panel shows (Empire Info).
/// Points recorded during development on 2026-11-29 may have "str" and other numbers in "e" (ignore them).
/// The page works out each resource's supply state from those, with the same rule as the Resources tab.
/// </summary>
internal static class History
{
    private const long StepUnits = Constants.YearDateUnits / 12;

    private static readonly object gate = new();
    private static readonly List<(long date, string json)> points = new();
    private static string key;
    private static string path;
    private static string resourcesJson = "[]";
    private static readonly Dictionary<int, (string name, string color, string kind)> empireNames = new();
    private static string namesPath;
    private static int epoch;
    private static long lastDate = long.MinValue;
    private static int errors;

    /// <summary>The game being played ("RandomSeed_EmpireId"), for other per-game files (the battle log); null before one loads.</summary>
    public static string GameKey => key;

    public static string Folder => Path.Combine(Core.OutDir, "history");

    /// <summary>The recorded months of this game (date, colonies, population), for the chronicle's milestones and years.</summary>
    public static List<(long date, int colonies, long population)> Months()
    {
        List<(long, string)> copy;
        lock (gate)
        {
            copy = points.ToList();
        }
        var list = new List<(long, int, long)>(copy.Count);
        foreach (var (date, json) in copy)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                int cols = root.TryGetProperty("cols", out var c) && c.TryGetInt32(out int ci) ? ci : -1;
                long pop = root.TryGetProperty("pop", out var p) && p.TryGetInt64(out long pi) ? pi : -1;
                list.Add((date, cols, pop));
            }
            catch (JsonException)
            {
            }
        }
        return list;
    }

    /// <summary>On the game thread, every collection tick (about once a second) while a game is loaded.</summary>
    public static void Tick(Galaxy galaxy, Empire empire)
    {
        try
        {
            long date = galaxy.StarDate;
            string gameKey = $"{Safe(() => galaxy.RandomSeed)}_{empire.EmpireId}";
            if (gameKey != key)
            {
                Open(galaxy, empire, gameKey);
            }
            if (lastDate != long.MinValue && date < lastDate)
            {
                Rewind(date);
            }
            if (lastDate == long.MinValue || date >= lastDate + StepUnits)
            {
                if (recording)
                {
                    return;
                }
                recording = true;
                Spread.Start("history", galaxy, Record(galaxy, empire, date, gameKey), e =>
                {
                    recording = false;
                    if (e != null && e is not OperationCanceledException && errors++ < 10)
                    {
                        Log.Error("History: " + e);
                    }
                });
            }
        }
        catch (Exception e)
        {
            if (errors++ < 10)
            {
                Log.Error("History: " + e);
            }
        }
    }

    /// <summary>A game was loaded (or another one): read its file, and the resource names for the page.</summary>
    private static void Open(Galaxy galaxy, Empire empire, string gameKey)
    {
        string dir = Path.Combine(Core.OutDir, "history");
        Directory.CreateDirectory(dir);
        var loaded = new List<(long, string)>();
        string file = Path.Combine(dir, gameKey + ".jsonl");
        if (File.Exists(file))
        {
            foreach (string line in File.ReadLines(file))
            {
                if (TryDate(line, out long d))
                {
                    loaded.Add((d, line));
                }
            }
            loaded.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        }
        var resources = new List<object>();
        foreach (var res in Copy(Safe(() => galaxy.Resources)))
        {
            var cats = new[] { ("fuel", Safe(() => res.IsFuel)), ("construction", Safe(() => res.IsConstruction)), ("luxury", Safe(() => res.IsLuxury)) }
                .Where(c => c.Item2).Select(c => c.Item1).ToList();
            resources.Add(new { id = res.ResourceId, name = Safe(() => res.Name), category = cats.FirstOrDefault() ?? "other", categories = cats });
        }
        var names = EmpireNames(galaxy, empire);
        string namesFile = Path.Combine(dir, gameKey + ".names.json");
        lock (gate)
        {
            // The factions met in this game, kept in a file so one that is gone (a pirate faction destroyed, an
            // empire conquered) keeps its name and kind in the charts; the ones met now overwrite theirs.
            empireNames.Clear();
            foreach (var kv in ReadNames(namesFile))
            {
                empireNames[kv.Key] = kv.Value;
            }
            foreach (var kv in names)
            {
                empireNames[kv.Key] = kv.Value;
            }
            namesPath = namesFile;
            WriteNames();
            key = gameKey;
            path = file;
            points.Clear();
            points.AddRange(loaded);
            lastDate = loaded.Count > 0 ? loaded[^1].Item1 : long.MinValue;
            resourcesJson = JsonSerializer.Serialize(resources);
            epoch++;
        }
        Log.Info($"History: {Safe(() => empire.Name)}, game {gameKey}: {loaded.Count} points in {file}");
    }

    /// <summary>An earlier save of this game: forget the points after its date, in memory and in the file.</summary>
    private static void Rewind(long date)
    {
        int before;
        lock (gate)
        {
            before = points.Count;
            points.RemoveAll(p => p.date > date);
            lastDate = points.Count > 0 ? points[^1].date : long.MinValue;
            epoch++;
            File.WriteAllLines(path, points.Select(p => p.json));
        }
        Log.Info($"History: back to {date} (an earlier save), {before - points.Count} later points dropped");
    }

    private static bool recording;

    /// <summary>One point, in steps: a faction at a time after our own numbers.</summary>
    private static IEnumerable<object> Record(Galaxy galaxy, Empire empire, long date, string gameKey)
    {
        var stock = Amounts(Safe(() => empire.CalculateTotalCargoLevels(empire.EmpireId)));
        var current = Amounts(Safe(() => empire.ResourceRatesCurrent));
        var required = Amounts(Safe(() => empire.ResourceRatesRequired));
        var maintain = Amounts(Safe(() => empire.CalculateTotalStockLevels(false)));
        var sell = Amounts(Safe(() => empire.ResourcePricesSell));

        var w = new StringBuilder(2048);
        w.Append("{\"d\":").Append(date);
        Field(w, "cash", Safe(() => empire.Economy.Money), 0);
        float flow = Safe(() => empire.CalculateCashflowActual(1f, true));
        if (!(Math.Abs(flow) < 1e12f) || flow == 0f)
        {
            // Right after a load the cached value is float.MaxValue, or 0 (seen 2026-11-27 on the first point): not computed yet.
            flow = Safe(() => empire.CalculateCashflowActual(1f, false));
        }
        Field(w, "flow", flow, 1);
        Field(w, "priv", Safe(() => empire.Economy.PrivateMoney), 0);
        long pop = 0;
        int cols = 0;
        var atColonies = new Dictionary<short, float>();
        foreach (var orb in Copy(empire.Colonies))
        {
            cols++;
            foreach (var c in Copy(Safe(() => orb.Colony?.Cargo)))
            {
                if (c.EmpireId == empire.EmpireId)
                {
                    atColonies[c.ResourceId] = atColonies.GetValueOrDefault(c.ResourceId) + (float)c.Amount;
                }
            }
            pop += Safe(() => (long?)orb.Colony?.Population?.TotalAmount) ?? 0;
        }
        w.Append(",\"pop\":").Append(pop).Append(",\"cols\":").Append(cols);
        Field(w, "res", Safe(() => empire.CalculateResearchPoints(true, true)), 1);
        Field(w, "resmax", Safe(() => empire.CalculateResearchPointsMaximum(true)), 1);
        yield return null;
        var victory = DiplomacyView.VictoryById(galaxy, empire);
        if (victory.TryGetValue(empire.EmpireId, out var mine))
        {
            w.Append(",\"vic\":[").Append(Opt(mine.total, 3)).Append(',').Append(Opt(mine.economy, 3)).Append(',').Append(Opt(mine.population, 3)).Append(',').Append(Opt(mine.territory, 3)).Append(']');
        }
        yield return null;
        w.Append(",\"r\":{");
        bool first = true;
        foreach (var res in Copy(Safe(() => galaxy.Resources)))
        {
            short id = res.ResourceId;
            float s = stock.GetValueOrDefault(id), c = current.GetValueOrDefault(id), q = required.GetValueOrDefault(id), m = maintain.GetValueOrDefault(id);
            if (s <= 0 && c <= 0 && q <= 0 && m <= 0 && !Safe(() => res.IsConstruction) && !Safe(() => res.IsFuel))
            {
                continue;
            }
            w.Append(first ? "" : ",").Append('"').Append(id).Append("\":[");
            w.Append(Num(s, 0)).Append(',').Append(Num(c, 3)).Append(',').Append(Num(q, 3)).Append(',').Append(Num(m, 0)).Append(',').Append(Num(sell.GetValueOrDefault(id), 1))
                .Append(',').Append(Num(atColonies.GetValueOrDefault(id), 0)).Append(']');
            first = false;
        }
        w.Append("},\"e\":{");
        first = true;
        foreach (var (ours, other) in DiplomacyView.Met(galaxy, empire))
        {
            yield return null;
            var info = DiplomacyView.Info(galaxy, ours, other);
            float them = Safe(() => ours.GetOtherRelation(galaxy)?.FactorsCurrent?.OverallEvaluation ?? float.NaN);
            float us = Safe(() => ours.FactorsCurrent?.OverallEvaluation ?? float.NaN);
            w.Append(first ? "" : ",").Append('"').Append(other.EmpireId).Append("\":[");
            w.Append(Opt(them, 1)).Append(',').Append(Opt(us, 1)).Append(',').Append(info.Colonies).Append(',').Append(info.Population)
                .Append(',').Append(Opt(info.Money, 0)).Append(',').Append(Opt(info.Military, 0));
            if (victory.TryGetValue(other.EmpireId, out var v))
            {
                w.Append(',').Append(Opt(v.total, 3)).Append(',').Append(Opt(v.economy, 3)).Append(',').Append(Opt(v.population, 3)).Append(',').Append(Opt(v.territory, 3));
            }
            w.Append(']');
            first = false;
        }
        w.Append("}}");
        var names = EmpireNames(galaxy, empire);
        string json = w.ToString();
        lock (gate)
        {
            // Another game or an earlier save meanwhile: this point is not of it.
            if (key != gameKey || (lastDate != long.MinValue && date <= lastDate))
            {
                yield break;
            }
            bool changed = false;
            foreach (var kv in names)
            {
                changed |= !empireNames.TryGetValue(kv.Key, out var had) || had != kv.Value;
                empireNames[kv.Key] = kv.Value;
            }
            if (changed)
            {
                WriteNames();
            }
            points.Add((date, json));
            lastDate = date;
            File.AppendAllText(path, json + "\n");
        }
    }

    /// <summary>
    /// GET /api/history: the points after "since" (a star date) when the page already has the earlier ones of this
    /// epoch; all of them otherwise (another game, or an earlier save loaded since).
    /// </summary>
    public static string Json(long? since, int? pageEpoch)
    {
        lock (gate)
        {
            if (key == null)
            {
                return "{\"loaded\":false,\"points\":[]}";
            }
            bool incremental = since != null && pageEpoch == epoch;
            var w = new StringBuilder(points.Count * 1600 + 512);
            w.Append("{\"loaded\":true,\"game\":\"").Append(key).Append("\",\"epoch\":").Append(epoch)
                .Append(",\"incremental\":").Append(incremental ? "true" : "false")
                .Append(",\"yearUnits\":").Append(Constants.YearDateUnits)
                .Append(",\"startStarDate\":").Append(Constants.StartStarDate)
                .Append(",\"step\":").Append(StepUnits)
                .Append(",\"resources\":").Append(resourcesJson)
                .Append(",\"empires\":").Append(JsonSerializer.Serialize(empireNames.ToDictionary(kv => kv.Key.ToString(), kv => new { name = kv.Value.name, color = kv.Value.color, kind = kv.Value.kind })))
                .Append(",\"points\":[");
            bool first = true;
            foreach (var (date, json) in points)
            {
                if (incremental && date <= since)
                {
                    continue;
                }
                w.Append(first ? "" : ",").Append(json);
                first = false;
            }
            return w.Append("]}").ToString();
        }
    }

    /// <summary>The names and colours of the empires met (destroyed ones too: their lines stay in the charts), and the player's.</summary>
    private static Dictionary<int, (string, string, string)> EmpireNames(Galaxy galaxy, Empire empire)
    {
        var names = new Dictionary<int, (string, string, string)> { [empire.EmpireId] = (Safe(() => empire.Name), Safe(() => Hex(empire.PrimaryColor)), "you") };
        foreach (var rel in Copy(Safe(() => empire.Relations)))
        {
            if (rel.HaveMet && rel.IndependentColonyOrbId <= 0 && rel.OtherIndependentColonyOrbId <= 0 && Safe(() => rel.GetOtherEmpire(galaxy)) is Empire other)
            {
                string kind = Safe(() => other.IsPirate) ? "pirate" : Safe(() => rel.IsMenace(galaxy)) ? "menace" : "empire";
                names[other.EmpireId] = (Safe(() => other.Name), Safe(() => Hex(other.PrimaryColor)), kind);
            }
        }
        return names;
    }

    private static Dictionary<int, (string, string, string)> ReadNames(string file)
    {
        var names = new Dictionary<int, (string, string, string)>();
        try
        {
            if (File.Exists(file))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var p in doc.RootElement.EnumerateObject())
                {
                    if (int.TryParse(p.Name, out int id))
                    {
                        string Get(string k) => p.Value.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                        names[id] = (Get("name"), Get("color"), Get("kind"));
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Warn("History names: " + e.Message);
        }
        return names;
    }

    /// <summary>Under the gate.</summary>
    private static void WriteNames()
    {
        try
        {
            File.WriteAllText(namesPath, JsonSerializer.Serialize(empireNames.ToDictionary(kv => kv.Key.ToString(), kv => new { name = kv.Value.name, color = kv.Value.color, kind = kv.Value.kind })));
        }
        catch (Exception e)
        {
            Log.Warn("History names: " + e.Message);
        }
    }

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static string Opt(float value, int digits) => float.IsFinite(value) ? Num(value, digits) : "null";

    private static string Opt(double? value, int digits) => value is double v && double.IsFinite(v) ? Math.Round(v, digits).ToString(CultureInfo.InvariantCulture) : "null";

    private static bool TryDate(string line, out long date)
    {
        date = 0;
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.TryGetProperty("d", out var d) && d.TryGetInt64(out date);
        }
        catch (JsonException)
        {
            return false;   // a line cut short when the game closed mid-write
        }
    }

    private static void Field(StringBuilder w, string name, float value, int digits)
    {
        if (float.IsFinite(value) && Math.Abs(value) < 1e12f)
        {
            w.Append(",\"").Append(name).Append("\":").Append(Num(value, digits));
        }
    }

    private static string Num(float value, int digits) =>
        float.IsFinite(value) ? Math.Round((double)value, digits).ToString(CultureInfo.InvariantCulture) : "0";

    private static Dictionary<short, float> Amounts(ResourceQuantityList list)
    {
        var amounts = new Dictionary<short, float>();
        foreach (var q in Copy(list))
        {
            amounts[q.ResourceId] = amounts.GetValueOrDefault(q.ResourceId) + q.Amount;
        }
        return amounts;
    }
}
