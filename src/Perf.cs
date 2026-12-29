using System.Diagnostics;
using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;

namespace DW2Overview;

/// <summary>
/// What the mod costs the game: the time and memory of each read on the game thread, and the length of the game's
/// frames with and without our work in them. Always on (two clock reads per measure); /api/perf shows it, ?reset=1
/// starts over. A slow read also goes to the log, so a player's report has it.
/// </summary>
internal static class Perf
{
    private const double SlowMs = 50;
    private const int SlowLogged = 30;

    private sealed class Entry
    {
        public long Count, Bytes, Over5, Over16;
        public double Sum, Max;

        public void Add(double ms, long bytes)
        {
            Count++;
            Sum += ms;
            Bytes += bytes;
            Max = Math.Max(Max, ms);
            Over5 += ms > 5 ? 1 : 0;
            Over16 += ms > 16.7 ? 1 : 0;
        }

        public object Row(string name) => new
        {
            name,
            count = Count,
            avg = Math.Round(Count == 0 ? 0 : Sum / Count, 3),
            max = Math.Round(Max, 2),
            over5 = Over5,
            over16 = Over16,
            kb = Math.Round(Count == 0 ? 0 : Bytes / 1024.0 / Count, 1),
        };
    }

    private static readonly object gate = new();
    private static readonly Dictionary<string, Entry> entries = new();
    private static Entry framesWith = new(), framesWithout = new();
    private static long since = Stopwatch.GetTimestamp(), lastFrame;
    private static double workThisFrame;
    private static int slow;
    private static int[] collections = Collections();
    private static TimeSpan pauses = GC.GetTotalPauseDuration();

    /// <summary>The last read that ran and when it ended, for the log if the game crashes.</summary>
    private static volatile string last = "nothing yet";
    private static volatile string running;
    private static long lastEnd;

    public static string Last => running != null ? $"{running} was running"
        : $"last read {last}, {Stopwatch.GetElapsedTime(Interlocked.Read(ref lastEnd)).TotalSeconds:0.0} s before";

    private static int[] Collections() => new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };

    /// <summary>Runs and measures one piece of work, on the game thread.</summary>
    public static T Run<T>(string name, Func<T> work)
    {
        string outer = running;
        running = name;
        long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            return work();
        }
        finally
        {
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            running = outer;
            last = name;
            Interlocked.Exchange(ref lastEnd, Stopwatch.GetTimestamp());
            Add(name, ms, GC.GetAllocatedBytesForCurrentThread() - bytes, outer == null);
        }
    }

    public static void Run(string name, Action work) => Run<object>(name, () =>
    {
        work();
        return null;
    });

    private static void Add(string name, double ms, long bytes, bool whole)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(name, out var entry))
            {
                entries[name] = entry = new Entry();
            }
            entry.Add(ms, bytes);
            // Work inside other work is already in the outer one's time.
            workThisFrame += whole ? ms : 0;
        }
        if (whole && ms > SlowMs && slow++ < SlowLogged)
        {
            Log.Warn($"Slow: {name} took {ms:0} ms.");
        }
    }

    /// <summary>Once per game update while a game runs: from one to the next is a frame, with what we did in it.</summary>
    public static void Frame(bool playing)
    {
        long now = Stopwatch.GetTimestamp();
        lock (gate)
        {
            if (playing && lastFrame != 0)
            {
                (workThisFrame > 1 ? framesWith : framesWithout).Add(Stopwatch.GetElapsedTime(lastFrame, now).TotalMilliseconds, 0);
            }
            workThisFrame = 0;
            lastFrame = playing ? now : 0;
        }
    }

    public static string Json(DWGame game, bool reset)
    {
        var empire = (game?.Renderer as ScaledRenderer)?.PlayerEmpire;
        var galaxy = game?.Galaxy;
        lock (gate)
        {
            var gc = Collections();
            string text = JsonSerializer.Serialize(new
            {
                mod = Core.Version,
                seconds = Math.Round(Stopwatch.GetElapsedTime(since).TotalSeconds, 1),
                status = game?.Status.ToString(),
                size = new
                {
                    systems = Snapshot.Safe(() => galaxy?.Systems.Count),
                    allShips = Snapshot.Safe(() => galaxy?.Ships.Count),
                    empires = Snapshot.Safe(() => galaxy?.Empires.Count),
                    ships = Snapshot.Safe(() => empire?.Ships.Count),
                    colonies = Snapshot.Safe(() => empire?.Colonies.Count),
                    messages = Snapshot.Safe(() => empire?.Messages.Count),
                },
                memory = new
                {
                    managedMb = GC.GetTotalMemory(false) >> 20,
                    processMb = Environment.WorkingSet >> 20,
                    collections = gc.Select((n, i) => n - collections[i]),
                    pauseMs = Math.Round((GC.GetTotalPauseDuration() - pauses).TotalMilliseconds),
                },
                victory = VictoryProgress.Counts,
                frames = new[] { framesWith.Row("with our work"), framesWithout.Row("without") },
                reads = entries.OrderByDescending(e => e.Value.Sum).Select(e => e.Value.Row(e.Key)),
            }, new JsonSerializerOptions { WriteIndented = true });
            if (reset)
            {
                entries.Clear();
                framesWith = new();
                framesWithout = new();
                since = Stopwatch.GetTimestamp();
                collections = gc;
                pauses = GC.GetTotalPauseDuration();
            }
            return text;
        }
    }
}
