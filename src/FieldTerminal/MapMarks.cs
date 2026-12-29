using System.Collections;
using System.Diagnostics;
using System.Reflection;
using BepInEx.Configuration;
using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// What the player wants to see of the map of Dynamic Maps on the PDA. The player's own map screen shows the very same markers, so nothing of
/// theirs is switched off or changed: a hidden one gets a group of our own that makes it see-through, which Dynamic Maps never looks at. All of
/// it is taken back as soon as the map leaves the PDA. As long as everything is chosen, nothing is touched at all.
/// </summary>
internal sealed class MapMarks
{
    private const string Section = "Map of Dynamic Maps", Names = "Names";
    private const double Budget = 1.0; // ms in a frame

    /// <summary>A group that makes a part see-through together with everything on it.</summary>
    private sealed class Veil
    {
        private CanvasGroup? _group;
        private bool _ours;
        private float _own = 1f;

        public bool Set(GameObject on, bool hidden)
        {
            if (_group == null)
            {
                if (!hidden) return false;
                _group = on.GetComponent<CanvasGroup>();
                _ours = _group == null;
                if (_group == null) _group = on.AddComponent<CanvasGroup>();
                _own = _group.alpha;
            }
            float wanted = hidden ? 0f : _own;
            if (_group.alpha == wanted) return false;
            _group.alpha = wanted;
            return true;
        }

        public void Lift()
        {
            if (_group == null) return;
            _group.alpha = _own;
            if (_ours) UnityEngine.Object.Destroy(_group);
            _group = null;
        }
    }

    /// <summary>A marker, the name of a place, or a floor.</summary>
    private sealed class Mark
    {
        public required Component There;
        public readonly Veil All = new(), Name = new();
        public Graphic? Image;
        public TMP_Text? Label;
        public MapKind Kind;
        public string? Category;
        public bool IsPlaceName;
        // How large they were, and where the name of a marker was. Taken when that is changed for the first time.
        public Vector3 OwnImage, OwnLabel;
        public Vector2 OwnPlace;
        public float OwnFont;
        public bool Sized;
    }

    private readonly ConfigEntry<bool>?[] _shows = new ConfigEntry<bool>?[MapKinds.All.Count]; // by kind. Null: this version has none of it
    private readonly ConfigEntry<bool> _markerNames, _placeNames, _otherFloors, _floorMarkers, _shrink;
    private readonly ConfigEntry<float> _iconSize, _nameSize, _placeSize;
    private readonly Dictionary<IntPtr, Mark> _marks = [], _floors = [];
    private readonly List<object?> _look = [];
    private readonly Stopwatch _watch = new();
    private int _count, _next, _names;
    private float _nextLook;
    private float _small = 1f; // the size of all markers and names at this zoom
    private bool _changed, _plain, _failed;

    /// <summary>Something on the map is hidden or has another size.</summary>
    public bool IsOn { get; private set; }

    public IReadOnlyList<PdaOption> Options { get; }

    /// <param name="mod">Dynamic Maps itself: only what this version has can be chosen.</param>
    public MapMarks(ConfigFile config, Assembly mod)
    {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;
        Type[] types = mod.GetTypes();
        Type? own = types.FirstOrDefault(t => t.Name == "Settings" && t.GetField("ShowPlayerMarker", any) != null);
        var options = new List<PdaOption>();
        foreach (MapKindInfo kind in MapKinds.All)
        {
            FieldInfo? theirs = kind.Own == null ? null : own?.GetField(kind.Own, any);
            if (own != null && kind.Own != null && theirs == null) continue;
            if (kind.Kind == MapKind.Helicopter && theirs?.GetValue(null) == null) continue; // it only makes that one when the mod for it is there
            // Before 1.3.1 the two kinds of loot cannot be told apart.
            if (kind.Kind == MapKind.ContainerLoot && !types.Any(t => t.Name == "ContainerLootMarkerProvider")) continue;
            ConfigEntry<bool> shows = _shows[(int)kind.Kind] = config.Bind(Section, kind.Name, true, Settings.Inside($"Shows {kind.Text} on the PDA. Your own map screen and mini map are not affected.{(theirs == null ? "" : " What is switched off in the settings of Dynamic Maps, or needs a better intelligence center there, cannot be shown here.")}"));
            options.Add(PdaOption.Switch(kind.Group, kind.Name, () => shows.Value, on => shows.Value = on).Quick(kind.Quick)
                .Noted(() => theirs?.GetValue(null) is ConfigEntry<bool> { Value: false } ? "off in Dynamic Maps" : ""));
        }
        ConfigEntry<bool> Switch(string name, string text, bool quick = false)
        {
            ConfigEntry<bool> e = config.Bind(Section, name, true, Settings.Inside(text));
            options.Add(PdaOption.Switch(Names, name, () => e.Value, on => e.Value = on).Quick(quick));
            return e;
        }
        ConfigEntry<float> Size(string name, string text)
        {
            ConfigEntry<float> e = config.Bind(Section, name, 1f, Settings.Inside(text, new AcceptableValueRange<float>(0.5f, 2f)));
            options.Add(PdaOption.Number(Names, name, 0.5f, 2f, 0.1f, () => e.Value, v => e.Value = v));
            return e;
        }
        _placeNames = Switch("Names of places", "Shows the names of buildings and places on the PDA.", true);
        _markerNames = Switch("Names of markers", "Shows the names under extracts, transits, tasks and the like on the PDA.");
        _iconSize = Size("Marker size", "How large the markers are on the PDA. 1 is normal.");
        _nameSize = Size("Marker name size", "How large the names under the markers are on the PDA. 1 is normal.");
        _placeSize = Size("Place name size", "How large the names of places are on the PDA. 1 is normal.");
        _floorMarkers = Switch("Markers on other floors", "Shows markers that are above or below you, which are fainter. You are always shown.");
        _otherFloors = Switch("Other floors", "Shows the floors around and below the one you are on. Off: only your own floor.");
        _shrink = Switch("Smaller when zoomed out", "Markers and names on the PDA's map get smaller the further it is zoomed out, so that they do not cover each other.");
        Options = options;

        void Changed(object? sender, EventArgs e) => _changed = true;
        foreach (ConfigEntry<bool>? e in _shows.Append(_placeNames).Append(_markerNames).Append(_floorMarkers).Append(_otherFloors).Append(_shrink)) if (e != null) e.SettingChanged += Changed;
        foreach (ConfigEntry<float> e in new[] { _iconSize, _nameSize, _placeSize }) e.SettingChanged += Changed;
        _changed = true;
    }

    /// <summary>Every frame. Returns true when something on the map looks different now.</summary>
    /// <param name="onPda">The map is on the PDA now, and nowhere else.</param>
    /// <param name="zoom">See DynamicMapsBridge.ZoomLevel.</param>
    public bool Update(object screen, bool onPda, float? zoom)
    {
        if (_failed || !onPda && !IsOn) return false;
        try
        {
            if (!onPda) { GiveBack(); return true; }
            float small = _shrink.Value ? NameShrink.Of(zoom, _small) : 1f;
            if (small != _small) (_small, _changed, _tells) = (small, true, true);
            if (_changed)
            {
                _plain = _shows.All(e => e is not { Value: false }) && _placeNames.Value && _markerNames.Value && _floorMarkers.Value && _otherFloors.Value && _iconSize.Value == 1f && _nameSize.Value == 1f && _placeSize.Value == 1f && _small == 1f;
                (_changed, _nextLook) = (false, 0f);
                _look.Clear(); // begun with the choices from before
                _next = 0;
            }
            if (_plain)
            {
                if (!IsOn) return false;
                GiveBack();
                return true;
            }
            if (LooseCall.Get(screen, "_mapView") is not Component view || view == null) return false;
            _watch.Restart();
            bool changed = false;
            // A new marker is looked at in the frame in which it appears: what is hidden must not flash up.
            int count = view.transform.hierarchyCount;
            if (count != _count || _next >= _look.Count && Time.time >= _nextLook)
            {
                (_count, _nextLook) = (count, Time.time + 0.25f);
                changed = Look(view);
                _count = view.transform.hierarchyCount;
            }
            int first = _next;
            while (_next < _look.Count && (_next == first || _watch.Elapsed.TotalMilliseconds < Budget)) changed |= Next();
            if (_tells && _look.Count > 0 && _next >= _look.Count) Tell(zoom);
            return changed;
        }
        catch (Exception e)
        {
            _failed = true;
            GiveBack();
            Plugin.Logger.LogWarning($"Choosing what the map of Dynamic Maps shows on the PDA does not work with this version, so it shows everything: {e}");
            return true;
        }
    }

    private bool _tells;

    /// <summary>For the log: the size of markers and names, and what became of one that can be seen.</summary>
    private void Tell(float? zoom)
    {
        _tells = false;
        Mark? place = _marks.Values.FirstOrDefault(m => m.IsPlaceName && m.Label != null), marker = _marks.Values.FirstOrDefault(m => !m.IsPlaceName && m.Label != null && m.Label.gameObject.activeInHierarchy);
        string Now(Mark? mark) => mark == null ? "none" : mark.IsPlaceName ? $"{mark.Label!.text} font {mark.OwnFont:F1} to {mark.Label.fontSize:F1}" : $"{mark.Label!.text} scale {mark.OwnLabel.x:F2} to {mark.Label.rectTransform.localScale.x:F2}";
        ActionLog.Did($"markers and names on the map at {_small:P0}, zoom {zoom?.ToString("P0") ?? "unknown"}, place: {Now(place)}, marker: {Now(marker)}");
    }

    /// <summary>Everything is as Dynamic Maps made it. At once, because the player's own map may be open already.</summary>
    public void GiveBack()
    {
        if (!IsOn) return;
        IsOn = false;
        foreach (Mark mark in _marks.Values.Concat(_floors.Values))
        {
            if (mark.There == null) continue;
            try
            {
                mark.All.Lift();
                mark.Name.Lift();
                if (mark.Sized) Size(mark, 1f, 1f);
            }
            catch (Exception e) { Plugin.Logger.LogWarning($"A marker of Dynamic Maps could not be given back: {e.Message}"); }
        }
        _marks.Clear();
        _floors.Clear();
        _look.Clear();
        _next = _count = 0;
        _nextLook = 0f;
        ActionLog.Did("the map of Dynamic Maps shows everything again");
    }

    private bool Look(object view)
    {
        if (!IsOn)
        {
            IsOn = true; // first, so that whatever happens is given back
            ActionLog.Did($"the map of Dynamic Maps shows what is chosen for the PDA, hidden: {string.Join(", ", Options.Where(o => o.IsOn() == false).Select(o => o.Name))}");
        }
        bool changed = false;
        foreach (object? floor in (IEnumerable)LooseCall.Get(view, "_layers")!)
        {
            if (floor is not Component there || there == null) continue;
            if (!_floors.TryGetValue(there.Pointer, out Mark? mark)) _floors[there.Pointer] = mark = new Mark { There = there };
            changed |= mark.All.Set(there.gameObject, !_otherFloors.Value && LooseCall.Get(there, "Status")?.ToString() is "Hidden" or "Underneath");
        }
        // The newest first: they are at the end of the list.
        _look.Clear();
        _next = 0;
        foreach (object? marker in (IEnumerable)LooseCall.Get(view, "_markers")!) _look.Add(marker);
        _look.Reverse();
        _names = _look.Count;
        foreach (object? name in (IEnumerable)LooseCall.Get(view, "_labels")!) _look.Add(name);
        return changed;
    }

    private bool Next()
    {
        bool name = _next >= _names, changed = false;
        object? next = _look[_next++];
        if (next is Component there && there != null)
        {
            if (!_marks.TryGetValue(there.Pointer, out Mark? mark))
            {
                _marks[there.Pointer] = mark = new Mark { There = there, IsPlaceName = name, Label = LooseCall.Get(there, "Label") as TMP_Text };
                if (!name)
                {
                    mark.Image = LooseCall.Get(there, "Image") as Graphic;
                    mark.Category = LooseCall.Get(there, "Category") as string;
                    mark.Kind = MapKinds.Of(mark.Category, LooseCall.Get(there, "_imagePath") as string);
                }
            }
            else if (!name && MapKinds.CanChange(mark.Kind)) mark.Kind = MapKinds.Of(mark.Category, LooseCall.Get(there, "_imagePath") as string);
            changed = name ? ShowPlace(mark) : Show(mark);
        }
        if (_next >= _look.Count) foreach ((IntPtr key, Mark mark) in _marks.ToArray()) if (mark.There == null) _marks.Remove(key);
        return changed;
    }

    private bool Show(Mark mark)
    {
        // Dynamic Maps draws what is on another floor fainter.
        bool elsewhere = mark.Kind != MapKind.You && mark.Image is { } image && image != null && image.color.a < 0.99f;
        bool changed = mark.All.Set(mark.There.gameObject, _shows[(int)mark.Kind] is { Value: false } || elsewhere && !_floorMarkers.Value);
        if (mark.Label != null) changed |= mark.Name.Set(mark.Label.gameObject, !_markerNames.Value);
        return Size(mark, _iconSize.Value * _small, _nameSize.Value * _small) || changed;
    }

    private bool ShowPlace(Mark mark) => mark.All.Set(mark.There.gameObject, !_placeNames.Value) | Size(mark, 1f, _placeSize.Value * _small);

    /// <summary>Only parts of a marker that Dynamic Maps itself never scales: it writes the size of the marker as a whole with every zoom.</summary>
    private static bool Size(Mark mark, float icon, float name)
    {
        bool hasImage = mark.Image != null, hasLabel = mark.Label != null;
        if (!mark.Sized)
        {
            if (icon == 1f && name == 1f) return false;
            mark.Sized = true;
            if (hasImage) mark.OwnImage = mark.Image!.rectTransform.localScale;
            if (hasLabel) (mark.OwnLabel, mark.OwnPlace, mark.OwnFont) = (mark.Label!.rectTransform.localScale, mark.Label.rectTransform.anchoredPosition, mark.Label.fontSize);
        }
        bool changed = false;
        if (mark.IsPlaceName)
        {
            if (!hasLabel || Mathf.Approximately(mark.Label!.fontSize, mark.OwnFont * name)) return false;
            mark.Label.fontSize = mark.OwnFont * name;
            return true;
        }
        void Scale(RectTransform part, Vector3 to) { if (part.localScale == to) return; part.localScale = to; changed = true; }
        if (hasImage) Scale(mark.Image!.rectTransform, mark.OwnImage * icon);
        if (!hasLabel) return changed;
        Scale(mark.Label!.rectTransform, mark.OwnLabel * name);
        // The name stays right under a picture of another size.
        Vector2 place = mark.OwnPlace - new Vector2(0f, hasImage ? mark.Image!.rectTransform.sizeDelta.y * (icon - 1f) / 2f : 0f);
        if (mark.Label.rectTransform.anchoredPosition != place) { mark.Label.rectTransform.anchoredPosition = place; changed = true; }
        return changed;
    }
}
