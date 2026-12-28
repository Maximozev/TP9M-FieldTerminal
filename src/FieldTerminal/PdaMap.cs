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
    private static bool _hasDynamicMaps;
    private static SatelliteMap? _satellite;
    private static PdaMapFrom? _now;
    private static string _told = "";

    /// <summary>Some map mod is installed.</summary>
    public static bool Exists => _now != null;
    private static SatelliteMap? Satellite => _now == PdaMapFrom.Satellite ? _satellite : null;

    public static void Begin(ConfigFile config)
    {
        _hasDynamicMaps = IL2CPPChainloader.Instance.Plugins.ContainsKey(Plugin.DynamicMapsId);
        try { _satellite = new SatelliteMap(config); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Satellite cannot be used on the PDA: {e}"); }
        Step();
    }

    /// <summary>Every frame: is this still the right map? True when it is another one now. The old one is hidden by then.</summary>
    public static bool Step()
    {
        PdaMapFrom wanted = Plugin.Settings.MapFrom.Value;
        bool has = _satellite is { IsInstalled: true };
        PdaMapFrom? next = MapChoice.Of(wanted, _hasDynamicMaps, !DynamicMapsBridge.Failed, has, has && !_satellite!.Failed);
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

    public static bool Failed => _now == null || (Satellite is { } s ? s.Failed : DynamicMapsBridge.Failed);
    public static bool TryShow(RectTransform host) => _now != null && (Satellite is { } s ? s.TryShow(host) : DynamicMapsBridge.TryShow(host));
    public static bool IsVisible => _now != null && (Satellite is { } s ? s.IsVisible : DynamicMapsBridge.IsVisible);

    public static void Hide()
    {
        if (Satellite is { } s) s.Hide();
        else if (_now != null) DynamicMapsBridge.Hide();
    }

    /// <summary>Every frame while the map page is open. True when it moves, so that the page has to be drawn again.</summary>
    public static bool Update(float deltaTime)
    {
        if (Satellite is { } s)
        {
            s.Update(deltaTime);
            return s.IsMoving;
        }
        DynamicMapsBridge.UpdateZoom(deltaTime);
        return DynamicMapsBridge.IsZooming;
    }

    public static bool Zoom(float notches) => Satellite is { } s ? s.Zoom(notches) : DynamicMapsBridge.Zoom(notches);
    public static float? ZoomLevel => Satellite is { } s ? s.ZoomLevel : DynamicMapsBridge.ZoomLevel;

    /// <summary>Every frame, also while the PDA is away: Satellite closes its line to the server here, and Dynamic Maps gets its own colors back.</summary>
    public static bool Paint(PageColours? page)
    {
        bool changed = DynamicMapsBridge.Paint(_now == PdaMapFrom.DynamicMaps ? page : null);
        return _satellite is { IsInstalled: true } s && s.Paint(page) || changed;
    }

    /// <summary>For the settings page of the PDA: what Satellite shows, when it is installed.</summary>
    public static IEnumerable<PdaOption> Options(string section)
    {
        if (_satellite is { IsInstalled: true } s) yield return PdaOption.Choice(section, "Satellite shows", () => s.Shows.Value, v => s.Shows.Value = v);
    }

    /// <summary>What the page says while there is no map on it. Empty: there is one.</summary>
    public static string Notice(bool shown) => _now == null ? "Install Dynamic Maps to see the map here" : shown && IsVisible ? ""
        : Satellite is { Failed: true } s ? s.Why : Failed ? "This Dynamic Maps version has no map for the PDA" : "Finding your position";
}
