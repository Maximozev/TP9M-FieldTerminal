using System.Collections;
using System.Diagnostics;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

// By JoelHauser.

/// <summary>
/// Draws the map of Dynamic Maps in the colours of the page. The player's own map screen shows the very same map, so
/// everything keeps its own colour here and gets it back as soon as the map is not on the PDA.
/// </summary>
internal sealed class MapPaint
{
    /// <summary>A part of the ground: up to 16384 points, each with a colour.</summary>
    private sealed class Sheet
    {
        public required Mesh Mesh;
        public required Graphic Graphic;
        public Il2CppStructArray<Color32>? Own; // read when it is this one's turn
        public int Painted, Seen; // the number of the colours it has, 0: its own; the last look that found it
    }

    /// <summary>A marker's picture, a name, the ground behind it all.</summary>
    private sealed class Part
    {
        public required Graphic Graphic;
        public Color Own, Set;
        public TMP_Text? Text;
        public int Painted, Outlined, Seen;
        public float OwnWidth, OwnGrow;
        public Color32 OwnEdge;
        public bool IsGround;
    }

    // ms in a frame. Giving back is only handing over what was kept, and the player's own map may be open already.
    private const double Budget = 1.5, BackBudget = 3;

    private readonly Dictionary<object, Sheet> _sheets = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IntPtr, Part> _parts = [];
    private readonly List<object?> _look = []; // the markers and then the names of this look, gone through over some frames
    private readonly Stopwatch _watch = new();
    private MapInk _ink = new(default);
    private PageColours? _page;
    private int _number, _wanted, _count, _looks, _next, _names;
    private float _nextLook;
    private bool _told;

    /// <summary>Something still has the page's colours.</summary>
    public bool IsOn { get; private set; }

    private bool IsLooking => _next < _look.Count;

    /// <summary>Every frame. Returns true when something on the map looks different now.</summary>
    /// <param name="page">Null: everything gets its own colours back.</param>
    public bool Update(object screen, PageColours? page)
    {
        if (page == null && !IsOn) return false;
        bool fresh = page != _page;
        if (fresh)
        {
            _page = page;
            _wanted = page == null ? 0 : ++_number;
            if (page is { } colours) _ink = new MapInk(colours);
            _told = false;
        }
        _watch.Restart();
        bool changed = false;
        if (page != null)
        {
            IsOn = true;
            var view = LooseCall.Get(screen, "_mapView") as Component;
            if (view == null) return false;
            // Markers come and go, floors are made when they are first shown, and Dynamic Maps colours some markers again.
            int count = view.transform.hierarchyCount;
            if (fresh || !IsLooking && (count != _count || Time.time >= _nextLook))
            {
                (_count, _nextLook) = (count, Time.time + 0.25f);
                changed = Look(screen, view);
            }
            if (IsLooking) changed |= GoOn();
        }
        else if (fresh) changed = GiveBack();

        bool done = true, any = false;
        foreach ((object key, Sheet sheet) in _sheets)
        {
            if (sheet.Painted == _wanted) continue;
            // One in every frame at least, or a slow computer would never get to the end.
            if (any && _watch.Elapsed.TotalMilliseconds > (page == null ? BackBudget : Budget)) { done = false; break; }
            if (sheet.Mesh == null || sheet.Graphic == null) { _sheets.Remove(key); continue; }
            any = changed = true;
            Paint(sheet);
        }
        if (!done || page != null && IsLooking) return changed;
        if (!_told && _sheets.Count > 0)
        {
            _told = true;
            Plugin.Logger.LogInfo(page == null ? "The map has its own colors again" : $"The map is drawn in the theme's colours: {_sheets.Count} sheets, {_sheets.Values.Sum(s => s.Own?.Length ?? 0)} points, {_parts.Count} markers and names");
        }
        if (page == null) Forget();
        return changed;
    }

    /// <summary>Something went wrong half way: the map must not stay half in other colours. What can be given back is, at once.</summary>
    public void Undo()
    {
        (_page, _wanted) = (null, 0);
        foreach (Sheet sheet in _sheets.Values)
            try { if (sheet.Own != null && sheet.Mesh != null && sheet.Graphic != null) Paint(sheet); }
            catch (Exception) { /* The others still can. */ }
        foreach (Part part in _parts.Values)
            try { GiveBack(part); }
            catch (Exception) { /* The others still can. */ }
        Forget();
    }

    /// <summary>Everything has its own colours. What was kept of the map is a lot, and the next raid has another one.</summary>
    private void Forget()
    {
        IsOn = false;
        _sheets.Clear();
        _parts.Clear();
        _look.Clear();
        _next = 0;
    }

    private void Paint(Sheet sheet)
    {
        if (_wanted != 0) sheet.Mesh.colors32 = Inked(sheet.Own ??= sheet.Mesh.colors32);
        else if (sheet.Own != null) sheet.Mesh.colors32 = sheet.Own;
        sheet.Graphic.SetVerticesDirty();
        sheet.Painted = _wanted;
    }

    private static int Rgb(Color c) => (int)(Mathf.Clamp01(c.r) * 255f + 0.5f) << 16 | (int)(Mathf.Clamp01(c.g) * 255f + 0.5f) << 8 | (int)(Mathf.Clamp01(c.b) * 255f + 0.5f);
    private static bool Alike(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.0005f;

    private Il2CppStructArray<Color32> Inked(Il2CppStructArray<Color32> own)
    {
        var inked = new Il2CppStructArray<Color32>(own.Length);
        Span<Color32> from = own.AsSpan(), to = inked.AsSpan(); // asking the arrays for every single point takes far longer
        int last = -1;
        Color32 ink = default;
        for (int i = 0; i < from.Length; i++)
        {
            Color32 c = from[i];
            int rgb = c.r << 16 | c.g << 8 | c.b;
            if (rgb != last)
            {
                last = rgb;
                ink = Palette.Seen(_ink.Land(rgb));
            }
            ink.a = c.a; // some lie over others, and the edges fade out
            to[i] = ink;
        }
        return inked;
    }

    /// <summary>Finds what there is on the map now. GoOn then goes through the markers and names.</summary>
    private bool Look(object screen, object view)
    {
        _looks++;
        foreach (object? layer in (IEnumerable)LooseCall.Get(view, "_layers")!)
        {
            // Null: a floor nobody has looked at yet, or a picture instead of a drawing. Those keep their colours.
            if (layer is not Component alive || alive == null || LooseCall.Get(layer, "_vectorRenderer") is not { } drawing) continue;
            foreach (object batch in (IEnumerable)LooseCall.Get(drawing, "_batches")!)
            {
                if (!_sheets.TryGetValue(batch, out Sheet? sheet))
                    _sheets[batch] = sheet = new Sheet { Mesh = (Mesh)LooseCall.Get(batch, "Mesh")!, Graphic = (Graphic)LooseCall.GetAny(batch, "Graphic", "Image")! }; // 1.4.1 and 1.4.0
                sheet.Seen = _looks;
            }
        }
        foreach ((object key, Sheet sheet) in _sheets) if (sheet.Seen != _looks && sheet.Graphic == null) _sheets.Remove(key); // of an earlier map
        _look.Clear();
        _next = 0;
        foreach (object? marker in (IEnumerable)LooseCall.Get(view, "_markers")!) _look.Add(marker);
        _names = _look.Count;
        foreach (object? name in (IEnumerable)LooseCall.Get(view, "_labels")!) _look.Add(name);
        // It lies half black behind the map.
        return Paint(LooseCall.Get(screen, "_scrollMaskImage") as Graphic, true);
    }

    private bool GoOn()
    {
        bool changed = false;
        int first = _next;
        while (IsLooking && (_next == first || _watch.Elapsed.TotalMilliseconds < Budget))
        {
            bool name = _next >= _names;
            if (_look[_next++] is not Component there || there == null) continue; // removed since
            if (!name) changed |= Paint(LooseCall.Get(there, "Image") as Graphic, false);
            changed |= Paint(LooseCall.Get(there, "Label") as Graphic, false);
        }
        if (IsLooking) return changed;
        foreach ((IntPtr key, Part part) in _parts) if (part.Seen != _looks && part.Graphic == null) _parts.Remove(key); // of a marker that is gone
        return changed;
    }

    private bool Paint(Graphic? graphic, bool ground)
    {
        if (graphic == null) return false;
        Color now = graphic.color;
        bool changed = false;
        if (!_parts.TryGetValue(graphic.Pointer, out Part? part))
            _parts[graphic.Pointer] = part = new Part { Graphic = graphic, Own = now, IsGround = ground, Text = graphic.TryCast<TMP_Text>() };
        else if (!Alike(now, part.Set)) (part.Own, part.Painted) = (now, 0); // Dynamic Maps has given it another one since
        part.Seen = _looks;
        if (part.Painted != _wanted)
        {
            Color ink = ground ? Palette.Ink : Palette.Seen(_ink.Marker(Rgb(part.Own)));
            part.Set = new Color(ink.r, ink.g, ink.b, ground ? 1f : now.a); // how clear it is says which floor it is on
            part.Painted = _wanted; // first, so that Undo knows of it
            graphic.color = part.Set;
            changed = true;
        }
        // A name that is not shown yet has no material.
        if (part.Text is { } text && part.Outlined != _wanted && text.isActiveAndEnabled && text.fontSharedMaterial is { } material && material != null)
        {
            if (part.Outlined == 0) (part.OwnEdge, part.OwnWidth, part.OwnGrow) = EdgeOf(text);
            part.Outlined = _wanted;
            Outline(text, Palette.Outline, Palette.NameEdge, Palette.NameGrow);
            changed = true;
        }
        return changed;
    }

    /// <param name="grow">How much bolder the letters are.</param>
    internal static void Outline(TMP_Text text, Color32 color, float width, float grow)
    {
        text.outlineColor = color;
        text.outlineWidth = width;
        text.fontMaterial.SetFloat("_FaceDilate", grow);
        text.UpdateMeshPadding();
    }

    internal static (Color32 Color, float Width, float Grow) EdgeOf(TMP_Text text) =>
        (text.outlineColor, text.outlineWidth, text.fontSharedMaterial.HasProperty("_FaceDilate") ? text.fontSharedMaterial.GetFloat("_FaceDilate") : 0f);

    private bool GiveBack()
    {
        foreach (Part part in _parts.Values) GiveBack(part);
        return true;
    }

    private static void GiveBack(Part part)
    {
        if (part.Graphic == null) return;
        Color now = part.Graphic.color;
        if (part.Painted != 0 && Alike(now, part.Set)) part.Graphic.color = new Color(part.Own.r, part.Own.g, part.Own.b, part.IsGround ? part.Own.a : now.a);
        if (part.Outlined != 0 && part.Text is { } text && text.fontSharedMaterial != null) Outline(text, part.OwnEdge, part.OwnWidth, part.OwnGrow);
        part.Painted = part.Outlined = 0;
    }
}
