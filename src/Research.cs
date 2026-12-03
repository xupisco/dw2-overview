using System.Text.Json;
using System.Text.Json.Serialization;
using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The Research page (/api/researchview): the empire's research numbers as the game's panel shows them (potential,
/// actual output and where the gap comes from), the queue and the projects available now with what the game's
/// tooltip tells (days left, crash program, what it brings), the research tree's own groups, the project the
/// game's "Recommend next project" button would pick, research stations and places with research bonuses, the
/// best component the empire has in each category, and what only this empire knows. Read on the game thread,
/// kept for 2 s. /api/researchpath?id= gives the shortest path to a project; POST /api/researchqueue changes the
/// queue through the game's own task (Empire.ExecuteTaskSetResearchQueue).
/// </summary>
internal static class ResearchView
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
    private static bool logged;

    // The game's recommendation is worked out at most every 10 s (it scores every available project).
    private static int recommendedId = -1;
    private static DateTime recommendedAt;

    // The research tree's groups (its filter buttons), from the game's research screen; when the screen was never
    // opened, from a tree made just to read them.
    private static ResearchTree groupTree;
    private static bool groupTreeTried;

    public static string Json()
    {
        lock (gate)
        {
            if (cachedJson != null && (DateTime.UtcNow - cachedAt).TotalSeconds < 2)
            {
                return cachedJson;
            }
        }
        var result = Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            return galaxy == null || empire == null ? null : Build(galaxy, empire);
        }, 3000);
        string text = result == null ? "{\"loaded\":false,\"items\":[]}" : JsonSerializer.Serialize(result, json);
        lock (gate)
        {
            cachedJson = text;
            cachedAt = DateTime.UtcNow;
        }
        return text;
    }

    /// <summary>A queue change from the page: drop the cached view so the next read shows it.</summary>
    public static void Invalidate()
    {
        lock (gate)
        {
            cachedJson = null;
        }
        recommendedId = -1;
    }

    /// <summary>The numbers of the game's research panel, for the dashboard too (cheap: the game's cached values).</summary>
    public static object Points(Empire empire)
    {
        // The gap between the two is funding: labs only work as far as research is funded (2026-12-03: funding
        // 1,102 of the 1,440 it can use, actual 79.8 of 84; CalculateUnutilizedResearchFromFunding gave 0).
        float funding = 0, fundingMax = 0;
        float actual = Safe(() => empire.CalculateResearchPoints(true, true, out _, out _, out funding, out fundingMax, out _));
        float potential = Safe(() => empire.CalculateResearchPointsMaximum(true));
        return new { potential = Num(potential), actual = Num(actual), funding = Num(funding), fundingMax = Num(fundingMax) };
    }

    private static object Build(Galaxy galaxy, Empire empire)
    {
        var research = Safe(() => empire.Research);
        if (research == null)
        {
            return new { loaded = true, items = new List<object>() };
        }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var tree = Tree();
        var groups = Groups(tree);
        int concurrent = Safe(() => empire.ConcurrentResearchProjects);

        // ---- The numbers of the game's research panel ----
        float pop = 0, labs = 0, funding = 0, fundingMax = 0, fundingAvailable = 0;
        float actual = Safe(() => empire.CalculateResearchPoints(true, true, out pop, out labs, out funding, out fundingMax, out fundingAvailable));
        float potPop = 0, potLabs = 0;
        float potential = Safe(() => empire.CalculateResearchPointsMaximum(true, out potPop, out potLabs));
        float potentialBase = Safe(() => empire.CalculateResearchPointsMaximum(false));
        float unfunded = Safe(() => empire.CalculateUnutilizedResearchFromFunding(true));
        float costPerPoint = Safe(() => empire.CalculateResearchFundingCostPerPoint());
        float maxFunding = Safe(() => empire.CalculateMaximumResearchFunding());
        float fundingNow = Safe(() => empire.CalculateResearchFunding(true));
        float fundAvail = 0, fundUsed = 0;
        Safe(() => { empire.CalculateResearchFundingAvailableAndActualAmounts(true, out fundAvail, out fundUsed); return 0; });
        var bonuses = BonusRows(Safe(() => empire.DetermineResearchBonuses(true, true)));
        var summary = new
        {
            potential = Num(potential),
            actual = Num(actual),
            potentialBase = Num(potentialBase),
            fromPopulation = Num(pop),
            fromLabs = Num(labs),
            potentialFromPopulation = Num(potPop),
            potentialFromLabs = Num(potLabs),
            funding = Num(funding),
            fundingMax = Num(fundingMax),
            fundingAvailable = Num(fundingAvailable),
            fundingWanted = Num(maxFunding),
            fundingNow = Num(fundingNow),
            fundingUsed = Num(fundUsed),
            unfunded = Num(unfunded),
            costPerPoint = Num(costPerPoint),
            concurrent,
            difficulty = Num(Safe(() => empire.DifficultyResearchSpeed)),
            cash = Num(Safe(() => empire.MoneyAvailable)),
            bonuses,
        };

        // ---- Projects: the queue, the ones available now, the latest researched ----
        var rows = new List<object>();
        var listed = new HashSet<int>();
        int order = 0;
        foreach (var p in Copy(Safe(() => research.ResearchQueue)))
        {
            order++;
            listed.Add(p.ResearchProjectId);
            rows.Add(Row(galaxy, empire, research, tree, p, order <= Math.Max(1, concurrent) ? "active" : "queued", order, true));
        }
        foreach (var p in Copy(Safe(() => research.NextProjects)))
        {
            if (listed.Add(p.ResearchProjectId))
            {
                rows.Add(Row(galaxy, empire, research, tree, p, "next", null, true));
            }
        }
        foreach (var p in Copy(Safe(() => research.LatestProjects)))
        {
            if (listed.Add(p.ResearchProjectId))
            {
                rows.Add(Row(galaxy, empire, research, tree, p, "latest", null, false));
            }
        }

        // ---- The groups: how far the empire is in each (only projects it can see) ----
        var perGroup = new Dictionary<string, (int done, int seen, float bonus)>();
        int visible = 0, researchedCount = 0;
        // ---- The tree: every project the empire can see, with its parents and tier, for the page's tree table ----
        // (the locked and researched ones carry what the table shows; the others are in items)
        var treeRows = new List<object>();
        var queuePos = new Dictionary<int, int>();
        foreach (var q in Copy(Safe(() => research.ResearchQueue)))
        {
            queuePos[q.ResearchProjectId] = queuePos.Count + 1;
        }
        var nextIds = Copy(Safe(() => research.NextProjects)).Select(x => (int)x.ResearchProjectId).ToHashSet();
        foreach (var p in Copy(Safe(() => research.Projects)))
        {
            if (!Safe(() => p.Enabled) || !(Safe(() => p.Visible) || Safe(() => p.Researched)))
            {
                continue;
            }
            visible++;
            var (gname, cat) = GroupOf(galaxy, tree, p);
            int pid = p.ResearchProjectId;
            bool isDone = Safe(() => p.Researched);
            int qpos = queuePos.GetValueOrDefault(pid);
            string tstate = isDone ? "done" : qpos > 0 ? (qpos <= Math.Max(1, concurrent) ? "active" : "queued") : nextIds.Contains(pid) ? "next" : "locked";
            var tdef = Safe(() => p.Definition);
            bool locked = tstate == "locked";
            treeRows.Add(new
            {
                id = pid,
                name = Safe(() => tdef?.Name),
                group = gname,
                state = tstate,
                order = qpos > 0 ? qpos : (int?)null,
                level = Safe(() => tdef?.Column),
                row = Num(Safe(() => tdef?.Row ?? float.NaN)),
                parents = Copy(Safe(() => p.ParentProjects)).Select(x => (int)x).ToList(),
                prereqs = Copy(Safe(() => p.PrerequisiteProjects)).Select(x => (int)x).ToList(),
                size = locked ? Num(Safe(() => tdef?.CalculateResearchSize(Safe(() => p.RepeatCount)) ?? float.NaN)) : null,
                days = locked ? Num(Safe(() => empire.CalculateDaysToResearch(p, true, true, out _))) : null,
                // The researched ones too: items has only the latest of them, and the page opens every line
                benefit = locked || isDone ? Text(Safe(() => p.ResolveBenefitDescription(galaxy, "\n"))) : null,
            });
            var g = perGroup.GetValueOrDefault(gname);
            g.seen++;
            if (Safe(() => p.Researched))
            {
                g.done++;
                researchedCount++;
            }
            if (g.bonus == 0 && cat != ComponentCategory.Undefined)
            {
                // A factor (1.2 = +20%, the general +20% included).
                float factor = Safe(() => empire.CalculateResearchBonusesForCategory(cat, true, true));
                g.bonus = factor > 0 ? factor - 1f : 0f;
            }
            perGroup[gname] = g;
        }
        var groupOrder = groups.Select(g => g.name).ToList();
        var groupRows = perGroup
            .OrderBy(kv => groupOrder.IndexOf(kv.Key) is int i && i >= 0 ? i : 999).ThenBy(kv => kv.Key)
            .Select(kv => new { name = kv.Key, researched = kv.Value.done, seen = kv.Value.seen, bonus = NonZero(kv.Value.bonus) })
            .ToList();

        // ---- The game's own recommendation (its "Recommend next project" button) ----
        object recommended = null;
        var screenPick = Safe(() => tree?.SuggestedProject);
        if (screenPick != null)
        {
            recommendedId = screenPick.ResearchProjectId;
            recommendedAt = DateTime.UtcNow;
        }
        else if (recommendedId < 0 || (DateTime.UtcNow - recommendedAt).TotalSeconds > 10)
        {
            // Only from what is not queued yet: given the queue, the game picks the project already being researched.
            var candidates = Safe(() => research.NextProjects?.GetProjectsNotInList(research.ResearchQueue)) ?? Safe(() => research.NextProjects);
            var pick = Safe(() => empire.SelectNextResearchProject(candidates, false, false, true));
            Log.Info($"Research recommended (game's pick from {candidates?.Count ?? 0} not queued): {Safe(() => pick?.Definition?.Name) ?? "none"}");
            recommendedId = pick?.ResearchProjectId ?? -1;
            recommendedAt = DateTime.UtcNow;
        }
        if (recommendedId >= 0)
        {
            var p = Project(research, recommendedId);
            if (p != null && !Safe(() => p.Researched))
            {
                bool queued = Copy(Safe(() => research.ResearchQueue)).Any(q => q.ResearchProjectId == recommendedId);
                recommended = new { id = recommendedId, name = Safe(() => p.Definition?.Name), queued };
            }
        }

        // ---- Research stations, and the places the game would put one ----
        var stations = new List<object>();
        var stationIds = new HashSet<int>();
        // As the game's research stations list: every research station and every other base with research labs (a
        // spaceport counts), most first. Empire.ResearchStations and Ship.Summary are rebuilt as the game runs, so right
        // after a load they can miss a station or read low: the role does not wait for that. The number is the larger of
        // the summary and CalculateTotalResearch(): the summary reads 0 after a load, the calculation reads 0 while it is
        // being built. Neither is the design's number (Design.Summary: 28 for a station the game's list showed as 17), so a
        // station being built with no number yet shows as being built, without one; the game fills it in as it runs.
        bool StationBuilding(Ship x) => Safe(() => x.IsUnderConstructionOrRepair);
        float StationResearch(Ship x) => Math.Max(Safe(() => x.Summary.Research), Safe(() => x.CalculateTotalResearch()));
        var stationLog = new List<string>();
        var researchBases = Copy(Safe(() => empire.ResearchStations))
            .Concat(Copy(Safe(() => empire.Ships)).Where(s => s != null && s.IsBase
                && (s.Role == ShipRole.ResearchStation || StationResearch(s) > 0)))
            .Where(s => s != null)
            .GroupBy(s => s.ShipId).Select(g => g.First())
            .OrderByDescending(StationResearch);
        foreach (var s in researchBases)
        {
            stationLog.Add($"{Safe(() => s.Name)} ({s.Role}) summary {Safe(() => s.Summary.Research)} calc {Safe(() => s.CalculateTotalResearch())} design {Safe(() => s.GetDesign()?.Summary?.Research)} mission {Safe(() => s.Mission?.Type.ToString())}");
            stationIds.Add(s.ShipId);
            var assigned = Copy(Safe(() => research.Projects)).FirstOrDefault(p => p.AssignedResearchStationId == s.ShipId);
            stations.Add(new
            {
                id = s.ShipId,
                name = Safe(() => s.Name),
                system = SystemName(galaxy, s),
                site = Safe(() => (s.Parent.Resolve(galaxy) as Orb)?.Name),
                research = StationResearch(s) is var sr && (sr > 0 || !StationBuilding(s)) ? Num(sr) : null,
                // Being built or repaired (IsUnderConstructionOrRepair, the "UnderConstruction" the ships page shows)
                building = StationBuilding(s) ? true : (bool?)null,
                project = assigned == null ? null : Safe(() => assigned.Definition?.Name),
                projectId = assigned?.ResearchProjectId,
                // The place's research bonus the station uses (the base panel's; Ship.Bonuses has none).
                bonuses = Texts(Safe(() => s.GetOrbBonusesForBase(empire, false)), b => Bonus.ResearchTypes.Contains(b.Type)),
            });
        }
        var queuedTargets = Copy(Safe(() => empire.QueuedResearchTargets)).Select(o => o.OrbId).ToHashSet();
        var targets = new List<object>();
        foreach (var t in Copy(Safe(() => (IEnumerable<PrioritizedTarget>)empire.ResearchTargets)).OrderByDescending(t => t.PriorityFactor).Take(12))
        {
            if (t.StellarObject is not Orb orb)
            {
                continue;
            }
            var known = Safe(() => orb.GetKnownBonusesByType(empire, BonusAppliesTo.Item, Bonus.ResearchSceneryTypes, false));
            if (Copy(known).Count == 0)
            {
                known = Safe(() => orb.GetKnownBonusesByType(empire, BonusAppliesTo.Undefined, Bonus.ResearchSceneryTypes, false));
            }
            targets.Add(new
            {
                id = orb.OrbId,
                name = Safe(() => orb.Name),
                system = SystemName(galaxy, orb),
                priority = Num(t.PriorityFactor),
                distance = Num(t.Distance),
                queued = queuedTargets.Contains(orb.OrbId) ? true : (bool?)null,
                bonuses = Texts(known, null),
            });
        }

        // ---- The best component the empire has per category (what new designs use) ----
        var best = new List<object>();
        var bestArray = Safe(() => research.BestComponentsPerCategory);
        for (int i = 0; bestArray != null && i < bestArray.Length; i++)
        {
            var comp = bestArray[i];
            if (comp == null)
            {
                continue;
            }
            var cat = (ComponentCategory)i;
            best.Add(new
            {
                category = cat.ToString(),
                categoryText = Safe(() => TextHelper.ResolveDescription(cat)) ?? cat.ToString(),
                name = Safe(() => comp.Name),
                id = (int)comp.ComponentId,
                level = (int)comp.Level,
            });
        }

        // ---- What only this empire knows (worth something in a trade), and the scientists' events ----
        var uncommon = Copy(Safe(() => research.ResolveUncommonLatestProjects(galaxy, empire)))
            .Select(p => new { id = (int)p.ResearchProjectId, name = Safe(() => p.Definition?.Name) }).ToList();
        object breakthrough = null;
        if (Safe(() => empire.CanSpendScientistCrashBreakthrough(out var bp, out _) ? bp : null) is ResearchProject crash)
        {
            breakthrough = new { id = (int)crash.ResearchProjectId, name = Safe(() => crash.Definition?.Name) };
        }
        object failure = null;
        if (Safe(() => empire.CanSpendScientistCriticalFailure(out var fp, out _) ? fp : null) is ResearchProject failed)
        {
            failure = new { id = (int)failed.ResearchProjectId, name = Safe(() => failed.Definition?.Name) };
        }
        sw.Stop();

        if (!logged)
        {
            logged = true;
            Log.Info($"Research view ({sw.Elapsed.TotalMilliseconds:0.0} ms): actual {actual} (population {pop}, labs {labs}, funding {funding}, funding max {fundingMax}, available {fundingAvailable}); "
                + $"potential {potential} (population {potPop}, labs {potLabs}; without bonuses {potentialBase}); unfunded {unfunded}; cost per point {costPerPoint}; max funding {maxFunding}; "
                + $"funding now {fundingNow} (available {fundAvail}, used {fundUsed}); difficulty {Safe(() => empire.DifficultyResearchSpeed)}; bonuses [{string.Join("; ", bonuses.Select(b => b.text))}]");
            Log.Info($"Research groups (tree from the {(ReferenceEquals(tree, UserInterfaceController.ResearchScreen) ? "screen" : tree == null ? "nowhere" : "mod")}): "
                + string.Join(", ", groups.Select(g => $"{g.name}=[{string.Join(" ", g.categories)}]")) + "; per group: "
                + string.Join(", ", groupRows.Select(g => $"{g.name} {g.researched}/{g.seen} bonus {g.bonus}")) + $"; visible {visible}, researched {researchedCount}");
            Log.Info($"Research recommended: {recommendedId} (screen {screenPick?.ResearchProjectId}); stations {stations.Count}; targets {targets.Count}; best components {best.Count}; uncommon {uncommon.Count}; "
                + $"breakthrough {(breakthrough != null)}, failure {(failure != null)}; stations: {string.Join(" | ", stationLog)}");
            CellProbe(galaxy, tree, research);
        }

        return new
        {
            loaded = true,
            collectedAt = DateTime.Now.ToString("HH:mm:ss"),
            ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1),
            concurrent,
            summary,
            items = rows,
            groups = groupRows,
            tree = treeRows,
            recommended,
            stations,
            targets,
            best,
            uncommon,
            breakthrough,
            failure,
            visible,
            researched = researchedCount,
            // What the path can aim at: this empire's tree, not every project of every race the Codex lists.
            reachable = Copy(Safe(() => research.Projects)).Where(p => Safe(() => p.Enabled) && !Safe(() => p.Researched))
                .Select(p => new { id = (int)p.ResearchProjectId, name = Safe(() => p.Definition?.Name) }).Where(p => p.name != null).ToList(),
        };
    }

    /// <summary>One project as the game's tooltip tells it; "full" adds what needs working out (days, crash program).</summary>
    private static object Row(Galaxy galaxy, Empire empire, ResearchSystem research, ResearchTree tree, ResearchProject p, string state, int? order, bool full)
    {
        var def = Safe(() => p.Definition);
        var (group, cat) = GroupOf(galaxy, tree, p);
        float days = full ? Safe(() => empire.CalculateDaysToResearch(p, true, true, out _)) : float.NaN;
        float crashCost = full ? Safe(() => p.CalculateCrashResearchProgramCost(galaxy, empire)) : float.NaN;
        float crashMin = float.NaN, crashMax = float.NaN;
        if (full)
        {
            Safe(() => { p.CalculateCrashResearchBonusRange(galaxy, empire, out crashMin, out crashMax); return 0; });
        }
        float others = full ? Safe(() => p.CalculateOthersResearchedRatio(galaxy, empire)) : float.NaN;
        float common = full ? Safe(() => empire.CalculateResearchSpeedupForCommon(galaxy, p)) : float.NaN;
        List<string> problems = null;
        if (full && state == "next")
        {
            List<string> reasons = null;
            bool can = Safe(() => research.CanEmpireResearch(galaxy, empire, p, true, true, true, out reasons));
            problems = can ? null : Copy(reasons).Where(r => !string.IsNullOrWhiteSpace(r)).ToList() is { Count: > 0 } list ? list : null;
        }
        var station = p.AssignedResearchStationId > 0 ? Safe(() => galaxy.Ships.GetById(p.AssignedResearchStationId)) : null;
        var init = Safe(() => def?.InitiationCost);
        int repeat = Safe(() => p.RepeatCount), repeatLimit = Safe(() => def?.RepeatableTechLimit ?? 0);
        return new
        {
            id = (int)p.ResearchProjectId,
            name = Safe(() => def?.Name),
            state,
            order,
            progress = Num(Safe(() => p.ProgressRatio)),
            size = Num(Safe(() => def?.CalculateResearchSize(repeat) ?? float.NaN)),
            speed = Num(Safe(() => p.Speed)),
            group,
            category = cat == ComponentCategory.Undefined ? null : cat.ToString(),
            level = Safe(() => def?.Column),
            days = Num(days),
            crashCost = Num(crashCost),
            crashMin = Num(crashMin),
            crashMax = Num(crashMax),
            crashAttempts = Safe(() => p.CrashAttempts) is int ca && ca > 0 ? ca : (int?)null,
            rushing = Safe(() => p.Rushing) ? true : (bool?)null,
            station = station == null ? null : Safe(() => station.Name),
            stationId = station?.ShipId,
            others = NonZero(others),
            common = common > 1.0001f ? Num(common) : null,
            initiation = Safe(() => init != null && init.HasPrice && !p.InitiationCostPaid ? TextHelper.ResolveDescription(init, ", ") : null),
            repeat = repeatLimit != 0 ? repeat : (int?)null,
            repeatLimit = repeatLimit != 0 ? repeatLimit : (int?)null,
            benefit = Text(Safe(() => p.ResolveBenefitDescription(galaxy, "\n"))),
            problems,
        };
    }

    /// <summary>The shortest path from what is researched to a project, as the game works it out (only projects the empire can see).</summary>
    public static string PathJson(int id)
    {
        var result = Commands.OnGameThread<object>(game =>
        {
            var galaxy = game.Galaxy;
            var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            var research = Safe(() => empire?.Research);
            if (galaxy == null || research == null)
            {
                return null;
            }
            var target = Project(research, id);
            if (target == null)
            {
                return new { loaded = true, id, error = "unknown project", items = new List<object>() };
            }
            var tree = Tree();
            var path = Copy(Safe(() => research.ResolveShortestPathToProjectFromResearched(target, galaxy, empire, false, true, true, true)));
            string how = "visible";
            if (path.Count == 0 && !Safe(() => target.Researched))
            {
                path = Copy(Safe(() => research.ResolveShortestPathToProjectFromResearched(target, galaxy, empire, false, true, false, true)));
                how = "any";
            }
            // A project available now has no steps before it: the game gives an empty path for it.
            if (path.Count == 0 && !Safe(() => target.Researched)
                && Copy(Safe(() => research.NextProjectsIncludingQueued)).Any(p => p.ResearchProjectId == id))
            {
                path.Add(target);
                how = "available now";
            }
            // Projects the tree does not show yet: the game gives no path, so walk their parents and prerequisites.
            if (path.Count == 0 && !Safe(() => target.Researched))
            {
                var walked = WalkPath(Copy(Safe(() => research.Projects)).GroupBy(p => (int)p.ResearchProjectId).ToDictionary(g => g.Key, g => g.First()), target, new Dictionary<int, List<ResearchProject>>(), new HashSet<int>());
                if (walked != null)
                {
                    path = walked;
                    how = "parents";
                }
            }
            if (path.Count > 0 && !path.Any(p => p.ResearchProjectId == id) && !Safe(() => target.Researched))
            {
                path.Add(target);
            }
            var queue = Copy(Safe(() => research.ResearchQueue)).Select(q => (int)q.ResearchProjectId).ToList();
            int concurrent = Safe(() => empire.ConcurrentResearchProjects);
            var steps = path.Select(p =>
            {
                int pos = queue.IndexOf(p.ResearchProjectId);
                string state = Safe(() => p.Researched) ? "latest" : pos >= 0 ? (pos < Math.Max(1, concurrent) ? "active" : "queued") : "path";
                return Row(galaxy, empire, research, tree, p, state, pos >= 0 ? pos + 1 : null, true);
            }).ToList();
            bool targetIncluded = path.Any(p => p.ResearchProjectId == id);
            if (path.Count == 0 && !Safe(() => target.Researched))
            {
                string Show(int x) { var q = Project(research, x); return q == null ? $"#{x}?" : $"{Safe(() => q.Definition?.Name)}{(Safe(() => q.Researched) ? " (researched)" : "")}{(Safe(() => q.Enabled) ? "" : " (disabled)")}"; }
                Log.Info($"Research path to {Safe(() => target.Definition?.Name)}: none; enabled {Safe(() => target.Enabled)}, visible {Safe(() => target.Visible)}; "
                    + $"parents [{string.Join(", ", Copy(Safe(() => target.ParentProjects)).Select(Show))}], prerequisites [{string.Join(", ", Copy(Safe(() => target.PrerequisiteProjects)).Select(Show))}]");
            }
            Log.Info($"Research path to {Safe(() => target.Definition?.Name)} ({how}): {path.Count} steps (target included {targetIncluded}):{string.Join(" > ", path.Select(p => Safe(() => p.Definition?.Name)))}");
            return new
            {
                loaded = true,
                id,
                name = Safe(() => target.Definition?.Name),
                researched = Safe(() => target.Researched),
                visible = Safe(() => target.Visible),
                // Not in this empire's tree (another race's, or left out when the tree was made).
                enabled = Safe(() => target.Enabled),
                targetIncluded,
                items = steps,
            };
        }, 3000);
        return result == null ? "{\"loaded\":false,\"items\":[]}" : JsonSerializer.Serialize(result, json);
    }

    /// <summary>
    /// Changes the research queue the way the game's screen does (its task, so the game's own rules apply):
    /// "append" adds to the end, "front" puts the projects first (in the order given), "up"/"down" move each one place, "remove" takes them out.
    /// Projects already researched, unknown or not allowed in the queue are skipped. Runs on the game thread.
    /// </summary>
    public static object SetQueue(DWGame game, List<int> ids, string mode)
    {
        var empire = (game.Renderer as ScaledRenderer)?.PlayerEmpire;
        var research = Safe(() => empire?.Research);
        if (game.Galaxy == null || research == null)
        {
            return new { done = false, error = "no game loaded" };
        }
        var current = Copy(research.ResearchQueue);
        var wanted = new List<ResearchProject>();
        var skipped = new List<string>();
        foreach (int id in ids.Distinct())
        {
            var p = Project(research, id);
            if (p == null)
            {
                skipped.Add($"#{id}");
                continue;
            }
            if (mode is not ("remove" or "up" or "down") && (Safe(() => p.Researched) || !Safe(() => p.CanBeQueuedForResearch(research))))
            {
                skipped.Add(Safe(() => p.Definition?.Name) ?? $"#{id}");
                continue;
            }
            wanted.Add(p);
        }
        var result = new List<ResearchProject>();
        if (mode == "remove")
        {
            result.AddRange(current.Where(q => !wanted.Any(w => w.ResearchProjectId == q.ResearchProjectId)));
        }
        else if (mode == "front")
        {
            result.AddRange(wanted);
            result.AddRange(current.Where(q => !wanted.Any(w => w.ResearchProjectId == q.ResearchProjectId)));
        }
        else if (mode is "up" or "down")
        {
            // One place each, as the arrows of the game's queue; two picked next to each other move together.
            result.AddRange(current);
            bool Picked(ResearchProject p) => wanted.Any(w => w.ResearchProjectId == p.ResearchProjectId);
            if (mode == "up")
            {
                for (int i = 1; i < result.Count; i++)
                {
                    if (Picked(result[i]) && !Picked(result[i - 1]))
                    {
                        (result[i - 1], result[i]) = (result[i], result[i - 1]);
                    }
                }
            }
            else
            {
                for (int i = result.Count - 2; i >= 0; i--)
                {
                    if (Picked(result[i]) && !Picked(result[i + 1]))
                    {
                        (result[i + 1], result[i]) = (result[i], result[i + 1]);
                    }
                }
            }
        }
        else
        {
            result.AddRange(current);
            result.AddRange(wanted.Where(w => !current.Any(q => q.ResearchProjectId == w.ResearchProjectId)));
        }
        var list = new ResearchProjectList();
        foreach (var p in result)
        {
            list.Add(p);
        }
        empire.ExecuteTaskSetResearchQueue(list);
        var after = Copy(research.ResearchQueue);
        string how = "task";
        if (!SameOrder(after, result))
        {
            // Seen in 0.8.1: the task left the queue as it was. The list is the game's own, the one its screen shows.
            how = "list";
            var queueList = research.ResearchQueue;
            queueList.Clear();
            foreach (var p in result)
            {
                queueList.Add(p);
            }
            after = Copy(research.ResearchQueue);
        }
        bool done = SameOrder(after, result);
        Log.Info($"Research queue {mode} [{string.Join(", ", ids)}] by {how}: asked {list.Count} → now {after.Count}: {string.Join(" > ", after.Select(p => Safe(() => p.Definition?.Name)))}"
            + (skipped.Count > 0 ? $"; skipped {string.Join(", ", skipped)}" : "") + (done ? "" : " (not as asked)"));
        Invalidate();
        return new { done, queue = after.Count, skipped, error = done ? null : "The game kept its queue as it was" };
    }

    /// <summary>
    /// The fewest projects from what is researched to this one: one of its parents (ParentProjects) and all its
    /// prerequisites (PrerequisiteProjects), each by its own shortest way; dependencies come first. Null if none reaches it.
    /// </summary>
    private static List<ResearchProject> WalkPath(Dictionary<int, ResearchProject> byId, ResearchProject p, Dictionary<int, List<ResearchProject>> memo, HashSet<int> visiting)
    {
        int id = p.ResearchProjectId;
        if (Safe(() => p.Researched))
        {
            return new List<ResearchProject>();
        }
        if (memo.TryGetValue(id, out var known))
        {
            return known;
        }
        if (!Safe(() => p.Enabled) || !visiting.Add(id))
        {
            return null;
        }
        List<ResearchProject> needs = new();
        bool blocked = false;
        foreach (int pre in Copy(Safe(() => p.PrerequisiteProjects)))
        {
            var preProject = byId.GetValueOrDefault(pre);
            var prePath = preProject == null ? null : WalkPath(byId, preProject, memo, visiting);
            if (prePath == null)
            {
                blocked = true;
                break;
            }
            Merge(needs, prePath);
        }
        List<ResearchProject> best = null;
        if (!blocked)
        {
            var parents = Copy(Safe(() => p.ParentProjects));
            if (parents.Count == 0)
            {
                best = new List<ResearchProject>(needs);
            }
            foreach (int parent in parents)
            {
                var parentProject = byId.GetValueOrDefault(parent);
                var parentPath = parentProject == null ? null : WalkPath(byId, parentProject, memo, visiting);
                if (parentPath == null)
                {
                    continue;
                }
                var candidate = new List<ResearchProject>(parentPath);
                Merge(candidate, needs);
                if (best == null || candidate.Count < best.Count)
                {
                    best = candidate;
                }
            }
            best?.Add(p);
        }
        visiting.Remove(id);
        memo[id] = best;
        return best;
    }

    private static void Merge(List<ResearchProject> into, List<ResearchProject> more)
    {
        foreach (var m in more)
        {
            if (!into.Any(x => x.ResearchProjectId == m.ResearchProjectId))
            {
                into.Add(m);
            }
        }
    }

    private static bool SameOrder(List<ResearchProject> a, List<ResearchProject> b) =>
        a.Count == b.Count && a.Select(p => p.ResearchProjectId).SequenceEqual(b.Select(p => p.ResearchProjectId));

    private static ResearchProject Project(ResearchSystem research, int id) =>
        Copy(Safe(() => research.Projects)).FirstOrDefault(p => p.ResearchProjectId == id);

    private static ResearchTree Tree()
    {
        var screen = Safe(() => UserInterfaceController.ResearchScreen);
        if (screen != null && Safe(() => screen.GroupCategories?.Count ?? 0) > 0)
        {
            return screen;
        }
        if (!groupTreeTried)
        {
            groupTreeTried = true;
            try
            {
                var t = new ResearchTree();
                t.GenerateFilterCategories();
                groupTree = t.GroupCategories?.Count > 0 ? t : null;
                Log.Info($"Research groups: a tree made by the mod has {t.GroupCategories?.Count ?? 0} groups.");
            }
            catch (Exception e)
            {
                Log.Warn("Research groups: could not make a tree to read them: " + e.Message);
            }
        }
        return screen ?? groupTree;
    }

    /// <summary>
    /// Probe (2026-12-03): the game's tree puts each project in a cell (Definition.Column = level, Row) and labels rows
    /// by category ("CONSTRUÇÃO"), which is not the first category of what the project gives. Logs the tree's private
    /// cell categories and row starts next to some projects' Column/Row, to see how to read the game's own grouping.
    /// </summary>
    private static void CellProbe(Galaxy galaxy, ResearchTree tree, ResearchSystem research)
    {
        try
        {
            if (tree == null)
            {
                Log.Info("Research cells: no tree.");
                return;
            }
            const System.Reflection.BindingFlags priv = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var cellField = typeof(ResearchTree).GetField("_CellCategories", priv);
            var cells = cellField?.GetValue(tree) as ComponentCategory[][];
            bool computed = false;
            if (cells == null && !ReferenceEquals(tree, UserInterfaceController.ResearchScreen))
            {
                Safe(() => { tree.CalculateCategoryGroupsPerCell(research); return 0; });
                cells = cellField?.GetValue(tree) as ComponentCategory[][];
                computed = true;
            }
            var starts = typeof(ResearchTree).GetField("_GroupRowStarts", priv)?.GetValue(tree) as List<List<int>>;
            var rows = typeof(ResearchTree).GetField("_ProjectDisplayRows", priv)?.GetValue(tree) as int[];
            Log.Info($"Research cells ({(computed ? "computed by the mod" : "as the tree has them")}): {(cells == null ? "none" : $"{cells.Length} outer, inner lengths [{string.Join(",", cells.Take(40).Select(c => c?.Length ?? -1))}]")}; "
                + $"row starts {(starts == null ? "none" : string.Join(" | ", starts.Select(l => string.Join(",", l))))}; display rows {(rows == null ? "none" : $"{rows.Length}: {string.Join(",", rows.Take(60))}")}");
            var names = new HashSet<string> { "Naves Civis Básicas", "Naves Civis Expandidas", "Estações Espaciais Básicas", "Estações Espaciais Expandidas", "Estações de Monitoramento", "Escoltas Aprimoradas", "Bases Defensivas", "Construção Aprimorada", "Destróieres Interestelares", "Armamentos de Feixe Iniciais", "Forças de Choque", "Blindagem" };
            foreach (var p in Copy(Safe(() => research.Projects)).Where(p => names.Contains(Safe(() => p.Definition?.Name) ?? "")))
            {
                var d = p.Definition;
                int col = Safe(() => d.Column);
                Log.Info($"Research cell of {d.Name} #{p.ResearchProjectId}: column {col}, row {Safe(() => d.Row)}; cell {CellCategory(tree, p)?.ToString() ?? "none"} → group {GroupOf(galaxy, tree, p).name}; first category {Safe(() => d.GetFirstComponentCategory(galaxy))}; "
                    + $"hulls {Safe(() => d.ShipHulls?.Count ?? 0)}, components {Safe(() => d.Components?.Count ?? 0)}, facilities {Safe(() => d.PlanetaryFacilityIds?.Count ?? 0)}");
            }
        }
        catch (Exception e)
        {
            Log.Warn("Research cells: " + e.Message);
        }
    }

    private static readonly System.Reflection.FieldInfo cellsField = typeof(ResearchTree).GetField("_CellCategories", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    private static readonly System.Reflection.FieldInfo displayRowsField = typeof(ResearchTree).GetField("_ProjectDisplayRows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    /// <summary>
    /// The category of the tree cell a project sits in (seen 2026-12-03): Definition.Row goes through the tree's
    /// _ProjectDisplayRows to the row shown, and _CellCategories[Definition.Column][that row] is the cell's category.
    /// Null when the tree has no cells yet (its screen never laid them out) or the project is outside them.
    /// </summary>
    private static ComponentCategory? CellCategory(ResearchTree tree, ResearchProject p)
    {
        if (tree == null || cellsField == null || displayRowsField == null)
        {
            return null;
        }
        try
        {
            var cells = cellsField.GetValue(tree) as ComponentCategory[][];
            var rows = displayRowsField.GetValue(tree) as int[];
            var d = p.Definition;
            if (cells == null || rows == null || d == null)
            {
                return null;
            }
            int row = (int)Math.Round(d.Row), col = d.Column;
            if (row < 0 || row >= rows.Length || rows[row] < 0 || col < 0 || col >= cells.Length || cells[col] == null || rows[row] >= cells[col].Length)
            {
                return null;
            }
            return cells[col][rows[row]];
        }
        catch
        {
            return null;
        }
    }

    private sealed record GroupDef(string name, List<string> categories);

    /// <summary>The tree's first group, "all projects": its only category is Undefined.</summary>
    private static bool IsAllGroup(IEnumerable<ComponentCategory> categories) =>
        Copy(categories).All(c => c == ComponentCategory.Undefined);

    private static List<GroupDef> Groups(ResearchTree tree)
    {
        var list = new List<GroupDef>();
        var cats = Safe(() => tree?.GroupCategories);
        var names = Safe(() => tree?.GroupCategoryNames);
        for (int i = 0; cats != null && i < cats.Count; i++)
        {
            if (cats[i] == null || IsAllGroup(cats[i]))
            {
                continue;
            }
            string name = names != null && i < names.Count ? names[i] : null;
            list.Add(new GroupDef(string.IsNullOrWhiteSpace(name) ? $"Group {i + 1}" : name, Copy(cats[i]).Select(c => c.ToString()).ToList()));
        }
        return list;
    }

    /// <summary>
    /// A project's group as the research tree's filter has it (from the category of what it brings); without the
    /// tree's groups, the game's research field for that category ("Weapons Research"...).
    /// </summary>
    private static (string name, ComponentCategory category) GroupOf(Galaxy galaxy, ResearchTree tree, ResearchProject p)
    {
        // As the game's tree places it: the category of its cell (the row label, "CONSTRUÇÃO"), its group by that.
        var cell = CellCategory(tree, p);
        if (cell is ComponentCategory cc)
        {
            if (cc == ComponentCategory.Undefined)
            {
                return ("Other", cc);
            }
            string cellName = null;
            var cellGroup = Safe(() => tree.GetGroupCategory(cc, out cellName));
            if (!string.IsNullOrWhiteSpace(cellName) && cellGroup != ComponentCategory.Undefined)
            {
                return (cellName, cc);
            }
        }
        var cat = Safe(() => p.Definition?.GetFirstComponentCategory(galaxy) ?? ComponentCategory.Undefined);
        // A project with no component category would land in the tree's "all projects" group (its only category is Undefined).
        if (tree != null && cat != ComponentCategory.Undefined)
        {
            string name = null;
            var group = Safe(() => tree.GetGroupCategory(cat, out name));
            if (!string.IsNullOrWhiteSpace(name) && group != ComponentCategory.Undefined)
            {
                return (name, cat);
            }
            var cats = Safe(() => tree.GroupCategories);
            var names = Safe(() => tree.GroupCategoryNames);
            for (int i = 0; cats != null && names != null && i < cats.Count && i < names.Count; i++)
            {
                if (cats[i] != null && !IsAllGroup(cats[i]) && (cats[i].Contains(cat) || cats[i].Contains(group)))
                {
                    return (names[i], cat);
                }
            }
        }
        if (cat == ComponentCategory.Undefined)
        {
            return ("Other", cat);
        }
        var bonus = Safe(() => ResearchSystem.ResolveResearchBonusTypeForComponentCategory(cat));
        return (Text(Safe(() => TextHelper.ResolveDescription(bonus))) ?? bonus.ToString(), cat);
    }

    private sealed record BonusRow(string text, string type, double? amount, List<string[]> sources);

    private static List<BonusRow> BonusRows(BonusList bonuses)
    {
        var rows = new List<BonusRow>();
        foreach (var b in Copy(bonuses))
        {
            var sources = new List<string[]>();
            var names = Copy(Safe(() => b.Sources));
            var amounts = Safe(() => b.SourceAmounts);
            for (int i = 0; i < names.Count; i++)
            {
                float a = amounts != null && i < amounts.Count ? amounts[i] : float.NaN;
                sources.Add(new[] { names[i], float.IsFinite(a) ? a.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : null });
            }
            rows.Add(new BonusRow(Text(Safe(() => TextHelper.ResolveDescription(b))) ?? $"{b.Type} {b.Amount:0.##}", b.Type.ToString(), Num(b.Amount), sources.Count > 0 ? sources : null));
        }
        return rows;
    }

    private static List<string> Texts(BonusList bonuses, Func<Bonus, bool> keep)
    {
        var list = Copy(bonuses).Where(b => keep == null || keep(b)).Select(b => Text(Safe(() => TextHelper.ResolveDescription(b)))).Where(t => t != null).ToList();
        return list.Count > 0 ? list : null;
    }

    private static string Text(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static double? Num(float value) => float.IsFinite(value) && Math.Abs(value) < 1e12f ? Math.Round(value, 4) : null;
    private static double? NonZero(float value) => float.IsFinite(value) && Math.Abs(value) > 0.0001f ? Math.Round(value, 4) : null;
}
