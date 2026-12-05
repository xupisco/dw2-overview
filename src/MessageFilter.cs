using DistantWorlds.Types;
using DistantWorlds2;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// The game's message filter: the panel over its message list ("All Messages 61/69", "Preset: Default") keeps, per
/// category, the message subtypes to show (GameSettings.MessageFiltersAll and the others); a preset (All Types, Default,
/// Focussed, Priority) only fills that list. EmpireMessage.CheckMessagePassesFilters is the game's own test.
/// The presets' contents live in the UI code (no method bodies in the game's DLLs), so the page follows whatever the
/// game has and can pick a preset through the panel (MessageFilterPanel.Preset_IndexSelected).
/// </summary>
internal static class MessageFilter
{
    /// <summary>The panel's presets, in its order (as the game's dropdown lists them).</summary>
    public static readonly string[] Presets = { "All Types", "Default", "Focussed", "Priority" };

    /// <summary>
    /// The presets as the panel names them, in the game's language: with a translation the panel says "Padrão", which
    /// the English names never matched (the page then listed it twice). A name the game has no text for stays English.
    /// </summary>
    public static string[] PresetNames() => Presets.Select(p =>
    {
        string t = Safe(() => TextResolver.GetText(p));
        return string.IsNullOrWhiteSpace(t) || t.StartsWith("KEY NOT FOUND", StringComparison.Ordinal) ? p : t;
    }).ToArray();

    private static string lastLogged;

    /// <summary>The settings the panel works on (the game's own), else the game's.</summary>
    public static GameSettings Settings(DWGame game) =>
        Safe(() => DWRendererBase.MessageFilterPanel?.GameSettings) ?? Safe(() => game.DWSettings) ?? Safe(() => game.Galaxy?.Settings);

    /// <summary>Whether the game's list of all messages shows this one (null when it cannot tell).</summary>
    public static bool? Passes(Galaxy galaxy, Empire empire, GameSettings settings, EmpireMessage m) =>
        settings == null ? null : Safe(() => (bool?)EmpireMessage.CheckMessagePassesFilters(galaxy, empire, settings, EmpireMessageCategory.Undefined, m));

    /// <summary>The preset's name as the panel shows it ("Preset: Default" gives Default; a hand-made filter, whatever it says).</summary>
    public static string PresetName()
    {
        string text = Safe(() => DWRendererBase.MessageFilterPanel?.Presets?.Text);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        int colon = text.IndexOf(':');
        return (colon >= 0 ? text[(colon + 1)..] : text).Trim();
    }

    /// <summary>
    /// For /api/messages: the preset, how many of the log's messages the game shows, and the subtypes it shows. Logs
    /// the counts for every category when they change, to match against the game's panel ("61/69").
    /// </summary>
    public static object State(Galaxy galaxy, Empire empire, GameSettings settings)
    {
        var log = Copy(Safe(() => empire.Messages));
        int shown = log.Count(m => Passes(galaxy, empire, settings, m) != false);
        string preset = PresetName();
        var subTypes = Copy(Safe(() => settings?.MessageFiltersAll)).Select(s => s.ToString()).ToList();
        string sig = $"{preset}|{shown}/{log.Count}|{string.Join(",", subTypes)}";
        if (sig != lastLogged)
        {
            lastLogged = sig;
            var perCategory = Enum.GetValues<EmpireMessageCategory>().Select(c =>
                $"{c}={log.Count(m => Safe(() => settings != null && EmpireMessage.CheckMessagePassesFilters(galaxy, empire, settings, c, m)))}");
            Log.Info($"Message filter: preset '{Safe(() => DWRendererBase.MessageFilterPanel?.Presets?.Text)}', panel category {Safe(() => DWRendererBase.MessageFilterPanel?.Category.ToString())}, " +
                $"{shown} of {log.Count} shown; per category {string.Join(", ", perCategory)}; MessageFiltersAll ({subTypes.Count}) {string.Join(",", subTypes)}");
        }
        return new { preset, presets = PresetNames(), shown, total = log.Count, subTypes };
    }

    /// <summary>Picks one of the panel's presets, as its dropdown does (on the game thread). False without the panel.</summary>
    public static bool SetPreset(int index)
    {
        var panel = Safe(() => DWRendererBase.MessageFilterPanel);
        if (panel == null || index < 0 || index >= Presets.Length)
        {
            return false;
        }
        int before = Copy(Safe(() => panel.GameSettings?.MessageFiltersAll)).Count;
        // Private in the game: the dropdown's own handler.
        var pick = HarmonyLib.AccessTools.Method(typeof(DistantWorlds.UI.MessageFilterPanel), "Preset_IndexSelected", new[] { typeof(int) });
        if (pick == null)
        {
            Log.Warn("MessageFilterPanel.Preset_IndexSelected not found");
            return false;
        }
        pick.Invoke(panel, new object[] { index });
        Log.Info($"Message preset {index} ({Presets[index]}): MessageFiltersAll {before} -> {Copy(Safe(() => panel.GameSettings?.MessageFiltersAll)).Count} subtypes; panel says '{Safe(() => panel.Presets?.Text)}'");
        return true;
    }
}
