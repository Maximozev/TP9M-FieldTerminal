using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The map on the PDA, from the mod the player has chosen: Dynamic Maps, or Satellite when it is installed. The rest of the PDA only
/// knows this class. When the chosen one is missing or does not work, the other one is used.
/// </summary>
internal static class PdaMap
{
    /// <summary>Where the PDA's own settings page has what belongs to the map.</summary>
    public const string Section = "Map";
    private static bool _hasDynamicMaps;
    private static DynamicMapsBridge? _dynamic;
    private static SatelliteMap? _satellite;
    private static PdaMapFrom? _now;
    private static string _told = "";

    /// <summary>Some map mod is installed.</summary>
    public static bool Exists => _now != null;
    private static SatelliteMap? Satellite => _now == PdaMapFrom.Satellite ? _satellite : null;

    public static void Begin(ConfigFile config)
    {
        _hasDynamicMaps = IL2CPPChainloader.Instance.Plugins.ContainsKey(Plugin.DynamicMapsId);
        _dynamic = new DynamicMapsBridge(config, Section);
        try { _satellite = new SatelliteMap(config); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Satellite cannot be used on the PDA: {e}"); }
        Step();
    }

    /// <summary>Every frame: is this still the right map? True when it is another one now. The old one is hidden by then.</summary>
    public static bool Step()
    {
        PdaMapFrom wanted = Plugin.Settings.MapFrom.Value;
        bool has = _satellite is { IsInstalled: true };
        PdaMapFrom? next = MapChoice.Of(wanted, _hasDynamicMaps, !_dynamic!.Failed, has, has && !_satellite!.Failed);
        string told = $"{Name(next)}{(next == wanted ? "" : $", because {Name(wanted)} {(wanted == PdaMapFrom.Satellite ? has ? $"cannot be used ({_satellite!.Why})" : "is not installed" : _hasDynamicMaps ? "does not work" : "is not installed")}")}";
        if (told != _told) Plugin.Logger.LogInfo($"The PDA's map comes from: {told}");
        _told = told;
        if (next == _now) return false;
        Hide();
        _now = next;
        return true;
    }

    private static string Name(PdaMapFrom? map) => map switch { PdaMapFrom.DynamicMaps => "Dynamic Maps", PdaMapFrom.Satellite => "Satellite", _ => "no map mod" };
    public static string Current => Name(_now);

    public static bool Failed => _now == null || (Satellite is { } s ? s.Failed : _dynamic!.Failed);
    public static bool TryShow(RectTransform host) => _now != null && (Satellite is { } s ? s.TryShow(host) : _dynamic!.TryShow(host));
    public static bool IsVisible => _now != null && (Satellite is { } s ? s.IsVisible : _dynamic!.IsVisible);

    public static void Hide()
    {
        if (Satellite is { } s) s.Hide();
        else if (_now != null) _dynamic!.Hide();
    }

    /// <summary>Every frame while the map page is open. True when it moves, so that the page has to be drawn again.</summary>
    public static bool Update(float deltaTime)
    {
        if (Satellite is { } s)
        {
            s.Update(deltaTime);
            return s.IsMoving;
        }
        _dynamic!.Update(deltaTime);
        return _dynamic!.IsMoving;
    }

    /// <summary>The PDA is put away. What takes long to open again stays ready, as long as the player's own map does not need it.</summary>
    public static void Rest()
    {
        if (Satellite is { } s) { s.Follow(); s.Hide(); } // showing it again is quick
        else if (_now != null) _dynamic!.Rest();
    }

    /// <param name="right">The point that stays where it is, from the middle of the map in units of the page. Without a pointer the player stays in the middle.</param>
    public static bool Zoom(float notches, float right = 0f, float up = 0f) => _now != null && (Satellite is { } s ? s.Zoom(notches, right, up) : _dynamic!.Zoom(notches, right, up));

    /// <summary>Moves the map under the pointer.</summary>
    public static bool Pan(float right, float up) => _now != null && (Satellite is { } s ? s.Pan(right, up) : _dynamic!.Pan(right, up));

    /// <summary>It was moved away from the player, or shows another floor.</summary>
    public static bool IsMoved => _now != null && (Satellite is { } s ? s.IsMoved : _dynamic!.IsMoved);
    public static bool Follow() => _now != null && (Satellite is { } s ? s.Follow() : _dynamic!.Follow());

    /// <summary>One floor up (1) or down (-1). It stays with that one until it follows the player again. Null: there is only one here.</summary>
    public static MapLevel? ChangeLevel(int by) => _now == null ? null : Satellite is { } s ? s.ChangeLevel(by) : _dynamic!.ChangeLevel(by);

    public static float? ZoomLevel => _now == null ? null : Satellite is { } s ? s.ZoomLevel : _dynamic!.ZoomLevel;

    /// <summary>Every frame, also while the PDA is away: Satellite closes its line to the server here, and Dynamic Maps gets its own colors back.</summary>
    public static bool Paint(PageColours? page)
    {
        bool changed = _dynamic != null && _dynamic.Paint(_now == PdaMapFrom.DynamicMaps ? page : null);
        return _satellite is { IsInstalled: true } s && s.Paint(page) || changed;
    }

    /// <summary>For the settings page of the PDA: what is on the map, for each map mod that is installed.</summary>
    public static IEnumerable<PdaOption> Options(string section)
    {
        foreach (PdaOption option in _dynamic?.Options ?? []) yield return option;
        if (_satellite is { IsInstalled: true } s) yield return PdaOption.Choice(section, "Satellite shows", () => s.Shows.Value, v => s.Shows.Value = v);
    }

    /// <summary>What the page says while there is no map on it. Empty: there is one.</summary>
    public static string Notice(bool shown) => _now == null ? "Install Dynamic Maps to see the map here" : shown && IsVisible ? ""
        : Satellite is { Failed: true } s ? s.Why : Failed ? "This Dynamic Maps version has no map for the PDA" : "Finding your position";
}

/// <summary>The floor that the map shows now.</summary>
/// <param name="Changed">False: it was the last one in that direction.</param>
internal readonly record struct MapLevel(string Name, bool Changed);
