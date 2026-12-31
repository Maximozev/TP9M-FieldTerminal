using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The camera app: it covers the whole page with what the lens on the back sees. The shutter, the zoom, photo or video and the last photo are in a bar on the right,
/// where the thumb is. It is dark in every theme, so that the picture looks the same on all of them.
/// </summary>
internal sealed class CameraView
{
    private const float Bar = 48f, Edge = 4f, Shutter = 34f;
    /// <summary>How much wider than high the picture is: that of the photos too.</summary>
    public const float Shape = 4f / 3f;
    private static readonly Color Ground = new(0.022f, 0.024f, 0.026f), Key = new(0.105f, 0.112f, 0.118f), Lit = new(0.205f, 0.215f, 0.225f), Sign = new(0.863f, 0.869f, 0.853f), Quiet = new(0.541f, 0.557f, 0.561f), Red = new(0.72f, 0.13f, 0.10f), Record = new(0.85f, 0.27f, 0.22f);

    private readonly RectTransform _root;
    private readonly RawImage _picture, _last;
    private readonly Image _blink;
    private readonly TextMeshProUGUI _zoom, _note, _time;
    private readonly List<Image> _corners = []; // the lower ones: two lines need their place
    private readonly PdaScreen _screen;
    private readonly RectTransform _strip; // the dark ground of the line at the bottom
    private readonly float _low, _room;
    private string _said = "";
    private const float NoteSize = 11.5f;
    private const string Between = "   "; // the parts of the hint
    private readonly TextMeshProUGUI? _flash, _kind, _steady;
    private readonly GameObject _photos, _calm; // the last photo, or in its place the stabilizer while the shutter takes videos
    private readonly RectTransform _films; // the red sign and the time, while a video is taken
    private readonly RawImage? _shutter;
    private readonly Image _stop; // instead of the middle of the shutter, while a video is taken
    private readonly RectTransform _heat; // the switch for the thermal picture, only on a PDA that has it
    private readonly Image _heatOn;
    private readonly TextMeshProUGUI _heatName;
    private readonly RectTransform _hot; // below it while it is on: whether warm is white or black
    private readonly TextMeshProUGUI _hotName;
    private bool _videos, _over;
    private readonly List<ScreenButton> _buttons = [];
    private float _dark;

    public bool IsOpen { get; private set; }
    /// <summary>The middle of the picture on the page.</summary>
    public float MiddleX { get; }
    public float MiddleY { get; }

    /// <param name="shoot">The shutter.</param>
    /// <param name="zoom">So many steps closer.</param>
    /// <param name="close">Back to the page.</param>
    /// <param name="flash">Off, on, automatic.</param>
    /// <param name="kind">Photos or videos.</param>
    /// <param name="steady">The stabilizer: off, on, strong.</param>
    /// <param name="heat">The thermal picture on or off.</param>
    /// <param name="hot">Warm is white or black in it.</param>
    public CameraView(PdaScreen screen, Transform canvas, Action shoot, Action<float> zoom, Action close, Action flash, Action kind, Action steady, Action heat, Action hot, CameraView? before)
    {
        const float wide = PdaScreen.PageWidth, high = PdaScreen.PageHeight;
        _root = PdaScreen.Place(canvas, 0f, 0f, wide, high);
        PdaScreen.Box(_root, 0f, 0f, wide, high, Ground);
        _buttons.Add(new ScreenButton(() => "the picture of the camera", 0f, 0f, wide, high, () => true, () => { }) { Does = Deed.Click });
        // As large as fits beside the bar, in the middle of what is left.
        float room = wide - Bar - 2f * Edge, height = Mathf.Min(high - 2f * Edge, room / Shape), across = height * Shape, x = Edge + (room - across) / 2f, y = (high - height) / 2f;
        _picture = Picture(_root, x, y, across, height);
        foreach (bool right in new[] { false, true })
        foreach (bool low in new[] { false, true })
        {
            float cx = right ? x + across - 12f : x + 12f, cy = low ? y + height - 22f : y + 12f;
            Image flat = PdaScreen.Box(_root, right ? cx - 14f : cx, low ? cy - 1f : cy, 14f, 1f, Sign), up = PdaScreen.Box(_root, right ? cx - 1f : cx, low ? cy - 14f : cy, 1f, 14f, Sign);
            if (low) _corners.AddRange([flat, up]);
        }
        float mx = x + across / 2f, my = y + height / 2f;
        (MiddleX, MiddleY) = (mx, my);
        PdaScreen.Box(_root, mx - 5f, my - 0.4f, 10f, 0.8f, Sign);
        PdaScreen.Box(_root, mx - 0.4f, my - 5f, 0.8f, 10f, Sign);
        _blink = PdaScreen.Box(_root, x, y, across, height, Color.black);
        _blink.enabled = false;
        // On a dark strip, or it could not be read in front of snow.
        _strip = PdaScreen.Box(_root, x, y + height - 17f, across, 17f, new Color(0f, 0f, 0f, 0.45f)).rectTransform;
        (_screen, _low, _room) = (screen, y + height, across - 60f);
        _note = screen.Text(_root, x + 8f, y + height - 16f, across - 60f, 15f, 11.5f, Sign, TextAlignmentOptions.Left);
        _zoom = screen.Text(_root, x + across - 52f, y + height - 16f, 44f, 15f, 11.5f, Sign, TextAlignmentOptions.Right);

        _films = PdaScreen.Place(_root, x + 20f, y + 18f, 88f, 17f);
        PdaScreen.Box(_films, 0f, 0f, 88f, 17f, new Color(0f, 0f, 0f, 0.45f));
        PdaScreen.Box(_films, 6f, 5f, 7f, 7f, Red);
        _time = screen.Text(_films, 18f, 1f, 68f, 15f, 11.5f, Sign, TextAlignmentOptions.Left);
        _films.gameObject.SetActive(false);

        // Inside the corner of the picture: the bar has no place left.
        const float heatWide = 62f, heatHigh = 18f;
        float hx = x + across - 20f - heatWide, hy = y + 18f;
        _heat = PdaScreen.Place(_root, hx, hy, heatWide, heatHigh);
        _heatOn = PdaScreen.Box(_heat, 0f, 0f, heatWide, heatHigh, Shade);
        _heatName = screen.Text(_heat, 0f, 0f, heatWide, heatHigh, 11.5f, Sign, TextAlignmentOptions.Center, "Thermal");
        _buttons.Add(new ScreenButton(() => "thermal", hx, hy, heatWide, heatHigh, () => _heat.gameObject.activeSelf, heat) { Does = Deed.Camera, Hover = over => { _heatOver = over; PaintHeat(); } });
        _heat.gameObject.SetActive(false);
        float under = hy + heatHigh + 3f;
        _hot = PdaScreen.Place(_root, hx, under, heatWide, heatHigh);
        Image hotBack = PdaScreen.Box(_hot, 0f, 0f, heatWide, heatHigh, Shade);
        _hotName = screen.Text(_hot, 0f, 0f, heatWide, heatHigh, 11.5f, Sign, TextAlignmentOptions.Center, Name(Plugin.Settings.Heat.Value));
        _buttons.Add(new ScreenButton(() => "white or black hot", hx, under, heatWide, heatHigh, () => _hot.gameObject.activeSelf, hot) { Does = Deed.Camera, Hover = over => { hotBack.color = over ? Lit : Shade; PdaScreen.Touched = true; } });
        _hot.gameObject.SetActive(false);

        const float key = Bar - Edge, part = (key - 2f) / 2f;
        float left = wide - Bar;
        TextMeshProUGUI? Button(string name, float top, float tall, Deed does, Action press, Icon? icon, string text, float aside = 0f, float across = key, Transform? on = null, Func<bool>? shown = null)
        {
            Image back = PdaScreen.Box(on ?? _root, left + aside, top, across, tall, Key);
            TextMeshProUGUI? words = null;
            if (icon is { } sign) PdaScreen.Sign(_root, sign, left + aside + across / 2f - 7f, top + tall / 2f - 7f, 14f, Sign);
            else words = screen.Text(back.transform, 0f, 0f, across, tall, 12f, Sign, TextAlignmentOptions.Center, text);
            _buttons.Add(new ScreenButton(() => name, left + aside, top, aside + across < key ? across + 1f : Bar - aside, tall, shown ?? (() => true), press) { Does = does, Hover = over => back.color = over ? Lit : Key });
            return words;
        }
        Button("close the camera", y, 24f, Deed.Back, close, null, "Close");
        Button("camera further", 38f, 26f, Deed.ZoomOut, () => zoom(-1f), Icon.Minus, "", 0f, part);
        Button("camera closer", 38f, 26f, Deed.ZoomIn, () => zoom(1f), Icon.Plus, "", part + 2f, part);
        _kind = Button("photo or video", 74f, 24f, Deed.Camera, kind, null, "Photo");
        float middle = left + key / 2f, from = 116f;
        _shutter = PdaScreen.Sign(_root, Icon.On, middle - Shutter * 0.62f, from + Shutter / 2f - Shutter * 0.62f, Shutter * 1.24f, Sign);
        _buttons.Add(new ScreenButton(() => "the shutter", left, from - 4f, Bar, Shutter + 8f, () => true, shoot) { Does = Deed.Ok, Hover = over => { _over = over; Paint(); } });
        _stop = PdaScreen.Box(_root, middle - 8f, from + Shutter / 2f - 8f, 16f, 16f, Ground);
        PdaScreen.Box(_stop.transform, 1.5f, 1.5f, 13f, 13f, Red);
        _stop.gameObject.SetActive(false);
        // What it is for stands above it, like that of the last photo: both words do not fit on one key.
        screen.Text(_root, left, 170f, Bar - Edge, 12f, 9.5f, Quiet, TextAlignmentOptions.Center, "Flash");
        _flash = Button("flash", 184f, 24f, Deed.Camera, flash, null, Name(Plugin.Settings.Flash.Value));
        RectTransform photos = PdaScreen.Place(_root, 0f, 0f, wide, high), calm = PdaScreen.Place(_root, 0f, 0f, wide, high);
        (_photos, _calm) = (photos.gameObject, calm.gameObject);
        screen.Text(photos, left, 226f, Bar - Edge, 12f, 9.5f, Quiet, TextAlignmentOptions.Center, "Last");
        float small = Bar - Edge;
        _last = Picture(photos, left, 240f, small, small / Shape);
        screen.Text(calm, left, 226f, Bar - Edge, 12f, 9.5f, Quiet, TextAlignmentOptions.Center, "Steady");
        _steady = Button("stabilizer", 240f, 24f, Deed.Camera, steady, null, Name(Plugin.Settings.Steady.Value), on: calm, shown: () => _videos);
        _calm.SetActive(false);
        if (before is { IsOpen: true }) (_picture.texture, _last.texture, _last.enabled, _picture.enabled, IsOpen) = (before._picture.texture, before._last.texture, before._last.enabled, before._picture.enabled, true);
        _root.gameObject.SetActive(IsOpen);
    }

    private static readonly Color Shade = new(0f, 0f, 0f, 0.45f);
    private bool _heatOver, _heats;

    /// <summary>Light with dark letters while it is on.</summary>
    private void PaintHeat()
    {
        _heatOn.color = _heats ? Sign : _heatOver ? Lit : Shade;
        _heatName.color = _heats ? Ground : Sign;
        PdaScreen.Touched = true;
    }

    /// <summary>The shutter is red when it takes videos.</summary>
    private void Paint()
    {
        if (_shutter == null) return;
        _shutter.color = Color.Lerp(_videos ? Record : Sign, Color.white, _over ? 0.35f : 0f);
        PdaScreen.Touched = true;
    }

    private static string Name(PdaFlash flash) => flash switch { PdaFlash.On => "On", PdaFlash.Automatic => "Auto", _ => "Off" };

    private static string Name(PdaHeat heat) => heat == PdaHeat.BlackHot ? "Black hot" : "White hot";

    /// <summary>Asked for in every frame, so not with ToString.</summary>
    private static string Name(PdaSteady steady) => steady switch { PdaSteady.On => "On", PdaSteady.Strong => "Strong", _ => "Off" };

    private static RawImage Picture(Transform on, float x, float y, float wide, float high)
    {
        var image = PdaScreen.Place(on, x, y, wide, high).gameObject.AddComponent<RawImage>();
        image.raycastTarget = image.enabled = false;
        return image;
    }

    public void Open(Texture view, Texture? last)
    {
        (_picture.texture, _picture.enabled, _dark) = (view, true, 0f);
        Last(last);
        Set(true);
    }

    public void Close() { if (IsOpen) Set(false); }

    private void Set(bool open)
    {
        IsOpen = open;
        _root.gameObject.SetActive(open);
        _root.SetAsLastSibling();
        PdaScreen.Touched = true;
    }

    /// <summary>The line at the bottom. Keys can have long names: what would only fit with small letters goes on in a second line.</summary>
    private void Say(string note)
    {
        if (note == _said) return;
        _said = note;
        _screen.Fit(_note, note, NoteSize, _room, false);
        int cut = -1;
        if (_note.fontSize < 0.92f * NoteSize * _screen.Skin.LetterSize)
            for (int at = note.IndexOf(Between, StringComparison.Ordinal); at >= 0; at = note.IndexOf(Between, at + 1, StringComparison.Ordinal))
                if (cut < 0 || Math.Abs(2 * at - note.Length) < Math.Abs(2 * cut - note.Length)) cut = at;
        if (cut >= 0) _screen.Fit(_note, note[..cut] + "\n" + note[(cut + Between.Length)..], NoteSize, _room, false);
        foreach (Image corner in _corners) corner.enabled = cut < 0;
        float high = cut >= 0 ? 32f : 17f;
        (_strip.sizeDelta, _strip.anchoredPosition) = (new Vector2(_strip.sizeDelta.x, high), new Vector2(_strip.anchoredPosition.x, high - _low));
        RectTransform words = _note.rectTransform;
        (words.sizeDelta, words.anchoredPosition) = (new Vector2(words.sizeDelta.x, high - 2f), new Vector2(words.anchoredPosition.x, high - 1f - _low));
    }

    public Texture? LastShown => _last.texture;

    /// <summary>The small picture of the last photo.</summary>
    public void Last(Texture? photo) { _last.texture = photo; _last.enabled = photo != null; PdaScreen.Touched = true; }

    /// <summary>The picture is black for a moment, as while a shutter is closed.</summary>
    public void Blink() => _dark = 0.09f;

    /// <param name="videos">The shutter takes videos.</param>
    /// <param name="filmed">How long the video is that is being taken, in seconds.</param>
    /// <param name="heats">The thermal picture is on. Null: this PDA has none.</param>
    public void Update(string zoom, string note, bool videos, float? filmed, bool? heats, float dt)
    {
        if (!IsOpen) return;
        if (_heat.gameObject.activeSelf != heats.HasValue) { _heat.gameObject.SetActive(heats.HasValue); PdaScreen.Touched = true; }
        if (_heats != (heats == true)) { _heats = heats == true; PaintHeat(); }
        if (_hot.gameObject.activeSelf != _heats) { _hot.gameObject.SetActive(_heats); PdaScreen.Touched = true; }
        if (_heats) PdaScreen.Set(_hotName, Name(Plugin.Settings.Heat.Value));
        PdaScreen.Set(_zoom, zoom);
        Say(note);
        if (_flash != null) PdaScreen.Set(_flash, Name(Plugin.Settings.Flash.Value));
        if (_kind != null) PdaScreen.Set(_kind, videos ? "Video" : "Photo");
        if (_films.gameObject.activeSelf != filmed.HasValue) { _films.gameObject.SetActive(filmed.HasValue); PdaScreen.Touched = true; }
        if (filmed is { } seconds && _second != (int)seconds) PdaScreen.Set(_time, $"{(int)seconds / 60}:{(int)seconds % 60:00} / {FilmMaker.Longest / 60}:00");
        _second = filmed is { } so ? (int)so : -1;
        if (_stop.gameObject.activeSelf != filmed.HasValue) _stop.gameObject.SetActive(filmed.HasValue);
        if (_steady != null) PdaScreen.Set(_steady, Name(Plugin.Settings.Steady.Value));
        if (_videos != videos) { _videos = videos; _photos.SetActive(!videos); _calm.SetActive(videos); Paint(); }
        bool dark = _dark > 0f;
        _dark -= dt;
        if (_blink.enabled != dark) { _blink.enabled = dark; PdaScreen.Touched = true; }
    }

    private int _second = -1; // the one that is written there

    /// <summary>Every frame of the pointer. The last one lies on top.</summary>
    public ScreenButton? ButtonAt(float x, float y)
    {
        for (int i = _buttons.Count - 1; i >= 0; i--) if (_buttons[i].Shown && _buttons[i].Contains(x, y)) return _buttons[i];
        return null;
    }
}
