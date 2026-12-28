using FieldTerminal.Core;
using FieldTerminal.Core.Satellite;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;

namespace FieldTerminal;

/// <summary>Draws the signs, lines and names over the photographs. All signs are one mesh, so there is one picture to draw whatever is on the map.</summary>
internal sealed class SatelliteMarks
{
    private const int MostNewNames = 6; // in one go: letters take the game longer than everything else

    private sealed class Letters { public required TextMeshProUGUI Text; public string Key = ""; public MarkLabel Shown; public bool IsUsed, IsOn = true; }

    private readonly RectTransform _names;
    private readonly CanvasRenderer _renderer;
    private readonly Mesh _mesh;
    private readonly Texture2D _signs;
    private readonly TMP_FontAsset _font;
    private readonly List<Letters> _letters = [];
    private readonly Dictionary<string, Letters> _byKey = [];
    private readonly Color32[] _inks = new Color32[MarkInks.Count];
    private readonly Color[] _letterInks = new Color[MarkInks.Count];
    private readonly (float U, float V, float Size)[] _cells = new (float, float, float)[256];
    private Vector3[] _corners = [];
    private Vector2[] _uvs = [];
    private Color32[] _colours = [];
    private Il2CppStructArray<Vector3> _sentCorners = new(0);
    private Il2CppStructArray<Vector2> _sentUvs = new(0);
    private Il2CppStructArray<Color32> _sentColours = new(0);
    private Material? _edge;
    private Color _edgeColour;
    private int _room, _last;

    /// <param name="like">A text of the page, for its letters.</param>
    public SatelliteMarks(RectTransform root, TMP_Text like, byte[] signs)
    {
        _font = like.font;
        RectTransform marks = SatelliteMap.Part("Signs", root);
        _renderer = marks.gameObject.AddComponent<CanvasRenderer>();
        _names = SatelliteMap.Part("Names", root);
        _signs = new Texture2D(MarkShapes.Size, MarkShapes.Size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave, name = "PDA map signs" };
        Compat.FullSize.Keep(_signs);
        unsafe { fixed (byte* from = signs) _signs.LoadRawTextureData((nint)from, signs.Length); }
        _signs.Apply(false, true);
        _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "PDA map signs" };
        _mesh.MarkDynamic();
        foreach (MarkShape shape in Enum.GetValues<MarkShape>()) for (int rim = 0; rim < 2; rim++) _cells[(int)shape * 2 + rim] = MarkShapes.Place(shape, rim == 1);
        _renderer.materialCount = 1;
        _renderer.SetMaterial(Canvas.GetDefaultCanvasMaterial(), 0);
        _renderer.SetTexture(_signs);
        _renderer.SetColor(Color.white);
    }

    /// <summary>Another interface of the PDA has other letters, and then all of them are made again.</summary>
    public bool IsOther(TMP_FontAsset font) => _font != font;

    /// <summary>The edge of the page: nothing may be drawn over the frame around it.</summary>
    public void Clip(Rect inCanvas) => _renderer.EnableRectClipping(inCanvas);

    public void Colour(PageColours? page)
    {
        for (int i = 0; i < _inks.Length; i++)
        {
            Color ink = Palette.Seen(MarkInks.Of((MarkInk)i, page));
            _inks[i] = ink;
            _letterInks[i] = ink;
        }
        _edgeColour = SatelliteMap.Picture(MarkInks.Of(MarkInk.Shade, page));
        if (_edge != null) _edge.SetColor("_OutlineColor", _edgeColour);
        foreach (Letters one in _letters) one.Shown = default;
    }

    /// <summary>Returns false when some names have to wait for the next time.</summary>
    public bool Draw(Sketch sketch)
    {
        Room(sketch.Count);
        float[] c = sketch.Corners;
        for (int i = 0, v = 0, o = 0; i < sketch.Count; i++, v += 4)
        {
            (float u, float w, float size) = _cells[sketch.Shapes[i]];
            Color32 ink = _inks[sketch.Inks[i]];
            ink.a = sketch.Alphas[i];
            for (int k = 0; k < 4; k++, o += 2)
            {
                _corners[v + k] = new Vector3(c[o], c[o + 1], 0f);
                _uvs[v + k] = new Vector2(k < 2 ? u : u + size, k is 0 or 3 ? w : w + size);
                _colours[v + k] = ink;
            }
        }
        // What was more last time has no size now.
        for (int v = sketch.Count * 4; v < _last * 4; v++) _corners[v] = default;
        _last = sketch.Count;
        Compat.Bulk.Copy(_corners, _sentCorners);
        Compat.Bulk.Copy(_uvs, _sentUvs);
        Compat.Bulk.Copy(_colours, _sentColours);
        _mesh.vertices = _sentCorners;
        _mesh.uv = _sentUvs;
        _mesh.colors32 = _sentColours;
        _renderer.SetMesh(_mesh);
        return Names(sketch.Labels);
    }

    private void Room(int count)
    {
        if (count <= _room && _room > 0) return;
        _room = 128;
        while (_room < count) _room *= 2;
        (_corners, _uvs, _colours) = (new Vector3[_room * 4], new Vector2[_room * 4], new Color32[_room * 4]);
        (_sentCorners, _sentUvs, _sentColours) = (new(_room * 4), new(_room * 4), new(_room * 4));
        var corners = new int[_room * 6];
        for (int i = 0, o = 0; i < _room; i++, o += 6)
        {
            int v = i * 4;
            (corners[o], corners[o + 1], corners[o + 2], corners[o + 3], corners[o + 4], corners[o + 5]) = (v, v + 1, v + 2, v + 2, v + 3, v);
        }
        _mesh.Clear();
        _mesh.vertices = _sentCorners;
        _mesh.triangles = new Il2CppStructArray<int>(corners);
        // Unity sorts what it draws by how large it is, and does not look again when only the corners change.
        _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 1f));
        _last = 0;
    }

    private bool Names(List<MarkLabel> labels)
    {
        foreach (Letters one in _letters) one.IsUsed = false;
        int fresh = 0;
        bool all = true;
        // Those that are there already keep their place: writing the same letters again costs nothing.
        foreach (MarkLabel label in labels) if (_byKey.TryGetValue(label.Key, out Letters? has)) has.IsUsed = true;
        foreach (MarkLabel label in labels)
        {
            if (!_byKey.TryGetValue(label.Key, out Letters? one))
            {
                if (++fresh > MostNewNames) { all = false; continue; }
                one = Free();
                if (one.Key.Length > 0) _byKey.Remove(one.Key);
                (one.Key, one.IsUsed) = (label.Key, true);
                _byKey[label.Key] = one;
            }
            MarkLabel was = one.Shown;
            TextMeshProUGUI text = one.Text;
            if (was.Text != label.Text) text.text = label.Text;
            if (was.Size != label.Size) text.fontSize = label.Size;
            if (was.Ink != label.Ink || was.Alpha != label.Alpha || was.Text == null) { Color ink = _letterInks[(int)label.Ink]; ink.a = label.Alpha; text.color = ink; }
            if (was.Right != label.Right || was.Up != label.Up) text.rectTransform.anchoredPosition = new Vector2(label.Right, label.Up);
            one.Shown = label;
            if (!one.IsOn) text.enabled = one.IsOn = true;
        }
        foreach (Letters one in _letters) if (!one.IsUsed && one.IsOn) one.Text.enabled = one.IsOn = false;
        return all;
    }

    private Letters Free()
    {
        foreach (Letters one in _letters) if (!one.IsUsed) return one;
        var made = new Letters { Text = Write(_names) };
        _letters.Add(made);
        return made;
    }

    /// <summary>A text in the letters of the page, with an edge that keeps it apart from the photograph.</summary>
    public TextMeshProUGUI Write(RectTransform on)
    {
        RectTransform place = SatelliteMap.Part("Name", on);
        place.sizeDelta = new Vector2(300f, 24f);
        var text = place.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = _font;
        text.raycastTarget = false;
        text.richText = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.alignment = TextAlignmentOptions.Center;
        if (_edge == null)
        {
            // One material for all of them. Setting the edge on a text would make one for each.
            _edge = new Material(_font.material) { hideFlags = HideFlags.HideAndDontSave };
            _edge.EnableKeyword("OUTLINE_ON");
            _edge.SetFloat("_OutlineWidth", Palette.NameEdge);
            _edge.SetFloat("_FaceDilate", Palette.NameGrow);
            _edge.SetColor("_OutlineColor", _edgeColour);
        }
        text.fontSharedMaterial = _edge;
        return text;
    }

    public void Destroy()
    {
        UnityEngine.Object.Destroy(_mesh);
        UnityEngine.Object.Destroy(_signs);
        if (_edge != null) UnityEngine.Object.Destroy(_edge);
    }
}
