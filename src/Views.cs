using DistantWorlds.Types;
using static DW2Overview.Snapshot;

namespace DW2Overview;

internal sealed class CargoRow
{
    public string Name { get; set; }
    /// <summary>fuel, construction, luxury or other (the resource's own flags, as in /api/resources).</summary>
    public string Category { get; set; }
    public double Amount { get; set; }
}

/// <summary>A place a mission names (its primary and secondary targets), for a link in the mission's text.</summary>
internal sealed class AbandonedRow
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string RoleName { get; set; }
    public bool IsBase { get; set; }
    public string System { get; set; }
    /// <summary>1 - HullDamageLevel (the game's "Health 59%").</summary>
    public double? Health { get; set; }
    /// <summary>Its location had threats last time we saw it: civilian ships will not go until it is cleared.</summary>
    public bool Dangerous { get; set; }
    public int Priority { get; set; }
    public bool Available { get; set; }
    public bool Queued { get; set; }
    public bool CanAcquire { get; set; }
    public List<OnItRow> On { get; set; }
}

internal sealed class OnItRow
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string RoleName { get; set; }
    public string Mission { get; set; }
}

internal sealed class PlaceRow
{
    public string Name { get; set; }
    public string Type { get; set; }
    public int Id { get; set; }
    /// <summary>For a message's place that is an orb: the resources the empire has found there.</summary>
    public List<DepositResource> Resources { get; set; }
}

internal sealed class RaceRow
{
    public string Name { get; set; }
    public long Amount { get; set; }
    public double? Growth { get; set; }
}

/// <summary>One colony. Values are the game's own; scales are still to be checked against the game's screens.</summary>
internal sealed class ColonyRow
{
    public string Name { get; set; }
    public string System { get; set; }
    public int OrbId { get; set; }
    public string Race { get; set; }
    public long? Population { get; set; }
    public long? MaxPopulation { get; set; }
    public double? Growth { get; set; }
    public double? Development { get; set; }
    public double? Approval { get; set; }
    public double? Happiness { get; set; }
    public double? Unrest { get; set; }
    public double? Corruption { get; set; }
    public double? TaxRate { get; set; }
    public double? Revenue { get; set; }
    public double? Quality { get; set; }
    public bool Rebelling { get; set; }
    public int Facilities { get; set; }
    public bool AutoTax { get; set; }
    public bool AutoPopulation { get; set; }
    /// <summary>The planet, for a drawn thumbnail: its type (Continental, Ocean...) and the colours the game
    /// draws it with (OrbTypes.xml: atmosphere, clouds, gas), whether it has rings, its diameter.</summary>
    public string PlanetType { get; set; }
    public string Surface { get; set; }
    public string Atmosphere { get; set; }
    public string Clouds { get; set; }
    public string Gas { get; set; }
    public bool Rings { get; set; }
    public int Diameter { get; set; }
    /// <summary>Resources known at the planet, most abundant first.</summary>
    public List<SiteResource> Resources { get; set; }
    /// <summary>Each race living there: amount and its yearly growth (the game's Population at screen).</summary>
    public List<RaceRow> Races { get; set; }
    /// <summary>The whole population's yearly growth (Population.ReproductionRate of the list).</summary>
    public double? PopulationGrowth { get; set; }
    public int Troops { get; set; }
    /// <summary>Under attack: ships attacking it, or troops invading it.</summary>
    public int Attackers { get; set; }
    public int Invaders { get; set; }
    /// <summary>The colony's events going on now (plagues, disasters, festivals...), as the game describes them.</summary>
    public List<ColonyEventRow> Events { get; set; }
}

/// <summary>
/// One of the game's New Colonies (Empire.ColonizationTargets, in its own priority): the planet, its quality, the
/// colonization suitability for the best race and for each race of the empire (the game advises 20 or more), and for
/// an independent colony its people and the chance they accept joining. Danger, queued, and our colony ships on it.
/// </summary>
internal sealed class NewColonyRow
{
    public int OrbId { get; set; }
    public string Name { get; set; }
    public string System { get; set; }
    public string Kind { get; set; }
    public string PlanetType { get; set; }
    public string Surface { get; set; }
    public string Atmosphere { get; set; }
    public string Clouds { get; set; }
    public string Gas { get; set; }
    public bool Rings { get; set; }
    public int Diameter { get; set; }
    public double? Quality { get; set; }
    public int Priority { get; set; }
    public bool Available { get; set; }
    public bool Queued { get; set; }
    public bool Dangerous { get; set; }
    /// <summary>The race the game would colonize with (DetermineMostSuitableRaceForColony) and its suitability.</summary>
    public string Race { get; set; }
    /// <summary>A fraction: 0.13 is the game's "+13".</summary>
    public double? Suitability { get; set; }
    /// <summary>The game's band for it, the "(Low)" of its list: CanEmpireColonize explains "LOW SUITABILITY: 13".</summary>
    public string Rating { get; set; }
    public List<SuitabilityRow> Races { get; set; }
    /// <summary>Empire.CanEmpireColonize: false with the game's reason when it cannot (range, no race, territory...).</summary>
    public bool? CanColonize { get; set; }
    public string Reason { get; set; }
    /// <summary>An independent colony there: its people and the chance they welcome joining (0..1).</summary>
    public long? Population { get; set; }
    public string Natives { get; set; }
    public double? Success { get; set; }
    public List<SiteResource> Resources { get; set; }
    public List<OnItRow> On { get; set; }
}

internal sealed class SuitabilityRow
{
    public string Race { get; set; }
    public double? Value { get; set; }
}

/// <summary>
/// One colony event: the game's name and description, its kind (Plague, Disaster, or neither), whether it hurts,
/// how long is left, the effects as the game's tooltip lists them (TextHelper.ResolveDescription of the event), and
/// for a plague the yearly chance of an early cure.
/// </summary>
internal sealed class ColonyEventRow
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string Kind { get; set; }
    public bool Bad { get; set; }
    public long Start { get; set; }
    public long End { get; set; }
    public double? YearsLeft { get; set; }
    public double? DurationMin { get; set; }
    public double? DurationMax { get; set; }
    public double? CureChance { get; set; }
    public List<string[]> Effects { get; set; }
    /// <summary>The definition's own numbers, to read the effects' signs (the game's text gave "Colony Happiness 15" where its tooltip says -15).</summary>
    public Dictionary<string, double?> Raw { get; set; }
}

/// <summary>One research project: queued, recently finished, or available next.</summary>
internal sealed class ResearchRow
{
    /// <summary>active (within the first ConcurrentResearchProjects of the queue), queued, latest (just researched), next (available, not queued).</summary>
    public string State { get; set; }
    public int? Order { get; set; }
    public string Name { get; set; }
    public int Id { get; set; }
    public double? Progress { get; set; }
    public double? Size { get; set; }
    public double? Speed { get; set; }
    public bool Rushing { get; set; }
    public bool AtStation { get; set; }
}

/// <summary>One empire message (the game's message log).</summary>
internal sealed class MessageRow
{
    /// <summary>Stable enough to tell messages apart between snapshots (the game gives them no id).</summary>
    public string Key { get; set; }
    public long StarDate { get; set; }
    public string Date { get; set; }
    public string Type { get; set; }
    public string SubType { get; set; }
    public string Priority { get; set; }
    public bool Advisor { get; set; }
    public string Title { get; set; }
    public string Text { get; set; }
    public string RelatedName { get; set; }
    public string RelatedType { get; set; }
    public int? RelatedId { get; set; }
    public string Task { get; set; }
    /// <summary>An advisor suggestion still waiting for a decision (from Empire.EvaluationQueue).</summary>
    public bool Pending { get; set; }
    /// <summary>True when the game's message filter (its preset) leaves this one out of its list.</summary>
    public bool? GameHidden { get; set; }
    /// <summary>
    /// A message that waits for an answer (a task to accept, such as "Accept Trade", not yet expired), even when the
    /// game has not opened it in its dialog: the page can have it opened there to get its buttons.
    /// </summary>
    public bool? Answerable { get; set; }
    /// <summary>Seconds until the game drops it unanswered (ExpiryTimeRemaining), while it counts.</summary>
    public double? SecondsLeft { get; set; }
    /// <summary>The message the game shows in its dialog right now, with that dialog's buttons (game texts).</summary>
    public bool OnScreen { get; set; }
    public List<DialogButton> Buttons { get; set; }
    /// <summary>
    /// The places the message's task is about (GameTask.Entities), e.g. the site of a suggested mining station,
    /// with the resources the empire knows there (as the game's suggestion dialog shows them).
    /// </summary>
    public List<PlaceRow> Places { get; set; }
}

/// <summary>A button of the game's message dialog: which one (yes, no, other, show) and its text.</summary>
internal sealed class DialogButton
{
    public string Id { get; set; }
    public string Text { get; set; }
}

/// <summary>One of the empire's own ships or bases, with what it is doing.</summary>
internal sealed class ShipRow
{
    /// <summary>The mission in the game's own words (TextHelper.ResolveMissionDescription), e.g. "Build MS-3
    /// (Large Mining Station) at Kintaris 2".</summary>
    public string MissionText { get; set; }
    /// <summary>Where the ship is heading right now (ShipMission.GetCurrentTarget), when it is not the mission's
    /// target: a construction ship first fetches its materials (Goma), then builds (Kintaris 2).</summary>
    public string Heading { get; set; }
    public string HeadingType { get; set; }
    public int? HeadingId { get; set; }
    public int Id { get; set; }
    public string Name { get; set; }
    public string Kind { get; set; }
    /// <summary>The role as the game writes it ("Small Freighter"); Kind keeps the internal name for grouping.</summary>
    public string RoleName { get; set; }
    /// <summary>What a ship (not a base) carries, by resource, largest first.</summary>
    public List<CargoRow> Cargo { get; set; }
    /// <summary>The mission's places ("from Kintaris 10 Mining Station to Goma Spaceport"), to make them links.</summary>
    public List<PlaceRow> Places { get; set; }
    public bool IsBase { get; set; }
    /// <summary>Bases: the planet, moon or asteroid the base orbits (Ship.Parent), for /api/goto {"type": "orb"}.</summary>
    public string Place { get; set; }
    public int? PlaceId { get; set; }
    /// <summary>Fighters and bombers: the base or carrier they belong to (Ship.FighterCarrier).</summary>
    public string Carrier { get; set; }
    public int? CarrierId { get; set; }
    /// <summary>Bases: the game's strength (StrengthCached), weapon damage per second and the longest weapon range,
    /// as in the ship panel's ARMAS line; null for a base without weapons.</summary>
    public double? Strength { get; set; }
    public double? Dps { get; set; }
    public double? WeaponRange { get; set; }
    /// <summary>Bases: the fighters it carries (interceptors, bombers, being built), as in the ship panel.</summary>
    public int? Interceptors { get; set; }
    public int? Bombers { get; set; }
    public int? FightersBuilding { get; set; }
    /// <summary>Bases: the bonuses it gives, one per line in the game's words (Ship.Bonuses; for a research station,
    /// those of the planet or moon it orbits).</summary>
    public string Bonuses { get; set; }
    public string Design { get; set; }
    /// <summary>The design's id, for the page's design modal (/api/design?id=).</summary>
    public int? DesignId { get; set; }
    public string System { get; set; }
    public string Fleet { get; set; }
    /// <summary>The fleet's id, for /api/goto {"type": "fleet"} (selects the whole fleet in the game).</summary>
    public int? FleetId { get; set; }
    /// <summary>The current mission's type, or "Idle" when there is none.</summary>
    public string Mission { get; set; }
    public string Target { get; set; }
    public string TargetType { get; set; }
    public int? TargetId { get; set; }
    public int Queued { get; set; }
    public bool Manual { get; set; }
    /// <summary>How the ship gets its missions: FullyAutomate, Manual, AutoExplore, AutoPatrol...</summary>
    public string Automation { get; set; }
    public bool Docked { get; set; }
    public bool Building { get; set; }
    /// <summary>How much of the ship is built, 0..1, while it is under construction (the Construction tab's progress).</summary>
    public double? Progress { get; set; }
    /// <summary>Hull damage, 0..1: 1 - the hull's health as the ship panel shows it (CASCO 100%).</summary>
    public double? Damage { get; set; }
    /// <summary>Components damaged and destroyed (the ship panel's Danificadas / Destruídas); null when none.</summary>
    public int? ComponentsDamaged { get; set; }
    public int? ComponentsDestroyed { get; set; }
    public double? Fuel { get; set; }
    /// <summary>Reactor energy left, 0..1 of the storage capacity.</summary>
    public double? Energy { get; set; }
    /// <summary>Shield strength, 0..1 of the capacity (null for ships without shields).</summary>
    public double? Shields { get; set; }
}

/// <summary>Something the command palette can jump to.</summary>
internal sealed class IndexRow
{
    /// <summary>ship, orb or fleet: what /api/goto takes.</summary>
    public string Type { get; set; }
    public int Id { get; set; }
    public string Name { get; set; }
    /// <summary>Planet, Moon, Star, Asteroid, a ship role, or a fleet role.</summary>
    public string Kind { get; set; }
    /// <summary>The role as the game writes it ("Small Freighter"); Kind keeps the internal name for grouping.</summary>
    public string RoleName { get; set; }
    public string System { get; set; }
    public bool Own { get; set; }
    /// <summary>Own ships only: the current mission, or "Idle".</summary>
    public string Mission { get; set; }
    /// <summary>Places only: the bonuses the empire knows there, in the game's words (GalaxyView.KnownBonuses).</summary>
    public List<string> Bonuses { get; set; }
}

internal static class Views
{
    /// <summary>
    /// The message log plus the advisor's pending suggestions. Suggestions ("Assign Mission: Build MS-1 at
    /// Kintaris 4", with Assign Mission / Decline) are not in Empire.Messages but in Empire.EvaluationQueue
    /// (IsAdvisorSuggestion, the action in GameTask, no RelatedObject) and leave it once accepted, declined
    /// or expired; they come first, flagged Pending.
    /// </summary>
    public static List<MessageRow> Messages(Galaxy galaxy, Empire empire, int limit, GameSettings settings)
    {
        var log = Copy(Safe(() => empire.Messages));
        // Every message passes through EvaluationQueue for a few seconds on its way to the log (seen in game,
        // 2026-11-26), so only the advisor's suggestions count as pending; the rest would show up twice.
        var pending = Copy(Safe(() => empire.EvaluationQueue)).Where(m => m.IsAdvisorSuggestion).ToList();
        // When the game shows a suggestion in its dialog it leaves the queue (seen 2026-11-26 with a contract
        // offer), yet it still waits for an answer: the one on screen counts as pending too.
        var shown = Safe(() => DistantWorlds.UI.UserInterfaceController.EmpireMessageDialogGetActiveMessage());
        if (shown != null && shown.IsAdvisorSuggestion && !pending.Contains(shown))
        {
            pending.Insert(0, shown);
        }
        var rows = new List<MessageRow>();
        foreach (var (m, isPending) in pending.Select(m => (m, true)).Concat(log.OrderByDescending(m => m.StarDate).Take(limit).Select(m => (m, false))))
        {
            var (relatedType, relatedId) = Target(Safe(() => m.RelatedObject));
            rows.Add(new MessageRow
            {
                Pending = isPending,
                OnScreen = shown != null && ReferenceEquals(m, shown),
                Buttons = shown != null && ReferenceEquals(m, shown) ? DialogButtons() : null,
                Key = MessageKey(m, isPending),
                StarDate = m.StarDate,
                Date = Safe(() => m.StarDateDescription),
                Type = m.Type.ToString(),
                SubType = m.SubType.ToString(),
                Priority = m.Priority.ToString(),
                Advisor = m.IsAdvisorSuggestion,
                Title = m.Title,
                Text = m.Text,
                RelatedName = Safe(() => (m.RelatedObject as INamed)?.Name),
                RelatedType = relatedType,
                RelatedId = relatedId,
                Task = Safe(() => m.GameTask == null || m.GameTask.IsEmpty ? null : m.GameTask.Text ?? m.GameTask.Type.ToString()),
                Places = TaskPlaces(galaxy, empire, m),
                GameHidden = MessageFilter.Passes(galaxy, empire, settings, m) == false ? true : null,
                Answerable = Answerable(galaxy, m) ? true : null,
                SecondsLeft = Safe(() => m.ExpiryTimeRemaining) is var left && left > 0f ? Math.Round(left, 1) : (double?)null,
            });
        }
        return rows;
    }

    private static readonly HashSet<string> taskLogged = new();
    private static readonly HashSet<string> answerLogged = new();

    /// <summary>
    /// A task to answer that has not expired. ExpiryDate is long.MinValue on these offers; the clock is
    /// ExpiryTimeRemaining (an "Accept Trade" had 37 and was gone some 38 s later, 2026-11-30). Logged once per message.
    /// Only while no answer is set (GameTaskExecution Undefined, as the advisor's suggestions): a story message such as
    /// the Humans' "To the Stars!" comes with Accept already, and the game gives it only Dismiss and "Take me to the
    /// location of..." (2026-12-02); it read "awaiting" with the same 37 left.
    /// </summary>
    private static bool Answerable(Galaxy galaxy, EmpireMessage m)
    {
        var task = Safe(() => m.GameTask);
        if (task == null || Safe(() => task.IsEmpty))
        {
            return false;
        }
        long expiry = Safe(() => m.ExpiryDate), now = Safe(() => galaxy.StarDate);
        bool open = Safe(() => m.ExpiryTimeRemaining) > 0f && Safe(() => m.GameTaskExecution) == GameTaskExecutionType.Undefined;
        if (answerLogged.Add(MessageKey(m, false)))
        {
            Log.Info($"Message with a task '{m.Title}': task {Safe(() => task.Type.ToString())}, expiry {expiry} (now {now}, remaining {Safe(() => m.ExpiryTimeRemaining)}), execution {Safe(() => m.GameTaskExecution.ToString())}, advisor {m.IsAdvisorSuggestion} -> answerable {open}");
        }
        return open;
    }

    /// <summary>The orbs and ships a message's task names (GameTask.Entities), orbs with their known resources.</summary>
    private static List<PlaceRow> TaskPlaces(Galaxy galaxy, Empire empire, EmpireMessage m)
    {
        var task = Safe(() => m.GameTask);
        var entities = Safe(() => task?.Entities);
        if (entities == null || entities.Count == 0)
        {
            return null;
        }
        var places = new List<PlaceRow>();
        foreach (var item in Copy(entities))
        {
            var obj = Safe(() => item.Resolve(galaxy)) as StellarObject;
            var (type, id) = Target(obj);
            string name = Safe(() => (obj as INamed)?.Name);
            if (id == null || string.IsNullOrEmpty(name) || places.Any(p => p.Type == type && p.Id == id))
            {
                continue;
            }
            places.Add(new PlaceRow { Name = name, Type = type, Id = id.Value, Resources = obj is Orb orb ? ResourcesView.KnownResources(empire, orb) : null });
        }
        if (taskLogged.Add(MessageKey(m, false)))
        {
            Log.Info($"Task of '{m.Title}' ({Safe(() => task.Type)}): entities {string.Join(", ", Copy(entities).Select(e => $"{e.Type}:{e.Id}"))} -> {string.Join(", ", places.Select(p => $"{p.Type} {p.Name} ({p.Resources?.Count ?? 0} resources)"))}");
        }
        return places.Count > 0 ? places : null;
    }

    /// <summary>
    /// What the empire knows, through the game's own "Search Known Items" (so nothing unexplored leaks out),
    /// plus the empire's own ships, colonies and fleets.
    /// </summary>
    public static List<IndexRow> Index(Galaxy galaxy, Empire empire, out int knownCount)
    {
        var rows = new List<IndexRow>();
        var seen = new HashSet<string>();
        knownCount = 0;
        StellarObjectList known = null;
        try
        {
            empire.ResolveKnownItems("", true, true, true, out known);
        }
        catch (Exception e)
        {
            Log.Warn("ResolveKnownItems: " + e.Message);
        }
        foreach (var obj in Copy(known))
        {
            knownCount++;
            Add(obj);
        }
        foreach (var ship in Copy(empire.Ships))
        {
            Add(ship);
        }
        foreach (var orb in Copy(empire.Colonies))
        {
            Add(orb);
        }
        foreach (var fleet in Copy(empire.Fleets))
        {
            var lead = Safe(() => fleet.LeadShip);
            rows.Add(new IndexRow
            {
                Type = "fleet",
                Id = fleet.FleetId,
                Name = fleet.Name,
                Kind = "Fleet " + fleet.Role,
                System = lead != null ? SystemName(galaxy, lead) : null,
                Own = true,
            });
        }
        return rows;

        void Add(StellarObject obj)
        {
            var (type, id) = Target(obj);
            if (type == null || !seen.Add(type + id))
            {
                return;
            }
            string kind = obj switch
            {
                Ship s => s.IsBase ? "Base " + s.Role : s.Role.ToString(),
                Orb o => o.Colony != null && o.Colony.Empire.Id == empire.EmpireId ? "Colony" : o.Category.ToString(),
                _ => null,
            };
            rows.Add(new IndexRow
            {
                Type = type,
                Id = id.Value,
                Name = Safe(() => (obj as INamed)?.Name),
                Kind = Safe(() => kind),
                RoleName = obj is Ship rs ? Safe(() => TextHelper.ResolveDescription(rs.Role)) : null,
                System = SystemName(galaxy, obj),
                Own = obj is Ship ship ? ship.EmpireId == empire.EmpireId : kind == "Colony",
                Mission = obj is Ship own && own.EmpireId == empire.EmpireId ? MissionName(own) : null,
                Bonuses = PlaceBonuses(empire, obj),
            });
        }
    }

    /// <summary>
    /// The current mission's type; without one: "UnderConstruction" or "InRepair" while in a yard (a queued
    /// ship has no mission yet but is not idle), null for a base (bases get no missions), "Idle" otherwise.
    /// </summary>
    public static string MissionName(Ship ship)
    {
        var mission = Safe(() => ship.Mission);
        if (mission != null && mission.Type != ShipMissionType.Undefined)
        {
            return mission.Type.ToString();
        }
        if (Safe(() => ship.IsUnderConstructionOrRepair))
        {
            return Safe(() => ship.ConstructionLevel) < 1f ? "UnderConstruction" : "InRepair";
        }
        return ship.IsBase ? null : "Idle";
    }

    private static string lastAbandoned;
    private static readonly HashSet<int> probedHull = new();

    /// <summary>
    /// Hull damage from the hull's health (Ship.HullHealthLevel, the ship panel's CASCO %). HullDamageLevel, read until
    /// 0.6.1, is not a 0..1 ratio for every ship: a ship being repaired showed 23.18 ("✚ 2318%", 2026-11-30). The raw
    /// values of a damaged ship are logged once, to check the reading.
    /// </summary>
    private static double? HullDamage(Ship ship)
    {
        float health = Safe(() => ship.HullHealthLevel);
        float oldDamage = Safe(() => ship.HullDamageLevel);
        if ((health < 0.999f || oldDamage != 0f) && probedHull.Count < 12 && probedHull.Add(ship.ShipId))
        {
            Log.Info($"Hull {ship.Name}: HullHealthLevel {health} HullHealth {Safe(() => ship.HullHealth)} Health {Safe(() => ship.Health)} DamageLevel {Safe(() => ship.DamageLevel)} HullDamageLevel {oldDamage}");
        }
        if (!float.IsFinite(health) || health < 0f || health > 1.001f)
        {
            return null;
        }
        double damage = Math.Round(1 - Math.Min(1f, health), 3);
        return damage > 0.0005 ? damage : 0;
    }

    /// <summary>Components damaged (health between none and full) and destroyed, as the ship panel counts them.</summary>
    private static void CountComponents(Ship ship, ShipRow row)
    {
        int damaged = 0, destroyed = 0, unbuilt = 0;
        var list = Safe(() => ship.Components);
        if (list == null)
        {
            return;
        }
        foreach (var c in Copy(list))
        {
            if (c.IsEmpty)
            {
                continue;
            }
            if (c.Status == ShipComponent.StatusConstructionStart || c.Status == ShipComponent.StatusConstructionStartResourcesUsed)
            {
                unbuilt++;
                continue;
            }
            if (c.Status == ShipComponent.StatusDestroyed)
            {
                destroyed++;
                continue;
            }
            float ratio = Safe(() => c.GetHealthStatusRatio());
            if (float.IsFinite(ratio) && ratio > 0f && ratio < 0.999f)
            {
                damaged++;
            }
        }
        // A base being built in place by construction ships (the panel says EM CONSTRUÇÃO, its components "Não
        // Construídas", Aargao 1, 2026-11-30) is not flagged as under construction: its hull's health is then the
        // build's progress, not damage.
        if (unbuilt > 0)
        {
            row.Progress ??= row.Damage is double d ? Math.Round(1 - d, 3) : null;
            row.Damage = null;
            row.Building = true;
            return;
        }
        row.ComponentsDamaged = damaged > 0 ? damaged : null;
        row.ComponentsDestroyed = destroyed > 0 ? destroyed : null;
    }
    private static readonly HashSet<string> probedBases = new();

    /// <summary>A base's weapons, fighters and bonuses (the ship panel's ARMAS and BÔNUS lines).</summary>
    private static void BaseDetails(Galaxy galaxy, Empire empire, Ship ship, ShipRow row)
    {
        // The panel's FORÇA counts the fighters (Rioss Station: 126 = StrengthCachedWithFighters); its DPS is the
        // average of the damage rates at zero and at the longest range (8.9 = (13.08 + 4.62) / 2).
        float strength = Safe(() => ship.StrengthCachedWithFighters);
        float zero = Safe(() => ship.Summary.WeaponDamageRateZeroRange), longest = Safe(() => ship.Summary.WeaponDamageRateLongestRange);
        float range = Safe(() => ship.Summary.WeaponLongestRange);
        if (float.IsFinite(strength) && strength > 0) row.Strength = Math.Round(strength);
        if (float.IsFinite(zero) && zero > 0) row.Dps = Math.Round((zero + (float.IsFinite(longest) ? longest : zero)) / 2, 1);
        if (float.IsFinite(range) && range > 0) row.WeaponRange = Math.Round(range);
        var fighters = Copy(Safe(() => ship.Fighters));
        if (fighters.Count > 0)
        {
            row.Interceptors = fighters.Count(f => f != null && f.Role == ShipRole.FighterInterceptor);
            row.Bombers = fighters.Count(f => f != null && f.Role == ShipRole.FighterBomber);
            row.FightersBuilding = fighters.Count(f => f != null && Safe(() => f.IsUnderConstructionOrRepair));
        }
        string own = Safe(() => TextHelper.ResolveDescription(ship.Bonuses, "\n", false));
        // A base gives the bonuses of where it is (the panel's BÔNUS line, Rioss Station: +10% Alta Tecnologia):
        // the game's Ship.GetOrbBonusesForBase. Not the planet's own list (Iglode has none) nor the ship's complete
        // bonuses (those add the hull's weapon range and shield recharge, and more research than the panel shows).
        // That list is the place's, whatever the base (Rioss Station also gets +15% Paisagem, a mining station the
        // place's research): only the kinds that base uses, research for a research station, scenery and tourism
        // for a resort, as the panel shows (Perec 2 Mining Station shows no BÔNUS line).
        var orbAll = Safe(() => ship.GetOrbBonusesForBase(empire, false));
        Func<Bonus, bool> uses = ship.Role switch
        {
            ShipRole.ResearchStation => b => b.Type.ToString().StartsWith("Research"),
            ShipRole.ResortBase => b => b.Type == BonusType.Scenery || b.Type == BonusType.TourismIncome,
            _ => _ => false,
        };
        var orbUsed = new BonusList();
        foreach (var b in Copy(orbAll)) if (b != null && uses(b)) orbUsed.Add(b);
        string orbBase = Safe(() => TextHelper.ResolveDescription(orbAll, "\n", false));
        string orbBaseUsed = Safe(() => TextHelper.ResolveDescription(orbUsed, "\n", false));
        row.Bonuses = new[] { own, orbBaseUsed }.FirstOrDefault(b => !string.IsNullOrWhiteSpace(b));
        // The raw values next to what the panel shows, to check the choices above: once per base kind, and every
        // research station.
        string kind = ship.Role.ToString();
        bool first = probedBases.Add(kind);
        if (ship.Role == ShipRole.ResearchStation ? probedBases.Add("id" + ship.ShipId) : first)
        {
            static string One(string s) => s?.Replace("\n", " | ");
            Log.Info($"Base probe {ship.Name} ({kind}): strength {strength} dps0 {zero} dpsLong {longest} range {range} fighters {fighters.Count} research {Safe(() => ship.Summary.Research)} own [{One(own)}] orbForBase [{One(orbBase)}] used [{One(orbBaseUsed)}]");
        }
    }

    /// <summary>
    /// The game's Abandoned Ships and Bases list (Empire.AbandonedShips, in its own priority): a wreck the empire
    /// can claim; a damaged one by a construction ship repairing it ("Repair and Investigate"). How one at full
    /// health is claimed is not known yet: the log names our ships whose missions target a wreck.
    /// For each: health, whether its location is known to be dangerous (Empire.DangerousLocations: civilian
    /// ships will not go), whether it is queued, and our ships whose mission targets it.
    /// </summary>
    public static List<AbandonedRow> Abandoned(Galaxy galaxy, Empire empire)
    {
        var rows = new List<AbandonedRow>();
        var targets = Copy(Safe(() => empire.AbandonedShips));
        if (targets.Count == 0)
        {
            return rows;
        }
        var queued = new HashSet<int>(Copy(Safe(() => empire.QueuedAbandonedTargets)).Where(s => s != null).Select(s => s.ShipId));
        var dangerous = new HashSet<int>(Copy(Safe(() => empire.DangerousLocations)).Select(l => l.LocationId));
        // Our ships heading for a wreck (repair, investigate, move...), by the wreck's id.
        var on = new Dictionary<int, List<OnItRow>>();
        foreach (var ship in Copy(empire.Ships))
        {
            var mission = Safe(() => ship.Mission);
            if (ship.IsBase || mission == null || mission.Type == ShipMissionType.Undefined)
            {
                continue;
            }
            foreach (var item in new[] { mission.PrimaryTarget, mission.SecondaryTarget })
            {
                if (Safe(() => item.Resolve(galaxy)) is Ship target && target.ShipId != ship.ShipId)
                {
                    if (!on.TryGetValue(target.ShipId, out var list))
                    {
                        on[target.ShipId] = list = new();
                    }
                    if (list.All(x => x.Id != ship.ShipId))
                    {
                        list.Add(new OnItRow { Id = ship.ShipId, Name = Safe(() => ship.Name), Mission = mission.Type.ToString(), RoleName = Safe(() => TextHelper.ResolveDescription(ship.Role)) });
                    }
                }
            }
        }
        int rank = 0;
        foreach (var t in targets)
        {
            rank++;
            if (Safe(() => t.StellarObject) is not Ship wreck)
            {
                continue;
            }
            float damage = Safe(() => wreck.HullDamageLevel);
            int locationId = Safe(() => wreck.LocationId);
            int systemId = Safe(() => wreck.GetSystemId(galaxy));
            rows.Add(new AbandonedRow
            {
                Id = wreck.ShipId,
                Name = Safe(() => wreck.Name),
                RoleName = Safe(() => TextHelper.ResolveDescription(wreck.Role)),
                IsBase = Safe(() => wreck.IsBase),
                System = Snapshot.SystemName(galaxy, wreck),
                Health = float.IsFinite(damage) ? Math.Round(Math.Clamp(1 - damage, 0, 1), 3) : null,
                Dangerous = dangerous.Contains(locationId) || dangerous.Contains(systemId),
                Priority = rank,
                Available = Safe(() => t.Available),
                Queued = queued.Contains(wreck.ShipId),
                CanAcquire = Safe(() => wreck.CanAcquireAbandoned(empire)),
                On = on.TryGetValue(wreck.ShipId, out var who) ? who : null,
            });
        }
        string sig = string.Join("; ", rows.Select(r => $"{r.Name} h={r.Health} danger={r.Dangerous} avail={r.Available} queued={r.Queued} acquire={r.CanAcquire} on={string.Join(",", r.On?.Select(o => o.Name + ":" + o.Mission) ?? Enumerable.Empty<string>())}"));
        if (sig != lastAbandoned)
        {
            lastAbandoned = sig;
            Log.Info($"Abandoned ships ({rows.Count}): {sig}; dangerous locations {dangerous.Count}");
        }
        return rows;
    }

    public static List<ShipRow> Ships(Galaxy galaxy, Empire empire)
    {
        var rows = new List<ShipRow>();
        foreach (var ship in Copy(empire.Ships))
        {
            rows.Add(ShipRowOf(galaxy, empire, ship));
        }
        return rows;
    }

    /// <summary>One ship as the Ships tab shows it; the Follow panel uses the same row.</summary>
    public static ShipRow ShipRowOf(Galaxy galaxy, Empire empire, Ship ship)
    {
        var rows = new List<ShipRow>(1);
        {
            var mission = Safe(() => ship.Mission);
            bool idle = mission == null || mission.Type == ShipMissionType.Undefined;
            var target = idle ? null : Safe(() => mission.PrimaryTarget.Resolve(galaxy)) ?? Safe(() => (IDw2Item)ship.CurrentTarget);
            var (targetType, targetId) = Target(target as StellarObject);
            float range = Safe(() => ship.CurrentFuelRange()), maxRange = Safe(() => ship.MaximumFuelRange());
            rows.Add(new ShipRow
            {
                Id = ship.ShipId,
                Name = Safe(() => ship.Name),
                Kind = ship.IsBase ? "Base " + ship.Role : ship.Role.ToString(),
                RoleName = Safe(() => TextHelper.ResolveDescription(ship.Role)),
                IsBase = ship.IsBase,
                Design = Safe(() => ship.Design?.Name),
                DesignId = Safe(() => ship.Design?.DesignId),
                System = SystemName(galaxy, ship),
                Fleet = Safe(() => ship.Fleet?.Name),
                FleetId = Safe(() => ship.Fleet?.FleetId),
                Mission = MissionName(ship),
                MissionText = idle ? null : Safe(() => TextHelper.ResolveMissionDescription(galaxy, empire, ship, mission)),
                Target = Safe(() => (target as INamed)?.Name),
                TargetType = targetType,
                TargetId = targetId,
                Queued = Safe(() => ship.NextMissions?.Count ?? 0),
                Manual = !idle && mission.IsManuallyAssigned,
                Automation = ship.MissionAssignmentType.ToString(),
                Docked = Safe(() => ship.IsDocked),
                Building = Safe(() => ship.IsUnderConstructionOrRepair),
                Progress = Safe(() => ship.IsUnderConstructionOrRepair) && Safe(() => ship.ConstructionLevel) < 1f ? Num(Safe(() => ship.ConstructionLevel)) : null,
                // Not while it is being built: the hull's health is then the build's progress (a base half built
                // read as "64% damaged", 2026-11-30). A ship in for repair keeps its damage.
                Damage = Safe(() => ship.IsUnderConstructionOrRepair) && Safe(() => ship.ConstructionLevel) < 1f ? null : HullDamage(ship),
                Fuel = maxRange > 0 ? Num(range / maxRange) : null,
                Energy = Ratio(Safe(() => (float)ship.Energy), Safe(() => ship.Summary.ReactorEnergyStorageCapacity)),
                Shields = Ratio(Safe(() => (float)ship.Shields), Safe(() => ship.Summary.ShieldCapacity)),
            });
            var row = rows[^1];
            if (!row.Building)
            {
                CountComponents(ship, row);
            }
            if (ship.IsBase && Safe(() => ship.Parent.Resolve(galaxy)) is Orb parent)
            {
                row.Place = Safe(() => parent.Name);
                row.PlaceId = parent.OrbId;
            }
            if (ship.IsBase)
            {
                BaseDetails(galaxy, empire, ship, row);
            }
            // A fighter or bomber: the base or carrier it belongs to.
            if (Safe(() => ship.FighterCarrier.Resolve(galaxy)) is Ship carrier)
            {
                row.Carrier = Safe(() => carrier.Name);
                row.CarrierId = carrier.ShipId;
            }
            {
                var cargo = Copy(Safe(() => ship.Cargo)).Where(c => (float)c.Amount >= 1f)
                    .GroupBy(c => c.ResourceId)
                    .Select(g =>
                    {
                        var res = Safe(() => galaxy.Resources.GetById(g.Key));
                        return new CargoRow
                        {
                            Name = Safe(() => res?.Name),
                            Category = res == null ? null : Safe(() => res.IsFuel) ? "fuel" : Safe(() => res.IsConstruction) ? "construction" : Safe(() => res.IsLuxury) ? "luxury" : "other",
                            Amount = Math.Round(g.Sum(c => (double)(float)c.Amount)),
                        };
                    })
                    .OrderByDescending(c => c.Amount)
                    .ToList();
                row.Cargo = cargo.Count > 0 ? cargo : null;
            }
            if (!idle)
            {
                var places = new List<PlaceRow>();
                foreach (var item in new[] { mission.PrimaryTarget, mission.SecondaryTarget })
                {
                    var place = Safe(() => item.Resolve(galaxy)) as StellarObject;
                    var (placeType, placeId) = Target(place);
                    string placeName = Safe(() => (place as INamed)?.Name);
                    if (placeId != null && !string.IsNullOrEmpty(placeName) && places.All(x => x.Name != placeName))
                    {
                        places.Add(new PlaceRow { Name = placeName, Type = placeType, Id = placeId.Value });
                    }
                }
                row.Places = places.Count > 0 ? places : null;
            }
            if (!idle)
            {
                var now = Safe(() => mission.GetCurrentTarget(galaxy));
                if (now != null)
                {
                    var (nowType, nowId) = Target(now);
                    row.Heading = Safe(() => (now as INamed)?.Name);
                    row.HeadingType = nowType;
                    row.HeadingId = nowId;
                }
                if (mission.Type == ShipMissionType.Build && buildLogged.Add(ship.ShipId))
                {
                    Log.Info($"Build mission of {row.Name}: '{row.MissionText}'; primary {Safe(() => (mission.PrimaryTarget.Resolve(galaxy) as INamed)?.Name)}, " +
                        $"secondary {Safe(() => (mission.SecondaryTarget.Resolve(galaxy) as INamed)?.Name)}, now {row.Heading ?? row.Target}, design {mission.BuildDesignId}.");
                }
            }
        }
        return rows[0];
    }

    /// <summary>
    /// The game's own "Search Known Items" for one query: it returns nothing for an empty query, so the
    /// palette asks per search. Runs on the game thread (through Commands.OnGameThread).
    /// </summary>
    /// <summary>A place's known bonuses for the palette's row (as the Galaxy tab's), null for anything else.</summary>
    private static List<string> PlaceBonuses(Empire empire, StellarObject obj) =>
        obj is Orb orb ? GalaxyView.KnownBonuses(empire, orb, Safe(() => empire.ExplorationMap.CheckExplorationLevel(orb))) : null;

    public static List<IndexRow> Search(Galaxy galaxy, Empire empire, string query, int limit)
    {
        var rows = new List<IndexRow>();
        empire.ResolveKnownItems(query, true, true, true, out var found);
        foreach (var obj in Copy(found))
        {
            var (type, id) = Target(obj);
            if (type == null)
            {
                continue;
            }
            rows.Add(new IndexRow
            {
                Type = type,
                Id = id.Value,
                Name = Safe(() => (obj as INamed)?.Name),
                Kind = obj switch
                {
                    Ship s => s.IsBase ? "Base " + s.Role : s.Role.ToString(),
                    Orb o => Safe(() => o.Colony != null && o.Colony.Empire.Id == empire.EmpireId) ? "Colony" : o.Category.ToString(),
                    _ => null,
                },
                System = SystemName(galaxy, obj),
                Own = obj is Ship ship ? ship.EmpireId == empire.EmpireId : Safe(() => (obj as Orb)?.Colony?.Empire.Id == empire.EmpireId),
                Bonuses = PlaceBonuses(empire, obj),
            });
            if (rows.Count >= limit)
            {
                break;
            }
        }
        return rows;
    }

    /// <summary>The visible, enabled buttons of the game's message dialog, with the game's own texts.</summary>
    public static List<DialogButton> DialogButtons()
    {
        var dialog = DistantWorlds.UI.UserInterfaceController.EmpireMessageDialog;
        var list = new List<DialogButton>();
        if (dialog == null)
        {
            return list;
        }
        foreach (var (id, button) in DialogButtonsById(dialog))
        {
            if (button != null && button.Visible && button.Enabled && !string.IsNullOrWhiteSpace(Safe(() => button.Text)))
            {
                list.Add(new DialogButton { Id = id, Text = button.Text });
            }
        }
        return list;
    }

    public static IEnumerable<(string id, DistantWorlds.UI.DWButton button)> DialogButtonsById(DistantWorlds.UI.EmpireMessageDialog dialog)
    {
        yield return ("yes", dialog.YesButton);
        yield return ("no", dialog.NoButton);
        yield return ("other", dialog.OtherButton);
        yield return ("show", dialog.ShowButton);
    }

    /// <summary>Tells messages apart between snapshots (the game gives them no id); also how the page names a
    /// suggestion it wants answered.</summary>
    public static string MessageKey(EmpireMessage m, bool pending)
    {
        var (_, relatedId) = Target(Safe(() => m.RelatedObject));
        return $"{(pending ? "pending|" : "")}{m.StarDate}|{m.Type}|{m.SubType}|{m.Title}|{relatedId}";
    }

    /// <summary>How /api/goto finds an object again.</summary>
    private static (string type, int? id) Target(StellarObject obj) => obj switch
    {
        Ship s => ("ship", s.ShipId),
        Orb o => ("orb", o.OrbId),
        _ => (null, null),
    };

    public static List<ColonyRow> Colonies(Galaxy galaxy, Empire empire)
    {
        var rows = new List<ColonyRow>();
        foreach (var orb in Copy(empire.Colonies))
        {
            var colony = Safe(() => orb.Colony);
            if (colony == null)
            {
                continue;
            }
            rows.Add(new ColonyRow
            {
                Name = Safe(() => orb.Name),
                System = SystemName(galaxy, orb),
                OrbId = orb.OrbId,
                Race = Safe(() => colony.Population?.DominantRace?.Name),
                Population = Safe(() => (long?)colony.Population?.TotalAmount),
                // The colony panel's "Max Pop." (Mooca: 6670M) is the planet's own, not Colony.MaximumPopulation (6,022M there).
                MaxPopulation = Safe(() => orb.CalculateMaximumPopulation()) is long mp && mp > 0 ? mp : colony.MaximumPopulation,
                Growth = Num(Safe(() => colony.CalculateGrowthRate(orb, empire))),
                Development = Num(Safe(() => colony.DevelopmentLevel)),
                Approval = Num(colony.EmpireApprovalRating),
                Happiness = Num(colony.RacialHappiness),
                Unrest = Num(colony.Unrest),
                Corruption = Num(colony.Corruption),
                TaxRate = Num(colony.TaxRate),
                // Without support costs this should match the empire panel's "Private Colony Revenue, Projected"
                // (with them it came out exactly 1,000 lower in the first test).
                Revenue = Num(Safe(() => colony.CalculateAnnualRevenue(orb, empire, colony.Corruption, false))),
                Quality = Num(Safe(() => orb.Quality)),
                Rebelling = colony.IsRebelling,
                Facilities = Copy(Safe(() => orb.Facilities)).Count,
                AutoTax = colony.AutomateTaxRates,
                AutoPopulation = colony.AutomatePopulationPolicy,
            }.WithPlanet(galaxy, empire, orb, colony));
        }
        return rows;
    }

    private static string lastNewColonies;

    /// <summary>
    /// The game's New Colonies list (Empire.ColonizationTargets, in the game's priority). Suitability for each race of
    /// the empire through a colony of ours (Colony.GetSuitabilityAboveColonization takes the planet and empire as
    /// arguments, so it counts the empire's research), else the race's own figure (Race.GetSuitabilityAboveColonization).
    /// </summary>
    public static List<NewColonyRow> NewColonies(Galaxy galaxy, Empire empire)
    {
        var rows = new List<NewColonyRow>();
        var targets = Copy(Safe(() => empire.ColonizationTargets));
        if (targets.Count == 0)
        {
            return rows;
        }
        var queued = new HashSet<int>(Copy(Safe(() => empire.QueuedColonizationTargets)).Where(o => o != null).Select(o => o.OrbId));
        var dangerous = new HashSet<int>(Copy(Safe(() => empire.DangerousLocations)).Select(l => l.LocationId));
        var races = Copy(Safe(() => empire.GetColonyRaces())).Select(p => Safe(() => p.Race)).Where(r => r != null).DistinctBy(r => r.RaceId).ToList();
        var ours = Safe(() => (empire.Capital as Orb)?.Colony) ?? Copy(empire.Colonies).Select(o => Safe(() => o.Colony)).FirstOrDefault(c => c != null);
        // Our colony ships heading for a target, by the target's orb id.
        var on = new Dictionary<int, List<OnItRow>>();
        foreach (var ship in Copy(empire.Ships))
        {
            var mission = Safe(() => ship.Mission);
            if (ship.IsBase || mission == null || mission.Type != ShipMissionType.Colonize)
            {
                continue;
            }
            if (Safe(() => mission.PrimaryTarget.Resolve(galaxy)) is Orb target)
            {
                if (!on.TryGetValue(target.OrbId, out var list))
                {
                    on[target.OrbId] = list = new();
                }
                list.Add(new OnItRow { Id = ship.ShipId, Name = Safe(() => ship.Name), Mission = mission.Type.ToString(), RoleName = Safe(() => TextHelper.ResolveDescription(ship.Role)) });
            }
        }
        var log = new List<string>();
        int rank = 0;
        foreach (var t in targets)
        {
            rank++;
            if (Safe(() => t.StellarObject) is not Orb orb || rows.Any(r => r.OrbId == orb.OrbId))
            {
                continue;
            }
            var type = Safe(() => galaxy.OrbTypes.GetById(orb.TypeId));
            float quality = Safe(() => orb.Quality);
            var row = new NewColonyRow
            {
                OrbId = orb.OrbId,
                Name = Safe(() => orb.Name),
                System = SystemName(galaxy, orb),
                Kind = Safe(() => orb.Category.ToString()),
                PlanetType = Safe(() => type?.Name),
                Surface = Safe(() => type?.SurfaceDrawType.ToString()),
                Atmosphere = Safe(() => type == null ? null : Hex(type.AtmosphereColor)),
                Clouds = Safe(() => type == null ? null : Hex(type.CloudColor)),
                Gas = Safe(() => type == null ? null : Hex(type.GasGradientPrimaryColor)),
                Rings = Safe(() => orb.HasRings),
                Diameter = orb.Diameter,
                Quality = Num(quality),
                Priority = rank,
                Available = Safe(() => t.Available),
                Queued = queued.Contains(orb.OrbId),
                Dangerous = dangerous.Contains(Safe(() => orb.LocationId)) || dangerous.Contains(Safe(() => orb.GetSystemId(galaxy))),
                On = on.TryGetValue(orb.OrbId, out var who) ? who : null,
            };
            float best = float.NaN;
            var bestRace = Safe(() => empire.DetermineMostSuitableRaceForColony(orb, 0, out best));
            row.Race = Safe(() => bestRace?.Name);
            row.Suitability = Num(best);
            row.Races = races.Select(r => new SuitabilityRow
            {
                Race = Safe(() => r.Name),
                Value = Num(ours != null ? Safe(() => ours.GetSuitabilityAboveColonization(orb, empire, false, r)) : Safe(() => r.GetSuitabilityAboveColonization(orb.TypeId, quality))),
            }).OrderByDescending(s => s.Value ?? double.MinValue).ToList();
            Race canRace = null;
            float canValue = float.NaN;
            string reason = null;
            row.CanColonize = Safe(() => (bool?)empire.CanEmpireColonize(orb, out canRace, out canValue, out reason));
            row.Reason = string.IsNullOrWhiteSpace(reason) || row.CanColonize == true ? null : reason;
            var band = reason == null ? null : System.Text.RegularExpressions.Regex.Match(reason, @"^\s*([A-Za-z][A-Za-z ]*?)\s+SUITABILITY\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (band is { Success: true })
            {
                string word = band.Groups[1].Value.ToLowerInvariant();
                row.Rating = string.Join(" ", word.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
            }
            var colony = Safe(() => orb.Colony);
            if (colony != null)
            {
                row.Population = Safe(() => (long?)colony.Population?.TotalAmount);
                row.Natives = Safe(() => colony.Population?.DominantRace?.Name);
                row.Success = Num(Safe(() => colony.CalculateIndependentColonizationSuccess(galaxy, empire)));
            }
            byte level = Safe(() => empire.ExplorationMap.CheckExplorationLevel(orb));
            row.Resources = Copy(Safe(() => orb.Resources))
                .Where(r => !r.IsEmpty && r.DiscoveryLevel <= level)
                .OrderByDescending(r => r.Abundance)
                .Select(r => new SiteResource { Name = Safe(() => r.Name), Abundance = r.Abundance })
                .ToList();
            rows.Add(row);
            // Raw numbers, to match against the game's list ("+13 (Low)", stars, "0% Success").
            log.Add($"{row.Name} q={quality:0.###} best={row.Race}:{best:0.##} can={row.CanColonize}:{Safe(() => canRace?.Name)}:{canValue:0.##} '{reason}' " +
                $"races=[{string.Join(", ", row.Races.Select(s => $"{s.Race} {s.Value} / own {Safe(() => races.First(r => r.Name == s.Race).GetSuitabilityAboveColonization(orb.TypeId, quality)):0.##}"))}] " +
                $"factor={Safe(() => t.PriorityFactor):0.###} sort={Safe(() => t.SortValue):0.###} avail={row.Available} pop={row.Population} success={row.Success}");
        }
        // Logged when the list itself changes (not on every number moving).
        string sig = string.Join(",", rows.Select(r => $"{r.OrbId}{(r.Queued ? "q" : "")}"));
        if (sig != lastNewColonies)
        {
            lastNewColonies = sig;
            Log.Info($"New colonies ({rows.Count} of {targets.Count} targets, {queued.Count} queued): {string.Join(" | ", log)}");
        }
        return rows;
    }

    /// <summary>The planet and its people, after the game's colony panel (type, colours, resources, races, threats).</summary>
    private static ColonyRow WithPlanet(this ColonyRow row, Galaxy galaxy, Empire empire, Orb orb, Colony colony)
    {
        var type = Safe(() => galaxy.OrbTypes.GetById(orb.TypeId));
        row.PlanetType = Safe(() => type?.Name);
        row.Surface = Safe(() => type?.SurfaceDrawType.ToString());
        row.Atmosphere = Safe(() => type == null ? null : Hex(type.AtmosphereColor));
        row.Clouds = Safe(() => type == null ? null : Hex(type.CloudColor));
        row.Gas = Safe(() => type == null ? null : Hex(type.GasGradientPrimaryColor));
        row.Rings = orb.HasRings;
        row.Diameter = orb.Diameter;
        byte level = Safe(() => empire.ExplorationMap.CheckExplorationLevel(orb));
        row.Resources = Copy(Safe(() => orb.Resources))
            .Where(r => !r.IsEmpty && r.DiscoveryLevel <= level)
            .OrderByDescending(r => r.Abundance)
            .Select(r => new SiteResource { Name = Safe(() => r.Name), Abundance = r.Abundance })
            .ToList();
        var people = Safe(() => colony.Population);
        row.Races = Copy(people)
            .OrderByDescending(x => x.Amount)
            .Select(x => new RaceRow { Name = Safe(() => x.Race?.Name), Amount = x.Amount, Growth = Num(x.ReproductionRate) })
            .ToList();
        row.PopulationGrowth = Num(Safe(() => people?.ReproductionRate ?? float.NaN));
        row.Troops = Copy(Safe(() => colony.Troops)).Count;
        row.Attackers = Copy(Safe(() => colony.Attackers)).Count;
        row.Invaders = Copy(Safe(() => colony.TroopsInvading)).Count;
        row.Events = ColonyEvents(galaxy, empire, colony);
        if (colonyLogged.Add(orb.OrbId))
        {
            // To see which growth matches the game's Population screen (+4.4% at Goma on 2026-11-26).
            Log.Info($"Colony {row.Name}: {row.PlanetType} ({row.Surface}, atmosphere {row.Atmosphere}, gas {row.Gas}, rings {row.Rings}); growth CalculateGrowthRate={row.Growth} ReproductionRate={row.PopulationGrowth}; races {string.Join(", ", row.Races.Select(x => $"{x.Name} {x.Amount} {x.Growth}"))}; troops {row.Troops}");
        }
        return row;
    }

    /// <summary>The events going on at a colony (Colony.Events: active and not ended), with the game's own effect table.</summary>
    private static List<ColonyEventRow> ColonyEvents(Galaxy galaxy, Empire empire, Colony colony)
    {
        var rows = new List<ColonyEventRow>();
        long now = Safe(() => galaxy.StarDate);
        foreach (var ev in Copy(Safe(() => colony.Events)))
        {
            if (!Safe(() => ev.Active && ev.IsCurrent(now)))
            {
                continue;
            }
            var def = Safe(() => ev.Event);
            if (def == null)
            {
                continue;
            }
            var effects = new List<string[]>();
            try
            {
                // EventValueFactor came -1 on a plague (unset?): with it the game's text flips every sign ("Colony Happiness 15"
                // where its tooltip says -15), so a factor below 0 counts as 1.
                float factor = ev.EventValueFactor > 0f ? ev.EventValueFactor : 1f;
                TextHelper.ResolveDescription(ev, def, factor, galaxy, 1f, out string[] labels, out string[] formatted, out float[] values);
                for (int i = 0; i < (labels?.Length ?? 0); i++)
                {
                    string text = formatted != null && i < formatted.Length ? formatted[i] : null;
                    float v = values != null && i < values.Length ? values[i] : 0f;
                    effects.Add(new[] { labels[i], text ?? "", v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) });   // label, the game's text, the raw value
                }
            }
            catch (Exception e)
            {
                Log.Warn("Colony event effects: " + e.Message);
            }
            var kind = Safe(() => def.Type);
            // Plagues and disasters hurt; the others by what they do (unhappiness, people lost, damage).
            bool bad = kind is ColonyEventType.Plague or ColonyEventType.Disaster
                || Safe(() => def.ColonyHappiness) < 0f || Safe(() => def.PopulationAmount) < 0f || Safe(() => def.DamagePerYear) > 0f;
            rows.Add(new ColonyEventRow
            {
                Id = ev.ColonyEventDefinitionId,
                Name = Safe(() => def.Name),
                Description = Safe(() => def.Description),
                Kind = kind == ColonyEventType.Undefined ? null : kind.ToString(),
                Bad = bad,
                Start = ev.StartDate,
                End = ev.EndDate,
                YearsLeft = ev.EndDate > now ? Math.Round((double)(ev.EndDate - now) / Constants.YearDateUnits, 2) : null,
                DurationMin = Num(Safe(() => def.DurationMinimum)),
                DurationMax = Num(Safe(() => def.DurationMaximum)),
                CureChance = kind == ColonyEventType.Plague ? Num(Safe(() => colony.CalculatePlagueCuringChance(empire, ev.ColonyEventDefinitionId))) : null,
                Effects = effects,
                Raw = new Dictionary<string, double?>
                {
                    ["colonyHappiness"] = Num(Safe(() => def.ColonyHappiness)),
                    ["empireHappiness"] = Num(Safe(() => def.EmpireHappiness)),
                    ["populationAmount"] = Num(Safe(() => def.PopulationAmount)),
                    ["developmentChange"] = Num(Safe(() => def.DevelopmentChange)),
                    ["damagePerYear"] = Num(Safe(() => def.DamagePerYear)),
                    ["plagueCuringFactor"] = Num(Safe(() => def.PlagueCuringFactor)),
                    ["spreadChance"] = Num(Safe(() => def.SpreadToOtherColoniesChance)),
                    ["valueFactor"] = Num(Safe(() => ev.EventValueFactor)),
                    ["usedFactor"] = Num(Safe(() => ev.EventValueFactor > 0f ? ev.EventValueFactor : 1f)),
                    ["ratioRemaining"] = Num(Safe(() => ev.CalculateRatioRemaining(now))),
                },
            });
        }
        if (rows.Count > 0 && eventLogged.Add(string.Join(",", rows.Select(r => r.Id))))
        {
            Log.Info("Colony events: " + string.Join("; ", rows.Select(r => $"{r.Name} ({r.Kind ?? "other"}, bad {r.Bad}, {r.YearsLeft} yr left of {r.DurationMin}-{r.DurationMax}, cure {r.CureChance}, time remaining {Safe(() => colony.Events.FirstOrDefault(x => x.ColonyEventDefinitionId == r.Id)?.CalculateTimeRemaining(galaxy.StarDate))}): {string.Join(", ", r.Effects.Select(x => x[0] + " " + x[1] + " [" + x[2] + "]"))}")));
        }
        return rows;
    }

    private static readonly HashSet<string> eventLogged = new();
    private static readonly HashSet<int> colonyLogged = new();
    private static readonly HashSet<int> buildLogged = new();

    private static string Hex(Stride.Core.Mathematics.Color c) => c.A == 0 ? null : $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    public static (List<ResearchRow> rows, int concurrent) Research(Empire empire)
    {
        var rows = new List<ResearchRow>();
        var research = Safe(() => empire.Research);
        int concurrent = Safe(() => empire.ConcurrentResearchProjects);
        if (research == null)
        {
            return (rows, concurrent);
        }
        var listed = new HashSet<int>();
        int order = 0;
        foreach (var p in Copy(Safe(() => research.ResearchQueue)))
        {
            order++;
            rows.Add(Row(p, order <= Math.Max(1, concurrent) ? "active" : "queued", order));
            listed.Add(p.ResearchProjectId);
        }
        foreach (var p in Copy(Safe(() => research.LatestProjects)))
        {
            if (listed.Add(p.ResearchProjectId))
            {
                rows.Add(Row(p, "latest", null));
            }
        }
        foreach (var p in Copy(Safe(() => research.NextProjects)))
        {
            if (listed.Add(p.ResearchProjectId))
            {
                rows.Add(Row(p, "next", null));
            }
        }
        return (rows, concurrent);
    }

    private static ResearchRow Row(ResearchProject p, string state, int? order) => new()
    {
        State = state,
        Order = order,
        Name = Safe(() => p.Definition?.Name),
        Id = p.ResearchProjectId,
        Progress = Num(Safe(() => p.ProgressRatio)),
        Size = Num(Safe(() => p.Definition?.Size ?? float.NaN)),
        Speed = Num(p.Speed),
        Rushing = p.Rushing,
        AtStation = p.AssignedResearchStationId > 0,
    };

    /// <summary>
    /// The empire panel's top numbers. Which cashflow method matches the panel's "Cashflow" is not known yet,
    /// so both candidates go out and get compared with the game.
    /// </summary>
    /// <summary>
    /// The empire's fleets with their own mission, as the game's fleet list writes it ("Guard Yaga 3 Mining
    /// Station"; none: "No mission"), for the Ships tab's fleet headers.
    /// </summary>
    public static List<object> Fleets(Galaxy galaxy, Empire empire)
    {
        var rows = new List<object>();
        foreach (var fleet in Copy(Safe(() => empire.Fleets)))
        {
            rows.Add(FleetRowOf(galaxy, empire, fleet));
        }
        return rows;
    }

    /// <summary>One fleet as the Military view's header shows it; the Follow panel uses the same.</summary>
    public static object FleetRowOf(Galaxy galaxy, Empire empire, Fleet fleet)
    {
        var rows = new List<object>(1);
        {
            var mission = Safe(() => fleet.Mission);
            bool none = mission == null || mission.Type == ShipMissionType.Undefined;
            var lead = Safe(() => fleet.LeadShip);
            var target = none ? null : Safe(() => mission.PrimaryTarget.Resolve(galaxy)) as StellarObject;
            var (targetType, targetId) = Target(target);
            // The admiral: the fleet's character with the FleetAdmiral role, with the bonuses the player knows of.
            var admiral = Copy(Safe(() => fleet.Characters)).FirstOrDefault(c => c != null && c.PrimaryRole == CharacterRole.FleetAdmiral);
            float strength = Safe(() => fleet.StrengthCached);
            var system = Safe(() => fleet.GetCurrentSystem());
            rows.Add(new
            {
                id = fleet.FleetId,
                name = Safe(() => fleet.Name),
                role = Safe(() => TextHelper.ResolveDescription(fleet.Role)),
                // The role's code (Manual, Attack, Raid, Defend, Invade), for its icon whatever the language.
                roleKey = fleet.Role.ToString(),
                // The game's own line for the fleet's role and posture, as in its fleet list.
                posture = Safe(() => TextHelper.ResolveFleetRoleFullDescription(fleet)),
                system = Safe(() => system?.Name),
                // The system's star, for /api/goto {"type": "orb"}: a link that shows the system in the game.
                systemStarId = Safe(() => (int?)system?.Star?.OrbId),
                strength = float.IsFinite(strength) ? Math.Round(strength) : 0,
                admiral = admiral == null ? null : new
                {
                    id = admiral.CharacterId,
                    name = Safe(() => admiral.Name),
                    bonuses = Safe(() => TextHelper.ResolveDescription(admiral.BonusesKnown, "\n", false)),
                },
                mission = none ? null : Safe(() => mission.Type.ToString()),
                missionText = none ? null : Safe(() => TextHelper.ResolveMissionDescription(galaxy, empire, lead, mission)),
                target = Safe(() => (target as INamed)?.Name),
                targetType,
                targetId,
            });
        }
        return rows[0];
    }

    public static object Economy(Empire empire) => new
    {
        cash = Num(Safe(() => empire.Economy.Money)),
        privateCash = Num(Safe(() => empire.Economy.PrivateMoney)),
        moneyAvailable = Num(Safe(() => empire.MoneyAvailable)),
        cashflowState = Sane(Safe(() => empire.CalculateCashflowState(1f, true))),
        cashflowActual = Sane(Safe(() => empire.CalculateCashflowActual(1f, true)) is var cached && Math.Abs(cached) < 1e12f
            ? cached : Safe(() => empire.CalculateCashflowActual(1f, false))),
        warWeariness = Num(Safe(() => empire.WarWeariness)),
    };

    /// <summary>
    /// Right after a save loads, the cached cashflow comes back as float.MaxValue (3.4e38 a year); a value that
    /// large means "not computed yet", so the uncached one is used, and null if that is absurd too.
    /// </summary>
    private static double? Sane(float value) => Math.Abs(value) < 1e12f ? Num(value) : null;

    /// <summary>value / capacity, clamped to 0..1; null when there is no capacity.</summary>
    private static double? Ratio(float value, float capacity) => capacity > 0 && float.IsFinite(value) ? Math.Round(Math.Clamp(value / capacity, 0f, 1f), 4) : null;

    private static double? Num(float value) => float.IsFinite(value) ? Math.Round(value, 4) : null;
}
