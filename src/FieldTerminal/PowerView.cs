using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// Lies over the whole page: black while the PDA is off. The page is behind it all the time, so it is ready at once. On the black it
/// says what is wrong with the battery.
/// </summary>
internal sealed class PowerView
{
    /// <summary>A clear red in every theme: some have a rust one, which on black is hardly a warning.</summary>
    private static readonly Color Alarm = new(0.95f, 0.16f, 0.12f);

    private readonly Image _cover;
    private float _dark = -1f;
    private readonly PdaScreen _screen;
    private readonly float _width, _height;
    private GameObject? _why, _sign;
    private float _since, _ends = -1f;
    private readonly List<(Graphic Part, Color Colour)> _parts = [];
    private const float FadeSeconds = 0.35f;
    private string _reason = "";

    public PowerView(PdaScreen screen, Transform canvas, float width, float height)
    {
        (_screen, _width, _height) = (screen, width, height);
        _cover = PdaScreen.Box(canvas, 0f, 0f, width, height, Color.black);
        Show(ScreenState.Dark, 0f);
    }

    /// <summary>Nothing of the page is to be seen.</summary>
    public bool IsDark => _dark >= 1f;
    /// <summary>How much of the page is to be seen, 0 to 1.</summary>
    public float Lit => 1f - Mathf.Clamp01(_dark);

    /// <summary>Returns true while something changes.</summary>
    public bool Show(ScreenState state, float progress)
    {
        float dark = state switch
        {
            ScreenState.On => 0f, ScreenState.Starting => 1f - Mathf.SmoothStep(0f, 1f, progress), ScreenState.Stopping => Mathf.SmoothStep(0f, 1f, progress), _ => 1f,
        };
        if (Mathf.Approximately(dark, _dark)) return false;
        _dark = dark;
        _cover.enabled = dark > 0f;
        _cover.color = new Color(0f, 0f, 0f, dark);
        return true;
    }

    /// <summary>What is wrong, on the dark screen. Empty: nothing is said. Returns true when that changed.</summary>
    /// <param name="help">What the player can do about it.</param>
    /// <param name="inside">There is a battery in it, so the sign is not quite empty.</param>
    public bool Say(string reason, string help, bool inside)
    {
        if (reason == _reason) return false;
        _reason = reason;
        // What was said fades, it is not cut off in the middle of a blink. On a lit screen there is no time for that.
        if (reason.Length == 0 && IsDark && _why != null) { _ends = Time.time; return true; }
        Clear();
        if (reason.Length == 0) return true;
        // Made anew each time: it is rare, and so it always has the colours and letters of the page.
        RectTransform why = PdaScreen.Place(_cover.transform, 0f, 0f, _width, _height);
        _why = why.gameObject;
        float x = _width / 2f, y = _height / 2f - 8f;
        // The sign beside the clock, larger. The knob is not counted for its middle.
        RectTransform sign = PdaScreen.Place(why, 0f, 0f, _width, _height);
        _sign = sign.gameObject;
        if (PdaScreen.Picture(sign, PdaScreen.BatteryLarge, x - 22f, y - 28f, 48.4f, 24f, Alarm) is { } frame) _parts.Add((frame, Alarm));
        if (inside) _parts.Add((PdaScreen.Box(sign, x - 18.4f, y - 22.4f, 3f, 12.8f, Alarm), Alarm));
        _parts.Add((_screen.Text(why, 0f, y + 8f, _width, 24f, 16f, Palette.Text, TextAlignmentOptions.Center, reason), Palette.Text));
        _parts.Add((_screen.Text(why, 0f, y + 32f, _width, 18f, 12f, Palette.Ash, TextAlignmentOptions.Center, help), Palette.Ash));
        return true;
    }

    private void Clear()
    {
        if (_why != null) { _why.SetActive(false); UnityEngine.Object.Destroy(_why); }
        _parts.Clear();
        (_why, _sign, _since, _ends) = (null, null, Time.time, -1f);
    }

    /// <summary>The battery blinks as long as it is there, longer on than off, so that hardly a look misses it. What is written stays. Returns true when it changes.</summary>
    public bool Blink()
    {
        if (_sign == null) return false;
        if (_ends >= 0f)
        {
            float seen = 1f - (Time.time - _ends) / FadeSeconds;
            if (seen <= 0f || !IsDark) Clear();
            else foreach ((Graphic part, Color colour) in _parts) part.color = colour with { a = seen };
            return true;
        }
        bool shown = (Time.time - _since) % 0.9f < 0.6f;
        if (_sign.activeSelf == shown) return false;
        _sign.SetActive(shown);
        return true;
    }
}
