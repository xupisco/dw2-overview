using System.Diagnostics;
using DistantWorlds.Types;

namespace DW2Overview;

/// <summary>
/// Long reads in small steps, a few milliseconds a frame, so a big empire makes them last more frames instead of making
/// one frame long. A read is an iterator: every "yield return" is a place where the game may go on. On the game thread.
/// </summary>
internal static class Spread
{
    private const double FrameMs = 4;

    private sealed record Work(string Name, Galaxy Galaxy, IEnumerator<object> Steps, Action<Exception> Done, Func<bool> Abandoned);

    private static readonly Queue<Work> queue = new();

    /// <summary>"done" always comes once: null when it finished, else its error (OperationCanceledException if it was dropped).</summary>
    public static void Start(string name, Galaxy galaxy, IEnumerable<object> steps, Action<Exception> done, Func<bool> abandoned = null) =>
        queue.Enqueue(new Work(name, galaxy, steps.GetEnumerator(), done, abandoned));

    /// <summary>Once per game update: steps of each read in turn, until this frame's time is spent (at least one).</summary>
    public static void Frame(Galaxy galaxy)
    {
        long start = Stopwatch.GetTimestamp();
        while (queue.TryDequeue(out var work))
        {
            if (!ReferenceEquals(work.Galaxy, galaxy) || work.Abandoned?.Invoke() == true)
            {
                End(work, new OperationCanceledException());
                continue;
            }
            try
            {
                if (Perf.Run(work.Name, work.Steps.MoveNext))
                {
                    queue.Enqueue(work);
                }
                else
                {
                    End(work, null);
                }
            }
            catch (Exception e)
            {
                End(work, e);
            }
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds > FrameMs)
            {
                return;
            }
        }
    }

    /// <summary>The game is loading another: nothing of the last one goes on.</summary>
    public static void Clear()
    {
        while (queue.TryDequeue(out var work))
        {
            End(work, new OperationCanceledException());
        }
    }

    private static void End(Work work, Exception error)
    {
        try
        {
            work.Steps.Dispose();
            work.Done(error);
        }
        catch (Exception e)
        {
            Log.Error($"{work.Name}: {e}");
        }
    }
}
