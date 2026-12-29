using System.Globalization;
using System.Text;
using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Input;

namespace DW2Overview;

/// <summary>
/// The command palette inside the game (option InGamePalette, on by default): Ctrl+K opens it, typing searches
/// what the empire knows (Views.Index, as the page's palette) and the game's own shortcuts (with > first, only them).
/// Enter or a click selects it, with Ctrl the camera goes there too, or runs the shortcut; Esc closes. Characters and
/// empires open their details, research projects the research screen. Before anything is typed it lists the last ones
/// chosen here, then the empire's own things. Tab keeps only what is in the row's system, or of its kind.
/// While it is open every key is taken at UserInterfaceController.AcceptKeyboardInput, which the game asks before
/// any of its own shortcuts (FINDINGS.md, "Teclado e campos de texto do jogo").
/// </summary>
internal static class InGamePalette
{
    private const int MaxRows = 10;
    private const int MaxQuery = 48;
    private const int MaxRecent = 8;
    private const int MaxResults = 300;
    private const string Command = "command", Project = "research", Person = "character", Faction = "empire", Group = "group";

    internal sealed class Item
    {
        public string Type;
        public int Id;
        public string Name, Detail;
        public string FoldedName, FoldedKind, FoldedSystem;
        /// <summary>As written on screen: what Tab groups by.</summary>
        public string Kind, System;
        /// <summary>Own things rank a little higher, what is over and done (researched projects) lower.</summary>
        public bool Own, Done;
        /// <summary>What it is doing, read only for the rows on screen (MissionOf), and when it was read.</summary>
        public string Mission;
        public long MissionAt;
    }

    /// <summary>Only what is in one system, or of one kind; null: everything.</summary>
    internal sealed record Scope(bool BySystem, string Value)
    {
        public bool Has(Item i) => i.Type != Command && (BySystem ? i.System : i.Kind) == Value;
    }

    private static Scope scope;
    /// <summary>The system or kind that starts with what is typed: shown in the field, Tab goes into it.</summary>
    private static Scope completion;
    private static int completionCount;

    // A held arrow, page key or Backspace: the engine passes on the first press only.
    private const int RepeatDelay = 400, RepeatEvery = 35;
    private static Keys held = Keys.None;
    private static bool heldCtrl;
    private static long repeatAt;

    private static bool open;
    /// <summary>After closing, keys still held (Enter, Esc, K) stay ours until released, so no shortcut fires.</summary>
    private static bool draining;
    private static bool failed;
    private static string query = "";
    private static int selected, first;
    private static List<Item> items = new();
    private static List<Item> results = new();
    /// <summary>The last places chosen in this game, newest first.</summary>
    private static readonly List<(string type, int id)> recent = new();
    private static WeakReference<Galaxy> recentGalaxy;
    /// <summary>What is selected in the game when it opens: not offered as the last place, we are there.</summary>
    private static (string type, int id) current;
    /// <summary>How many of the results are last places: a line separates them from the rest.</summary>
    private static int recentShown;
    private static RectangleF panel;
    private static float rowsTop, rowHeight;
    /// <summary>The space the line under the last places takes, and the row on screen it comes before (0: not in view).</summary>
    private static float gap;
    private static int gapRow;
    private static Point lastMouse;

    public static void Install(Harmony h)
    {
        var ui = typeof(UserInterfaceController);
        h.Patch(AccessTools.Method(ui, nameof(UserInterfaceController.AcceptKeyboardInput)), prefix: Mine(nameof(KeyboardPrefix)));
        h.Patch(AccessTools.Method(ui, nameof(UserInterfaceController.DrawPostScene)), postfix: Mine(nameof(DrawPostfix)));
        h.Patch(AccessTools.Method(ui, nameof(UserInterfaceController.DoMouseDown)), prefix: Top(nameof(MouseDownPrefix)));
        h.Patch(AccessTools.Method(ui, nameof(UserInterfaceController.DoMouseUp)), prefix: Top(nameof(MouseUpPrefix)));
        h.Patch(AccessTools.Method(ui, nameof(UserInterfaceController.DoMouseHeldDown)), prefix: Top(nameof(MouseHeldPrefix)));
        h.Patch(AccessTools.Method(ui, nameof(UserInterfaceController.DoScrollWheel)), prefix: Top(nameof(WheelPrefix)));

        static HarmonyMethod Mine(string name) => new(typeof(InGamePalette), name);
        // Drawn over everything, so its clicks come first too: Settings Keeper starts a column drag in the Designs list below.
        static HarmonyMethod Top(string name) => new(typeof(InGamePalette), name) { priority = Priority.First };
    }

    // ---- Keyboard ----

    private static bool KeyboardPrefix(Keys[] keysDown, bool shiftDown, bool capsLockOn, bool ctrlDown, ref bool __result)
    {
        if (failed)
        {
            return true;
        }
        try
        {
            if (draining)
            {
                draining = keysDown is { Length: > 0 };
                __result = draining;
                return !draining;
            }
            var game = Galaxy.Game as DWGame;
            var events = game?.Input?.KeyEvents;
            if (!open)
            {
                if (!ctrlDown || events == null || !events.Any(e => e.IsDown && e.RepeatCount == 0 && e.Key == Keys.K) || !CanOpen(game))
                {
                    return true;
                }
                Perf.Run("in-game palette: open", () => Open(game));
                __result = true;
                return false;
            }
            if (Empire(game) == null)
            {
                Close();
                return true;
            }
            foreach (var e in events ?? Array.Empty<KeyEvent>())
            {
                if (e.IsDown && e.RepeatCount == 0 && Repeats(e.Key))
                {
                    held = e.Key;
                    heldCtrl = ctrlDown;
                    repeatAt = Environment.TickCount64 + RepeatDelay;
                }
                if (e.IsDown && open && (e.RepeatCount == 0 || !Repeats(e.Key)))
                {
                    HandleKey(e.Key, e.RepeatCount > 0, shiftDown, capsLockOn, ctrlDown);
                }
            }
            __result = true;
            return false;
        }
        catch (Exception e)
        {
            Fail("keyboard", e);
            return true;
        }
    }

    private static bool Repeats(Keys key) => key is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.BackSpace;

    /// <summary>Every frame while open. A slow frame gives one repeat, not the ones it missed.</summary>
    internal static void RepeatHeld(Func<Keys, bool> isDown, long now)
    {
        if (held == Keys.None)
        {
            return;
        }
        if (!isDown(held))
        {
            held = Keys.None;
        }
        else if (now >= repeatAt)
        {
            repeatAt = now + RepeatEvery;
            HandleKey(held, true, false, false, heldCtrl);
        }
    }

    /// <summary>The palette's own few words follow the game's: in Portuguese when the translation mod (DW2PtBr) is on.</summary>
    private static bool portuguese;

    private static string Say(string english, string translated) => portuguese ? translated : english;

    private static Empire Empire(DWGame game) => game?.Galaxy == null ? null : (game.Renderer as ScaledRenderer)?.PlayerEmpire;

    /// <summary>Not while typing in one of the game's fields, answering a dialog or choosing a shortcut's key.</summary>
    private static bool CanOpen(DWGame game) => Empire(game) != null && !Snapshot.Busy(game) && UserInterfaceController.ActiveTextBox == null
        && !UserInterfaceController.ModalFileDialogActive && !UserInterfaceController.ModalMessageDialogActive
        && ((ScaledRenderer)game.Renderer).EditKeyMapping == null;

    private static void Open(DWGame game)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        portuguese = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "DW2PtBr");
        if (recentGalaxy == null || !recentGalaxy.TryGetTarget(out var galaxy) || !ReferenceEquals(galaxy, game.Galaxy))
        {
            recent.Clear();
            recentGalaxy = new WeakReference<Galaxy>(game.Galaxy);
        }
        current = DWRendererBase.SelectionPanel?.Item switch
        {
            Fleet fleet => ("fleet", fleet.FleetId),
            Ship ship => ("ship", ship.ShipId),
            Orb orb => ("orb", orb.OrbId),
            _ => default,
        };
        SetItems(Views.Index(game.Galaxy, Empire(game), out _).Select(ToItem).Concat(Extra("characters", () => PersonItems(game)))
            .Concat(Extra("empires", () => FactionItems(game))).Concat(Extra("research", () => ProjectItems(game))).Concat(CommandItems(game)));
        open = true;
        Log.Info($"In-game palette: {items.Count} items ({items.Count(i => i.Type == Command)} commands) in {watch.Elapsed.TotalMilliseconds:0.0} ms");
    }

    private static void Close()
    {
        open = false;
        draining = true;
        held = Keys.None;
        items = new();
        results = new();
    }

    internal static void SetItems(IEnumerable<Item> all)
    {
        items = all.Where(i => !string.IsNullOrEmpty(i.Name)).ToList();
        query = "";
        scope = null;
        Refresh();
    }

    internal static void HandleKey(Keys key, bool repeat, bool shift, bool capsLock, bool ctrl)
    {
        switch (key)
        {
            case Keys.Escape:
                Close();
                return;
            case Keys.K when ctrl:
                if (!repeat)
                {
                    Close();
                }
                return;
            case Keys.Enter or Keys.NumPadEnter:
                if (!repeat)
                {
                    Go(selected, ctrl);
                }
                return;
            case Keys.Tab:
                if (!repeat && TabScope() is { } into)
                {
                    Enter(into);
                }
                return;
            case Keys.Up:
                Move(-1);
                return;
            case Keys.Down:
                Move(1);
                return;
            case Keys.PageUp:
                Move(-MaxRows);
                return;
            case Keys.PageDown:
                Move(MaxRows);
                return;
            case Keys.BackSpace:
                if (query.Length > 0)
                {
                    query = ctrl ? query[..(query.TrimEnd().LastIndexOf(' ') + 1)] : query[..^1];
                    Refresh();
                }
                else if (scope != null && !repeat)
                {
                    Enter(null);
                }
                return;
        }
        if (ctrl)
        {
            return;
        }
        string text = KeyHelper.GetCharacterForKey(key, shift, capsLock, false);
        if (text is { Length: 1 } && !char.IsControl(text[0]) && query.Length < MaxQuery && !(text == " " && query.Length == 0))
        {
            query += text;
            Refresh();
        }
    }

    private static void Enter(Scope into)
    {
        scope = into;
        query = "";
        Refresh();
    }

    /// <summary>What Tab opens now: what the field completes to while the first row is the chosen one, else the row's.</summary>
    private static Scope TabScope() => selected == 0 && completion != null ? completion : selected < results.Count ? ScopeOf(results[selected]) : null;

    /// <summary>The shortest name that starts with what is typed, systems before kinds.</summary>
    private static void Complete(string q)
    {
        completion = null;
        if (scope != null || q.Length < 2 || q.StartsWith('>'))
        {
            return;
        }
        completion = Best(true) ?? Best(false);
        if (completion != null)
        {
            completionCount = items.Count(completion.Has);
        }

        Scope Best(bool bySystem) => items.Where(i => i.Type != Command && !string.IsNullOrEmpty(bySystem ? i.System : i.Kind)
                && (bySystem ? i.FoldedSystem : i.FoldedKind).StartsWith(q, StringComparison.Ordinal))
            .Select(i => bySystem ? i.System : i.Kind).Distinct().OrderBy(v => v.Length).ThenBy(v => v, StringComparer.CurrentCultureIgnoreCase)
            .Select(v => new Scope(bySystem, v)).FirstOrDefault();
    }

    /// <summary>What Tab opens from a row: a place's or ship's system, else everything of the same kind. Null if we are in it.</summary>
    private static Scope ScopeOf(Item item)
    {
        var into = item.Type switch
        {
            Command => null,
            Group => new Scope(false, item.Name),
            _ when OnMap(item) && !string.IsNullOrEmpty(item.System) => new Scope(true, item.System),
            _ => string.IsNullOrEmpty(item.Kind) ? null : new Scope(false, item.Kind),
        };
        return into == scope ? null : into;
    }

    private static bool OnMap(Item item) => item.Type is "orb" or "ship" or "fleet";

    private static void Move(int by)
    {
        if (results.Count == 0)
        {
            return;
        }
        selected = Math.Clamp(selected + by, 0, results.Count - 1);
        first = Math.Clamp(first, selected - MaxRows + 1, selected);
    }

    private static void Go(int index, bool moveCamera)
    {
        if (index < 0 || index >= results.Count)
        {
            return;
        }
        var item = results[index];
        switch (item.Type)
        {
            case Group:
                Enter(ScopeOf(item));
                return;
            case Command:
                Commands.PressKey(item.Id);
                break;
            case Project:
                Commands.OpenResearch(item.Id);
                break;
            case Person or Faction:
                Commands.ShowDetails(item.Type, item.Id, moveCamera);
                break;
            default:
                Commands.GoTo(item.Type, item.Id, moveCamera);
                break;
        }
        if (item.Type != Command)
        {
            Remember(item.Type, item.Id);
        }
        Close();
    }

    internal static void Remember(string type, int id)
    {
        recent.Remove((type, id));
        recent.Insert(0, (type, id));
        if (recent.Count > MaxRecent + 1)
        {
            recent.RemoveAt(recent.Count - 1);
        }
    }

    /// <summary>
    /// The player's shortcuts, also the ones with no key, by the game's own descriptions. Not the cockpit's, nor the
    /// ones that act while held (moving the view): one press of those does next to nothing.
    /// </summary>
    private static IEnumerable<Item> CommandItems(DWGame game)
    {
        var mappings = game.DWSettings?.KeyMappings;
        for (int i = 0; i < (mappings?.Count ?? 0); i++)
        {
            var m = mappings[i];
            if (m == null || m.AllowContinuous || m.CockpitTaskType != CockpitTaskType.Undefined
                || (m.TaskType == GameTaskType.Undefined && m.UiSection == DrawDetailType.Undefined))
            {
                continue;
            }
            string name = Commands.Describe(game.Galaxy, m) ?? (m.TaskType != GameTaskType.Undefined ? m.TaskType.ToString() : m.UiSection.ToString());
            string key = string.IsNullOrEmpty(m.KeyName) ? m.Key.ToString() : m.KeyName.Length == 1 ? m.KeyName.ToUpperInvariant() : m.KeyName;
            yield return new Item
            {
                Type = Command,
                Id = i,
                Name = name,
                Detail = m.Key == Keys.None ? "" : (m.ShiftActive ? "Shift+" : "") + key,
                FoldedName = Fold(name),
            };
        }
    }

    /// <summary>One of the lists beside the index: without it the palette still opens.</summary>
    private static List<Item> Extra(string what, Func<IEnumerable<Item>> read)
    {
        try
        {
            return read().ToList();
        }
        catch (Exception e)
        {
            if (logged++ < 10)
            {
                Log.Warn($"In-game palette without {what}: {e.Message}");
            }
            return new();
        }
    }

    private static int logged;

    /// <summary>The empire's own characters, with where they are.</summary>
    private static IEnumerable<Item> PersonItems(DWGame game)
    {
        var empire = Empire(game);
        foreach (var c in Snapshot.Copy(empire.Characters))
        {
            if (c is { Active: true })
            {
                yield return New(Person, c.CharacterId, c.Name, Snapshot.Safe(() => TextHelper.ResolveDescription(c.PrimaryRole, empire)) ?? c.PrimaryRole.ToString(),
                    Snapshot.Safe(() => CharactersView.Place(game.Galaxy, c.Parent).name), own: true);
            }
        }
    }

    /// <summary>The empires and pirates the empire has met.</summary>
    private static IEnumerable<Item> FactionItems(DWGame game) => DiplomacyView.Met(game.Galaxy, Empire(game)).Select(m => New(Faction, m.other.EmpireId,
        m.other.Name, TextResolver.GetText(m.other.IsPirate ? "Pirates" : "Empire"), Snapshot.Safe(() => game.Galaxy.Races.GetById(m.other.DominantRaceId)?.Name)));

    /// <summary>The projects the research screen shows: not the ones the game keeps hidden.</summary>
    private static IEnumerable<Item> ProjectItems(DWGame game)
    {
        string kind = TextResolver.GetText("Research"), done = TextResolver.GetText("Completed");
        foreach (var p in Snapshot.Copy(Empire(game).Research?.Projects))
        {
            if (p is { Enabled: true } && (p.Visible || p.Researched))
            {
                float progress = Snapshot.Safe(() => p.ProgressRatio);
                var item = New(Project, p.ResearchProjectId, p.Definition?.Name, kind, p.Researched ? done : progress > 0f ? $"{Math.Min(99, (int)(progress * 100f))}%" : null);
                item.Done = p.Researched;
                yield return item;
            }
        }
    }

    private static Item New(string type, int id, string name, string kind, string more, bool own = false) => new()
    {
        Type = type,
        Id = id,
        Name = name,
        Kind = kind,
        Detail = string.Join("  ·  ", new[] { kind, more }.Where(s => !string.IsNullOrEmpty(s))),
        FoldedName = Fold(name),
        FoldedKind = Fold(kind),
        FoldedSystem = Fold(more),
        Own = own,
    };

    // ---- Search: the page's ranking (fuzzy and paletteResults in index.html) ----

    private static Item ToItem(IndexRow row)
    {
        string kind = KindText(row);
        string system = row.System == row.Name ? null : row.System;
        return new Item
        {
            Type = row.Type,
            Id = row.Id,
            Name = row.Name,
            Detail = string.Join("  ·  ", new[] { kind, system }.Where(s => !string.IsNullOrEmpty(s))),
            FoldedName = Fold(row.Name),
            FoldedKind = Fold(kind),
            FoldedSystem = Fold(row.System),
            Kind = kind,
            System = row.System,
            Own = row.Own,
        };
    }

    /// <summary>The kind in the game's own words, so it follows the game's language.</summary>
    private static string KindText(IndexRow row)
    {
        string kind = row.Kind ?? "";
        try
        {
            if (!string.IsNullOrEmpty(row.RoleName))
            {
                return row.RoleName;
            }
            if (row.Type == "fleet" && Enum.TryParse(kind.Replace("Fleet ", ""), out FleetRole role))
            {
                return TextHelper.ResolveDescription(role);
            }
            return Enum.TryParse(kind, out OrbCategory category) ? TextHelper.ResolveDescription(category) : TextResolver.GetText(kind);
        }
        catch
        {
            return kind;
        }
    }

    internal static string Fold(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }
        var folded = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(c));
            }
        }
        return folded.ToString();
    }

    /// <summary>A subsequence match: contiguous runs and word starts score higher. Both already folded; -1 without a match.</summary>
    internal static double Score(string text, string q)
    {
        int from = 0, run = 0;
        double score = 0;
        foreach (char c in q)
        {
            int at = text.IndexOf(c, from);
            if (at < 0)
            {
                return -1;
            }
            run = at == from ? run + 1 : 1;
            score += run * 2 + (at == 0 || text[at - 1] == ' ' ? 5 : 0) - Math.Min(at - from, 5) * 0.2;
            from = at + 1;
        }
        // The letters in one piece beat the same letters scattered over a longer name.
        return score + (text.StartsWith(q, StringComparison.Ordinal) ? 10 : 0) + (text.Contains(q, StringComparison.Ordinal) ? 10 : 0);
    }

    private static void Refresh()
    {
        string q = Fold(query.Trim());
        selected = first = recentShown = 0;
        Complete(q);
        if (q.StartsWith('>'))
        {
            results = Matching(Command, q[1..].Trim()).OrderByDescending(r => r.score).ThenBy(r => r.item.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(r => r.item).ToList();
            return;
        }
        // Their names are phrases: the whole words, as for the commands.
        var named = items.Where(i => i.Type is not (Command or Project) && scope?.Has(i) != false);
        if (q.Length == 0 && scope != null)
        {
            results = items.Where(scope.Has).OrderByDescending(i => i.Own).ThenBy(i => i.Done).ThenBy(i => i.Type == "orb" ? 0 : i.Type == "fleet" ? 1 : 2)
                .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Take(MaxResults).ToList();
            return;
        }
        if (q.Length == 0)
        {
            var last = recent.Where(r => r != current).Select(r => items.Find(i => i.Type == r.type && i.Id == r.id)).Where(i => i != null)
                .Take(MaxRecent).ToList();
            recentShown = last.Count;
            results = last.Concat(items.Where(i => i.Own && OnMap(i) && !last.Contains(i)).OrderBy(i => i.Type == "fleet" ? 0 : i.Type == "orb" ? 1 : 2)
                .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Take(100)).ToList();
            return;
        }
        results = named
            .Select(i => (item: i, score: Math.Max(Score(i.FoldedName, q), Math.Max(Score(i.FoldedKind, q) * 0.7, Score(i.FoldedSystem, q) * 0.6))))
            .Where(r => r.score >= 0)
            .Concat(Matching(Project, q))
            .Concat(scope == null ? Matching(Command, q).Concat(Groups(q)) : [])
            .OrderByDescending(r => r.score + (r.item.Own ? 3 : r.item.Done ? -3 : 0))
            .ThenBy(r => r.item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxResults).Select(r => r.item).ToList();
    }

    /// <summary>The kinds ("Scout", "Gas giant") with every word typed, as rows that open what is of that kind.</summary>
    private static IEnumerable<(Item item, double score)> Groups(string q)
    {
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return items.Where(i => i.Type != Command && !string.IsNullOrEmpty(i.Kind) && words.All(w => i.FoldedKind.Contains(w, StringComparison.Ordinal)))
            .GroupBy(i => i.Kind).Where(g => g.Count() > 1)
            .Select(g => (new Item { Type = Group, Name = g.Key, Detail = g.Count().ToString(CultureInfo.CurrentCulture), FoldedName = g.First().FoldedKind }, Math.Max(0, Score(g.First().FoldedKind, q)) + 3));
    }

    /// <summary>
    /// The commands or projects with every word typed somewhere in them. Their names are phrases: the letters scattered
    /// over one, enough for a place, would match nearly all of them.
    /// </summary>
    private static IEnumerable<(Item item, double score)> Matching(string type, string q)
    {
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return items.Where(i => i.Type == type && (type == Command || scope?.Has(i) != false) && words.All(w => i.FoldedName.Contains(w, StringComparison.Ordinal)))
            .Select(i => (i, Math.Max(0, Score(i.FoldedName, q))));
    }

    internal static (string query, int selected, List<string> names, bool open) State => (query, selected, results.Select(r => r.Name).ToList(), open);

    // ---- Mouse: inside the panel it is ours; a click outside closes it and goes on to the game ----

    private static bool Inside(Point p) => open && !failed && panel.Contains(new Vector2(p.X, p.Y));

    private static int RowAt(Point p)
    {
        float y = p.Y - rowsTop;
        if (gapRow > 0 && y >= gapRow * rowHeight)
        {
            y -= gap;
            if (y < gapRow * rowHeight)
            {
                return -1;
            }
        }
        int row = rowHeight <= 0 || y < 0 ? -1 : (int)(y / rowHeight);
        return row >= 0 && row < MaxRows && first + row < results.Count ? first + row : -1;
    }

    private static bool MouseDownPrefix(Point clickPoint, ref bool __result)
    {
        if (failed)
        {
            return true;
        }
        if (Inside(clickPoint))
        {
            __result = true;
            return false;
        }
        if (open)
        {
            Close();
        }
        return true;
    }

    private static bool MouseUpPrefix(Point clickPoint, bool isLeftClick, bool ctrlDown, ref bool __result)
    {
        if (!Inside(clickPoint))
        {
            return true;
        }
        try
        {
            if (isLeftClick)
            {
                Go(RowAt(clickPoint), ctrlDown);
            }
        }
        catch (Exception e)
        {
            Fail("click", e);
        }
        __result = true;
        return false;
    }

    private static bool MouseHeldPrefix(Point mousePoint, ref bool __result) => !Inside(mousePoint) || !(__result = true);

    private static bool WheelPrefix(float mouseWheelDelta, Point mousePoint, ref bool __result)
    {
        if (!Inside(mousePoint))
        {
            return true;
        }
        try
        {
            if (mouseWheelDelta != 0f)
            {
                Move(mouseWheelDelta > 0f ? -1 : 1);
            }
        }
        catch (Exception e)
        {
            Fail("wheel", e);
        }
        __result = true;
        return false;
    }

    // ---- Drawing: over everything else of the interface, in the game's own fonts and colors ----

    private static void DrawPostfix(SpriteBatch spriteBatch, Point mousePoint)
    {
        if (!open || failed)
        {
            return;
        }
        try
        {
            if (Galaxy.Game is DWGame { Input: { } input })
            {
                RepeatHeld(input.IsKeyDown, Environment.TickCount64);
            }
            Draw(spriteBatch, mousePoint);
        }
        catch (Exception e)
        {
            Fail("drawing", e);
        }
    }

    private static void Draw(SpriteBatch batch, Point mouse)
    {
        var font = UserInterfaceHelper.FontNormal;
        var bold = UserInterfaceHelper.FontNormalBold;
        var large = UserInterfaceHelper.FontLarge;
        float line = font.GetTotalLineSpacing(font.Size), inputLine = large.GetTotalLineSpacing(large.Size), pad = line * 0.6f;
        rowHeight = (float)Math.Round(line * 1.5f);
        int shown = Math.Clamp(results.Count, 1, MaxRows);
        gapRow = recentShown > first && recentShown < Math.Min(first + shown, results.Count) ? recentShown - first : 0;
        gap = gapRow > 0 ? (float)Math.Round(line * 0.9f) : 0f;
        float width = Math.Min(line * 36f, UserInterfaceController.ScreenWidth * 0.9f);
        float inputHeight = inputLine + pad * 2f;
        panel = new RectangleF((float)Math.Round((UserInterfaceController.ScreenWidth - width) / 2f), (float)Math.Round(UserInterfaceController.ScreenHeight * 0.18f),
            width, inputHeight + shown * rowHeight + gap + pad + line * 1.4f);
        rowsTop = panel.Y + inputHeight + pad * 0.5f;
        if (mouse != lastMouse)
        {
            lastMouse = mouse;
            if (Inside(mouse) && RowAt(mouse) is >= 0 and var hovered)
            {
                selected = hovered;
            }
        }

        DrawingHelper.FillRectangle(batch, in panel, ColorHelper.PopupListBackColor);
        DrawingHelper.DrawRectangle(batch, in panel, ColorHelper.PopupListBorderColor, 1f, false, 0f);

        float x = panel.X + pad, y = panel.Y + pad;
        if (scope != null)
        {
            string label = Fit(large, scope.Value, width * 0.4f) + " / ";
            Text(batch, label, large, Dim, x, y);
            x += Width(large, label + ".") - Width(large, ".");
        }
        string typed = Fit(large, query, panel.Right - pad - x);
        Text(batch, query.Length == 0 ? scope != null ? Say("Search here", "Buscar aqui") : Say("Search anything, or > for commands", "Buscar qualquer coisa, ou > para comandos") : typed, large, query.Length == 0 ? Dim : ColorHelper.ForeColor, x, y);
        float caret = query.Length == 0 ? 0f : Width(large, typed);
        if (completion != null && selected == 0)
        {
            // "mem" typed: "ban" goes on in the field, dimmer, and what it is at the right.
            string what = $"{(completion.BySystem ? Say("System", "Sistema") : Say("Type", "Tipo"))}  ·  {completionCount}  ·  Tab";
            float whatWidth = Width(font, what), room = panel.Right - pad * 2f - whatWidth - x - caret;
            Text(batch, what, font, Dim, panel.Right - pad - whatWidth, y + (inputLine - line) / 2f);
            if (room > line * 2f && !query.EndsWith(' ') && completion.Value.Length > query.TrimStart().Length)
            {
                Text(batch, Fit(large, completion.Value[query.TrimStart().Length..], room), large, Dim, x + caret, y);
            }
        }
        // MeasureString can leave the trailing space out: the caret would not move when one is typed.
        if (query.EndsWith(' '))
        {
            caret = Width(large, typed + ".") - Width(large, ".");
        }
        if (Environment.TickCount64 / 500 % 2 == 0)
        {
            var bar = new RectangleF(x + caret + 1f, y, 2f, inputLine);
            DrawingHelper.FillRectangle(batch, in bar, ColorHelper.ForeColor);
        }
        var rule = new RectangleF(panel.X, panel.Y + inputHeight, width, 1f);
        DrawingHelper.FillRectangle(batch, in rule, ColorHelper.PopupListBorderColor);

        float textTop = (rowHeight - line) / 2f;
        x = panel.X + pad;
        Text(batch, Fit(font, Hint(), width - pad * 2f), font, Dim, x, panel.Bottom - pad * 0.5f - line);
        if (results.Count == 0)
        {
            Text(batch, Say("Nothing found", "Nada encontrado"), font, Dim, x, rowsTop + textTop);
            return;
        }
        for (int i = 0; i < shown && first + i < results.Count; i++)
        {
            var item = results[first + i];
            float top = rowsTop + i * rowHeight + (gapRow > 0 && i >= gapRow ? gap : 0f);
            if (first + i == selected)
            {
                var mark = new RectangleF(panel.X + 1f, top, width - 2f, rowHeight);
                DrawingHelper.FillRectangle(batch, in mark, ColorHelper.PopupListHighlightColor);
            }
            if (gapRow > 0 && i == gapRow)
            {
                var between = new RectangleF(panel.X + pad, (float)Math.Round(top - gap / 2f), width - pad * 2f, 1f);
                DrawingHelper.FillRectangle(batch, in between, ColorHelper.PopupListBorderColor);
            }
            string detail = Fit(font, item.Detail, width * 0.5f);
            float detailWidth = Width(font, detail);
            float room = width - pad * 3f - detailWidth;
            string name = Fit(bold, item.Type == Command ? "> " + item.Name : item.Name, room);
            Text(batch, name, bold, ColorHelper.ForeColor, x, top + textTop);
            string mission = MissionOf(item);
            float after = Width(bold, name) + pad;
            if (mission != null && room - after > line * 3f)
            {
                // Smaller, on the name's baseline (about four fifths down the line).
                var small = UserInterfaceHelper.FontSmall ?? font;
                float lower = (float)Math.Round((line - small.GetTotalLineSpacing(small.Size)) * 0.8f);
                Text(batch, Fit(small, mission, room - after), small, Faint, x + after, top + textTop + lower);
            }
            Text(batch, detail, font, Dim, panel.Right - pad - detailWidth, top + textTop);
        }
    }

    /// <summary>The keys that do something on the selected row.</summary>
    private static string Hint()
    {
        var parts = new List<string>();
        if (selected < results.Count)
        {
            var item = results[selected];
            parts.Add(item.Type switch { Command => Say("Enter: run", "Enter: executar"), Group => Say("Enter: list", "Enter: listar"),
                Project or Person or Faction => Say("Enter: open", "Enter: abrir"), _ => Say("Enter: select", "Enter: selecionar") });
            if (OnMap(item) || item.Type == Person)
            {
                parts.Add(Say("Ctrl+Enter: go there", "Ctrl+Enter: ir até lá"));
            }
            // What the field completes to is said there.
            if (item.Type != Group && (completion == null || selected != 0) && ScopeOf(item) is { } into)
            {
                parts.Add("Tab: " + into.Value);
            }
        }
        if (scope != null && query.Length == 0)
        {
            parts.Add(Say("Backspace: back", "Backspace: voltar"));
        }
        return string.Join("   ·   ", parts);
    }

    /// <summary>
    /// What one of our ships or fleets is doing, in the game's words ("Move to Calipsa 1"); null without a mission.
    /// Read again every second while its row is on screen.
    /// </summary>
    private static string MissionOf(Item item)
    {
        long now = Environment.TickCount64;
        if (item.Type is not ("ship" or "fleet") || (item.MissionAt != 0 && now - item.MissionAt < 1000))
        {
            return item.Mission;
        }
        if (Galaxy.Game is not DWGame game || Empire(game) is not { } empire || Snapshot.Busy(game))
        {
            return item.Mission;
        }
        item.MissionAt = now;
        item.Mission = Snapshot.Safe(() =>
        {
            var galaxy = game.Galaxy;
            var fleet = item.Type == "fleet" ? empire.Fleets.FirstOrDefault(f => f.FleetId == item.Id) : null;
            var ship = item.Type == "fleet" ? fleet?.LeadShip : galaxy.Ships.GetById(item.Id);
            var mission = item.Type == "fleet" ? fleet?.Mission : ship?.Mission;
            // Another empire's orders are not ours to know.
            if (ship == null || ship.EmpireId != empire.EmpireId || mission == null || mission.Type == ShipMissionType.Undefined)
            {
                return null;
            }
            string text = TextHelper.ResolveMissionDescription(galaxy, empire, ship, mission);
            return string.IsNullOrWhiteSpace(text) ? null : text.Replace('\n', ' ').Trim();
        });
        return item.Mission;
    }

    /// <summary>Darker than the dim texts at the right, for the missions.</summary>
    private static Color Faint => new(ColorHelper.ForeColor.R, ColorHelper.ForeColor.G, ColorHelper.ForeColor.B, (byte)110);

    private static Color Dim => new(ColorHelper.ForeColor.R, ColorHelper.ForeColor.G, ColorHelper.ForeColor.B, (byte)150);

    private static void Text(SpriteBatch batch, string text, SpriteFont font, Color color, float x, float y)
    {
        if (!string.IsNullOrEmpty(text))
        {
            DrawingHelper.DrawStringDropShadow(batch, text, font, color, ColorHelper.ShadowColor, new Vector2((float)Math.Round(x), (float)Math.Round(y)));
        }
    }

    private static float Width(SpriteFont font, string text) => string.IsNullOrEmpty(text) ? 0f : font.MeasureString(text).X;

    private static string Fit(SpriteFont font, string text, float width)
    {
        if (string.IsNullOrEmpty(text) || Width(font, text) <= width)
        {
            return text ?? "";
        }
        int keep = text.Length - 1;
        while (keep > 1 && Width(font, text[..keep] + "...") > width)
        {
            keep--;
        }
        return text[..keep].TrimEnd() + "...";
    }

    /// <summary>One error turns the palette off for the session: it must never keep the keyboard or fill the log.</summary>
    private static void Fail(string where, Exception e)
    {
        failed = true;
        open = false;
        Log.Error($"In-game palette off for this session ({where}): {e}");
    }
}
