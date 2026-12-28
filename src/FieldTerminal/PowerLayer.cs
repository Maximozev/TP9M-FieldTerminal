using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The battery sign in the top bar, and what lies over the whole screen while there is no page: darkness, the reason for
/// it, or the start-up screen. The start-up screen is made after the "Zone" one by JoelHauser (see LICENSE).
/// </summary>
internal sealed class PowerLayer
{
    public const float SignWidth = 52f;
    private const float FillWidth = 11.4f, LineWidth = 170f;
    private static readonly string[] Steps = ["Checking the memory", "Looking for satellites", "Reading the tasks", "Ready"];

    private readonly RectTransform _sign;
    private readonly Image _edge, _nub, _fill, _cover, _line;
    private readonly GameObject _why, _start;
    private readonly TextMeshProUGUI _percent, _reason, _name, _what, _step;
    private (bool, ScreenShows, PowerSource, int?, bool)? _shown;

    public PowerLayer(PdaScreen screen, Transform canvas, float width, float height, float bar)
    {
        float middle = bar / 2f;
        _sign = PdaScreen.Place(canvas, width - SignWidth, 0f, SignWidth, bar);
        _percent = screen.Text(_sign, 0f, 0f, 29f, bar, 11f, Palette.Text, TextAlignmentOptions.Right);
        _edge = PdaScreen.Box(_sign, 32f, middle - 4.5f, 14f, 9f, Palette.Text);
        _nub = PdaScreen.Box(_sign, 46f, middle - 2f, 1.8f, 4f, Palette.Text);
        PdaScreen.Box(_sign, 32.8f, middle - 3.7f, 12.4f, 7.4f, Palette.Panel);
        _fill = PdaScreen.Box(_sign, 33.3f, middle - 3.2f, FillWidth, 6.4f, Palette.Text);

        _cover = PdaScreen.Box(canvas, 0f, 0f, width, height, Color.black);
        RectTransform why = PdaScreen.Place(_cover.transform, 0f, 0f, width, height);
        _why = why.gameObject;
        float x = width / 2f, y = height / 2f;
        PdaScreen.Box(why, x - 31f, y - 32f, 58f, 28f, Palette.Rust);
        PdaScreen.Box(why, x - 28.5f, y - 29.5f, 53f, 23f, Color.black);
        PdaScreen.Box(why, x + 27f, y - 25f, 5f, 14f, Palette.Rust);
        PdaScreen.Box(why, x - 25.5f, y - 26.5f, 4f, 17f, Palette.Rust);
        _reason = screen.Text(why, 0f, y + 8f, width, 24f, 16f, Palette.Text, TextAlignmentOptions.Center);

        RectTransform start = PdaScreen.Box(_cover.transform, 0f, 0f, width, height, Palette.Ink).rectTransform;
        _start = start.gameObject;
        _name = screen.Text(start, 0f, y - 44f, width, 40f, 34f, Palette.Text, TextAlignmentOptions.Center, "TP-9M");
        _what = screen.Text(start, 0f, y - 6f, width, 18f, 13f, Palette.Ash, TextAlignmentOptions.Center, "Field Terminal");
        PdaScreen.Box(start, x - LineWidth / 2f, y + 30f, LineWidth, 2.4f, Palette.Line);
        _line = PdaScreen.Box(start, x - LineWidth / 2f, y + 30f, 0f, 2.4f, Palette.Brass);
        _step = screen.Text(start, 0f, y + 40f, width, 16f, 12f, Palette.Ash, TextAlignmentOptions.Center);
        Show(false, ScreenShows.Page, 0f, PowerSource.Charged, null, false);
    }

    /// <param name="needed">False: no sign, and the page is always there.</param>
    /// <param name="hidden">The sign blinks, and this is the moment without it.</param>
    /// <returns>True when the picture changed.</returns>
    public bool Show(bool needed, ScreenShows shows, float started, PowerSource source, int? percent, bool hidden)
    {
        if (!needed) (shows, source, percent, hidden) = (ScreenShows.Page, PowerSource.Charged, null, false);
        if (shows == ScreenShows.Starting) Start(started);
        if (_shown == (needed, shows, source, percent, hidden)) return shows == ScreenShows.Starting;
        _shown = (needed, shows, source, percent, hidden);

        _sign.gameObject.SetActive(needed && percent != null && !hidden);
        Color color = percent <= LowBattery.Nearly ? Palette.Rust : percent <= LowBattery.Low ? Palette.Brass : Palette.Text;
        _percent.color = _edge.color = _nub.color = _fill.color = color;
        PdaScreen.Set(_percent, $"{percent}%");
        _fill.rectTransform.sizeDelta = new Vector2(FillWidth * (percent ?? 0) / 100f, 6.4f);

        _cover.gameObject.SetActive(shows != ScreenShows.Page);
        _why.SetActive(shows == ScreenShows.WhyDark);
        _start.SetActive(shows == ScreenShows.Starting);
        PdaScreen.Set(_reason, source switch { PowerSource.None => "No battery", PowerSource.NotAccepted => "Battery not accepted", _ => "Battery empty" });
        return true;
    }

    private void Start(float part)
    {
        static float Between(float at, float from, float to) => Mathf.Clamp01((at - from) / (to - from));
        static void Fade(TextMeshProUGUI label, float seen) { Color c = label.color; c.a = seen; label.color = c; }

        Fade(_name, Between(part, 0f, 0.16f));
        Fade(_what, Between(part, 0.08f, 0.24f));
        float done = Mathf.SmoothStep(0f, 1f, Between(part, 0.10f, 0.94f));
        _line.rectTransform.sizeDelta = new Vector2(LineWidth * done, 2.4f);
        PdaScreen.Set(_step, part < 0.12f ? "" : Steps[Math.Min(Steps.Length - 1, (int)(Between(part, 0.12f, 0.95f) * Steps.Length))]);
    }
}
