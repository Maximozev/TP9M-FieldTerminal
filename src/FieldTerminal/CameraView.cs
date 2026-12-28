using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The viewfinder: it covers the whole page with what the lens on the back sees. On the right it says what the keys do. It is dark in every theme, so that
/// the picture looks the same on all of them. After JoelHauser's.
/// </summary>
internal sealed class CameraView
{
    private const float Bar = 58f, Edge = 4f, Shape = 4f / 3f; // the picture is that much wider than high, as the photos are
    private static readonly Color Ground = new(0.022f, 0.024f, 0.026f), Key = new(0.105f, 0.112f, 0.118f), Sign = new(0.863f, 0.869f, 0.853f), Quiet = new(0.541f, 0.557f, 0.561f), Red = new(0.72f, 0.13f, 0.10f), Strip = new(0f, 0f, 0f, 0.45f);

    private readonly RectTransform _root, _films; // the red sign and the time, while a video is taken
    private readonly RawImage _picture, _last;
    private readonly Image _blink, _shutter;
    private readonly TextMeshProUGUI _zoom, _note, _time, _flash, _kind, _flashKey, _kindKey, _shutterKey, _closeKey, _lastName, _steady;
    private float _dark;

    public bool IsOpen { get; private set; }
    public Transform Root => _root;
    public Texture? LastShown => _last.texture;

    public CameraView(PdaScreen screen, Transform canvas, float wide, float high)
    {
        _root = PdaScreen.Place(canvas, 0f, 0f, wide, high);
        PdaScreen.Box(_root, 0f, 0f, wide, high, Ground);
        // As large as fits beside the bar, in the middle of what is left.
        float room = wide - Bar - 2f * Edge, height = Mathf.Min(high - 2f * Edge, room / Shape), across = height * Shape, x = Edge + (room - across) / 2f, y = (high - height) / 2f;
        _picture = Picture(x, y, across, height);
        foreach (bool right in new[] { false, true })
        foreach (bool low in new[] { false, true })
        {
            float cx = right ? x + across - 12f : x + 12f, cy = low ? y + height - 22f : y + 12f;
            PdaScreen.Box(_root, right ? cx - 14f : cx, low ? cy - 1f : cy, 14f, 1f, Sign);
            PdaScreen.Box(_root, right ? cx - 1f : cx, low ? cy - 14f : cy, 1f, 14f, Sign);
        }
        float mx = x + across / 2f, my = y + height / 2f;
        PdaScreen.Box(_root, mx - 5f, my - 0.4f, 10f, 0.8f, Sign);
        PdaScreen.Box(_root, mx - 0.4f, my - 5f, 0.8f, 10f, Sign);
        _blink = PdaScreen.Box(_root, x, y, across, height, Color.black);
        _blink.enabled = false;
        // On a dark strip, or it could not be read in front of snow.
        PdaScreen.Box(_root, x, y + height - 17f, across, 17f, Strip);
        _note = screen.Text(_root, x + 8f, y + height - 16f, across - 60f, 15f, 11.5f, Sign, TextAlignmentOptions.Left);
        _note.overflowMode = TextOverflowModes.Ellipsis;
        _zoom = screen.Text(_root, x + across - 52f, y + height - 16f, 44f, 15f, 11.5f, Sign, TextAlignmentOptions.Right);
        _films = PdaScreen.Place(_root, x + 20f, y + 18f, 88f, 17f);
        PdaScreen.Box(_films, 0f, 0f, 88f, 17f, Strip);
        PdaScreen.Box(_films, 6f, 5f, 7f, 7f, Red);
        _time = screen.Text(_films, 18f, 1f, 68f, 15f, 11.5f, Sign, TextAlignmentOptions.Left);
        _films.gameObject.SetActive(false);

        const float key = Bar - Edge;
        float left = wide - Bar;
        TextMeshProUGUI Line(float top, float tall, float size, Color color, string text = "") => screen.Text(_root, left, top, key, tall, size, color, TextAlignmentOptions.Center, text);
        // Each block: what it is, what it is set to, and the key for it.
        (TextMeshProUGUI, TextMeshProUGUI) Block(float top, string name)
        {
            PdaScreen.Box(_root, left, top, key, 50f, Key);
            Line(top + 3f, 12f, 9.5f, Quiet, name);
            return (Line(top + 15f, 17f, 13f, Sign), Line(top + 34f, 12f, 9.5f, Quiet));
        }
        (_kind, _kindKey) = Block(Edge, "Takes");
        (_flash, _flashKey) = Block(Edge + 54f, "Flash");
        PdaScreen.Box(_root, left, Edge + 108f, key, 56f, Key);
        PdaScreen.Box(_root, left + key / 2f - 13f, Edge + 113f, 26f, 26f, Sign);
        PdaScreen.Box(_root, left + key / 2f - 11.5f, Edge + 114.5f, 23f, 23f, Key);
        _shutter = PdaScreen.Box(_root, left + key / 2f - 9.5f, Edge + 116.5f, 19f, 19f, Sign);
        _shutterKey = Line(Edge + 144f, 12f, 9.5f, Quiet);
        _lastName = Line(Edge + 170f, 12f, 9.5f, Quiet);
        _last = Picture(left, Edge + 183f, key, key / Shape);
        _steady = Line(Edge + 183f, 17f, 13f, Sign);
        _closeKey = Line(high - Edge - 28f, 26f, 9.5f, Quiet);
        _root.gameObject.SetActive(false);
    }

    private RawImage Picture(float x, float y, float wide, float high)
    {
        var image = PdaScreen.Place(_root, x, y, wide, high).gameObject.AddComponent<RawImage>();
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
    }

    /// <summary>The small picture of the last photo.</summary>
    public void Last(Texture? photo) => _last.texture = photo;

    /// <summary>The picture is black for a moment, as while a shutter is closed.</summary>
    public void Blink() => _dark = 0.09f;

    /// <param name="videos">The shutter takes videos.</param>
    /// <param name="filmed">How long the video is that is being taken, in seconds.</param>
    public void Update(string zoom, string note, bool videos, float? filmed, float dt)
    {
        if (!IsOpen) return;
        Settings keys = Plugin.Settings;
        PdaScreen.Set(_zoom, zoom);
        PdaScreen.Set(_note, note);
        PdaScreen.Set(_kind, videos ? "Video" : "Photo");
        PdaScreen.Set(_kindKey, ScreenFoot.Name(keys.Right.Value));
        PdaScreen.Set(_flash, keys.Flash.Value switch { PdaFlash.On => "On", PdaFlash.Automatic => "Auto", _ => "Off" });
        PdaScreen.Set(_flashKey, ScreenFoot.Name(keys.Left.Value));
        PdaScreen.Set(_shutterKey, "Left click");
        PdaScreen.Set(_closeKey, $"{ScreenFoot.Name(keys.CameraKey.Value)}\nClose");
        PdaScreen.Set(_lastName, videos ? "Stabilizer" : _last.texture != null ? "Last" : "");
        PdaScreen.Set(_steady, videos ? keys.Steady.Value.ToString() : "");
        _last.enabled = !videos && _last.texture != null;
        _shutter.color = videos || filmed != null ? Red : Sign;
        if (_films.gameObject.activeSelf != filmed.HasValue) _films.gameObject.SetActive(filmed.HasValue);
        if (filmed is { } seconds) PdaScreen.Set(_time, $"{(int)seconds / 60}:{(int)seconds % 60:00} / {FilmMaker.Longest / 60}:00");
        _dark -= dt;
        _blink.enabled = _dark > 0f;
    }
}
