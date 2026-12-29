using System.Diagnostics;
using DistantWorlds.Types;
using HarmonyLib;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The game's victory progress. Working it out goes over every empire and its race's goals: about 100 ms with 80 empires,
/// a visible hitch, and it was done each month for the history and every few seconds on the Diplomacy page. The game does
/// it for itself too (Galaxy.CheckVictoryConditions, Empire.CalculateDifficultyFactors), so its last result is kept and
/// used; we only ask for one when there is none recent.
/// </summary>
internal static class VictoryProgress
{
    private const double FreshSeconds = 120;

    private sealed record Known(Galaxy Galaxy, VictoryConditionSetProgressList List, long At);

    private static volatile Known known;
    private static int fromGame, ours;

    /// <summary>How often each happened, for /api/perf.</summary>
    public static object Counts => new { fromGame, ours };

    public static void Install(Harmony h) => h.Patch(
        AccessTools.Method(typeof(VictoryCondition), nameof(VictoryCondition.GenerateVictoryConditionProgresses)),
        postfix: new HarmonyMethod(typeof(VictoryProgress), nameof(Keep)));

    /// <summary>On whatever thread the game asked from: only keeps the reference (each call makes a new list).</summary>
    private static void Keep(Galaxy __0, VictoryConditionSet __1, bool __2, VictoryConditionSetProgressList __result)
    {
        // The third argument leaves out the empires not met: the game's own checks ask for all.
        if (!__2 && __result is { Count: > 0 } && __0 != null && ReferenceEquals(__1, __0.GlobalVictoryConditions))
        {
            known = new Known(__0, __result, Stopwatch.GetTimestamp());
            Interlocked.Increment(ref fromGame);
        }
    }

    /// <summary>The empires on the game's victory screen: ours and the ones we have met.</summary>
    public static List<VictoryConditionSetProgress> Of(Galaxy galaxy, Empire empire, VictoryConditionSet set)
    {
        var last = known;
        if (last == null || !ReferenceEquals(last.Galaxy, galaxy) || Stopwatch.GetElapsedTime(last.At).TotalSeconds > FreshSeconds)
        {
            Interlocked.Increment(ref ours);
            var list = Perf.Run("victory progress", () => Safe(() => VictoryCondition.GenerateVictoryConditionProgresses(galaxy, set, true)));
            last = new Known(galaxy, list, Stopwatch.GetTimestamp());
            known = last;
        }
        return Copy(last.List).Where(p => p.Empire != null && (p.Empire.EmpireId == empire.EmpireId
            || Safe(() => empire.Relations.ObtainRelation(galaxy, p.Empire.EmpireId)?.HaveMet == true))).ToList();
    }
}
