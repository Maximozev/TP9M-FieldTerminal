using BepInEx.Configuration;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The map on the PDA, from whichever mod the player has chosen. The rest of the PDA only knows this class. The player can change over at any
/// time, also in a raid, and when the chosen mod is missing or does not work, the other one is used instead.
/// </summary>
internal static class PdaMap
{
    private static readonly List<ConfigEntryBase> _entries = []; // what the maps have added to our settings
    private static readonly HashSet<IMapSource> _broken = []; // they threw, which they must not
    private static DynamicMapsBridge? _dynamicMaps;
    private static SatelliteMap? _satellite;
    private static int _lines = -1;
    private static IMapSource? _toldOf;
    private static string? _toldWhy;

    /// <summary>The one in use. Null: none is installed.</summary>
    public static IMapSource? Now { get; private set; }

    /// <summary>Once, when the game starts and all other mods can be found.</summary>
    public static void Begin(ConfigFile config)
    {
        var before = new HashSet<ConfigDefinition>(config.Keys);
        try { _dynamicMaps = new DynamicMapsBridge(config); }
        catch (Exception e) { Plugin.Logger.LogError($"Dynamic Maps cannot be used on the PDA: {e}"); }
        try { _satellite = new SatelliteMap(config); }
        catch (Exception e) { Plugin.Logger.LogError($"Satellite cannot be used on the PDA: {e}"); }
        _entries.AddRange(config.Keys.Where(k => !before.Contains(k)).Select(k => config[k]));
        Step();
    }

    /// <summary>What the maps have added goes back to how it came, except keys.</summary>
    public static void Reset() { foreach (ConfigEntryBase e in _entries) if (e.SettingType != typeof(KeyCode)) e.BoxedValue = e.DefaultValue; }

    /// <summary>Every frame, also while the PDA is away: is this still the right map? True when it is another one now, or has other settings. The old one is hidden and given back by then.</summary>
    public static bool Step()
    {
        PdaMapFrom wanted = Plugin.Settings.MapFrom.Value;
        IMapSource? next = MapChoice.Of(wanted, Has(_dynamicMaps), Works(_dynamicMaps), Has(_satellite), Works(_satellite)) switch
        {
            PdaMapFrom.Satellite => _satellite, PdaMapFrom.DynamicMaps => _dynamicMaps, _ => null,
        };
        bool other = !ReferenceEquals(next, Now);
        if (other)
        {
            IMapSource? old = Now;
            Now = next;
            if (old != null) GiveBack(old);
        }
        string why = Instead(wanted, next);
        if (why != _toldWhy || !ReferenceEquals(next, _toldOf))
        {
            (_toldOf, _toldWhy) = (next, why);
            string told = (next?.Name ?? "none") + why;
            ActionLog.Did($"map from {told}");
            if (why.Length > 0) Plugin.Logger.LogWarning($"The PDA's map comes from {told}");
            else Plugin.Logger.LogInfo($"The PDA's map comes from: {told}");
        }
        int lines = Options.Count;
        bool changed = other || lines != _lines;
        _lines = lines;
        return changed;
    }

    private static string Instead(PdaMapFrom wanted, IMapSource? used)
    {
        IMapSource? asked = wanted switch { PdaMapFrom.DynamicMaps => _dynamicMaps, PdaMapFrom.Satellite => _satellite, _ => Has(_satellite) ? _satellite : _dynamicMaps };
        if (ReferenceEquals(asked, used) || wanted == PdaMapFrom.Automatic && !Has(asked)) return "";
        return $", because {asked?.Name ?? wanted.ToString()} {(Has(asked) ? $"does not work ({WhyNot(asked!)})" : "is not installed")}";
    }

    /// <summary>For the line in the settings where it is chosen: what is used, when that is not what the line says.</summary>
    public static string Note => Now is not { } now ? "none installed" : Plugin.Settings.MapFrom.Value switch
    {
        PdaMapFrom.Automatic => $"now {now.Name}",
        PdaMapFrom.DynamicMaps when now != _dynamicMaps => Has(_dynamicMaps) ? "does not work" : "not installed",
        PdaMapFrom.Satellite when now != _satellite => Has(_satellite) ? "does not work" : "not installed",
        _ => "",
    };

    private static bool Has(IMapSource? map) => map is { IsInstalled: true };
    private static bool Works(IMapSource? map) => Has(map) && !map!.Failed && !_broken.Contains(map);
    private static string WhyNot(IMapSource map) => _broken.Contains(map) || map.Why.Length == 0 ? $"{map.Name} does not work with this PDA version" : map.Why;

    /// <summary>What the page says while there is no map on it. Empty: there is one.</summary>
    public static string Notice(bool shown) => Now is not { } now ? "Install Dynamic Maps or Satellite to see a map here" : !Works(now) ? WhyNot(now) : shown && IsVisible ? "" : "Finding your position";

    public static string Name => Now?.Name ?? "No map mod";
    public static bool TryShow(RectTransform host) => Works(Now) && Ask(static (m, at) => m.TryShow(at), host, false);
    public static bool IsVisible => Ask(static (m, _) => m.IsVisible, 0, false);
    public static void Hide() { if (Now is { } now) GiveBack(now); }
    public static void Rest(bool comesBack) { if (Now is { } now) { if (comesBack) Guard(now, static m => m.Rest(true)); else Guard(now, static m => m.Rest(false)); } }
    public static bool Refit() => Ask(static (m, _) => m.Refit(), 0, false);
    public static void Update(float deltaTime) => Ask(static (m, dt) => { m.Update(dt); return true; }, deltaTime, false);
    public static bool IsMoving => Ask(static (m, _) => m.IsMoving, 0, false);
    public static bool IsMoved => Ask(static (m, _) => m.IsMoved, 0, false);
    public static bool Follow() => Ask(static (m, _) => m.Follow(), 0, false);
    public static bool Pan(float right, float up) => Ask(static (m, way) => m.Pan(way.right, way.up), (right, up), false);
    public static bool Zoom(float notches, float right = 0f, float up = 0f) => Ask(static (m, at) => m.Zoom(at.notches, at.right, at.up), (notches, right, up), false);
    public static bool ZoomTo(float level) => Ask(static (m, to) => m.ZoomTo(to), level, false);
    public static MapLevel? ChangeLevel(int by) => Ask(static (m, way) => m.ChangeLevel(way), by, null);
    public static Vector2? OnPage(Vector3 place) => Ask(static (m, at) => m.OnPage(at), place, null);
    public static Vector2? Under(float right, float up) => Ask(static (m, at) => m.Under(at.right, at.up), (right, up), null);
    public static float? ZoomLevel => Ask(static (m, _) => m.ZoomLevel, 0, null);
    public static IReadOnlyList<PdaOption> Options => Ask(static (m, _) => m.Options, 0, []);

    /// <summary>Only Dynamic Maps needs help with its names. Now and then, when something was added to the page.</summary>
    public static void Dress(RectTransform host) { if (Now is DynamicMapsBridge map) map.Dress(host); }

    /// <summary>Every frame. The one that is not in use gets its own colours back, which can take a few frames.</summary>
    public static bool Paint(PageColours? page)
    {
        bool changed = Ask(static (m, colours) => m.Paint(colours), page, false);
        if (_dynamicMaps != null && _dynamicMaps != Now) _dynamicMaps.Paint(null);
        if (_satellite != null && _satellite != Now) Guard(_satellite, static m => m.Paint(null));
        return changed;
    }

    /// <summary>The plugin goes away while the game runs on.</summary>
    public static void Release()
    {
        if (_dynamicMaps != null) Guard(_dynamicMaps, static m => ((DynamicMapsBridge)m).Release());
        if (_satellite != null) { GiveBack(_satellite); Guard(_satellite, static m => { m.Paint(null); (m as IDisposable)?.Dispose(); }); }
        (Now, _dynamicMaps, _satellite) = (null, null, null);
    }

    private static void GiveBack(IMapSource map) => Guard(map, static m => m.Hide());

    private static void Guard(IMapSource map, Action<IMapSource> what)
    {
        try { what(map); }
        catch (Exception e) { Break(map, e); }
    }

    private static TResult Ask<TWith, TResult>(Func<IMapSource, TWith, TResult> what, TWith with, TResult otherwise)
    {
        if (Now is not { } now || _broken.Count > 0 && _broken.Contains(now)) return otherwise;
        try { return what(now, with); }
        catch (Exception e)
        {
            Break(now, e);
            return otherwise;
        }
    }

    /// <summary>From the next frame on the other one is used, if there is one.</summary>
    private static void Break(IMapSource map, Exception e)
    {
        if (!_broken.Add(map)) return;
        Plugin.Logger.LogError($"{map.Name} stopped working on the PDA. The rest of the PDA is not affected. {e}");
        GiveBack(map);
    }
}
