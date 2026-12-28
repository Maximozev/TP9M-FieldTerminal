using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>What lies over the page while the PDA restarts: the old page closes to a line, and each interface starts in its own way.</summary>
internal sealed class BootView
{
    private const float W = PdaScreen.PageWidth, H = PdaScreen.PageHeight, Middle = H / 2f;

    private readonly RectTransform _root;
    private readonly Image _above, _below, _beam;
    private RectTransform? _page;
    private Action<float>? _load; // 0 to 1: draws how far it is

    public BootView(Transform canvas)
    {
        _root = PdaScreen.Place(canvas, 0f, 0f, W, H);
        _above = PdaScreen.Box(_root, 0f, 0f, W, 0f, Color.black);
        _below = PdaScreen.Box(_root, 0f, H, W, 0f, Color.black);
        _beam = PdaScreen.Box(_root, 0f, Middle, W, 1.6f, Color.white);
        _root.gameObject.SetActive(false);
    }

    public void Show(Reboot boot, PdaScreen screen)
    {
        if (_root.gameObject.activeSelf != boot.IsOn) _root.gameObject.SetActive(boot.IsOn);
        if (!boot.IsOn) { Clear(); return; }
        float part = boot.Part, ease = part * part * (3f - 2f * part), closed = 1f;
        _beam.enabled = false;
        switch (boot.Stage)
        {
            case BootStage.Closing:
                // First flat, then the bright line that is left draws together.
                closed = Mathf.Clamp01(ease / 0.7f);
                float wide = W * (1f - Mathf.Clamp01((ease - 0.7f) / 0.3f));
                _beam.enabled = part > 0.35f && wide > 1f;
                _beam.rectTransform.sizeDelta = new Vector2(wide, 1.6f);
                _beam.rectTransform.anchoredPosition = new Vector2((W - wide) / 2f, -(Middle - 0.8f));
                break;
            case BootStage.Loading:
                if (_page == null) Make(screen);
                closed = 0f;
                _load!(part);
                break;
            case BootStage.Opening:
                closed = 0f;
                if (_page != null) Open(screen.Skin.Kind, ease);
                break;
        }
        float high = Middle * closed;
        _above.rectTransform.sizeDelta = new Vector2(W, high);
        _below.rectTransform.sizeDelta = new Vector2(W, high);
        _below.rectTransform.anchoredPosition = new Vector2(0f, -(H - high));
    }

    /// <summary>The boot screen gives the page free: each to its own side.</summary>
    private void Open(PdaInterface kind, float ease)
    {
        switch (kind)
        {
            case PdaInterface.Handheld: _page!.gameObject.SetActive(ease < 0.5f); break;                 // is simply gone
            case PdaInterface.Field: _page!.sizeDelta = new Vector2(W, H * (1f - ease)); break;          // rolls up
            default: _page!.sizeDelta = new Vector2(W * (1f - ease), H); break;
        }
    }

    private void Clear()
    {
        if (_page == null) return;
        _page.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(_page.gameObject);
        (_page, _load) = (null, null);
    }

    private void Make(PdaScreen screen)
    {
        Clear();
        _page = PdaScreen.Box(_root, 0f, 0f, W, H, screen.Skin.IsHandheld ? Palette.Panel : Palette.Ink).rectTransform;
        _page.gameObject.AddComponent<RectMask2D>();
        _load = screen.Skin.Kind switch { PdaInterface.Handheld => Handheld(screen), PdaInterface.Field => Field(screen), _ => Zone(screen) };
    }

    private static float Between(float part, float from, float to) => Mathf.Clamp01((part - from) / (to - from));

    /// <summary>A name on worn glass, and a line that fills.</summary>
    private Action<float> Zone(PdaScreen screen)
    {
        TextMeshProUGUI name = screen.Text(_page!, 0f, Middle - 44f, W, 40f, 34f, Palette.Text, TextAlignmentOptions.Center, "TP-9M"),
            what = screen.Text(_page!, 0f, Middle - 6f, W, 18f, 13f, Palette.Ash, TextAlignmentOptions.Center, "Field Terminal"), step = screen.Text(_page!, 0f, Middle + 40f, W, 16f, 12f, Palette.Ash, TextAlignmentOptions.Center);
        const float wide = 170f;
        PdaScreen.Box(_page!, (W - wide) / 2f, Middle + 30f, wide, 2.4f, Palette.Line);
        Image fill = PdaScreen.Box(_page!, (W - wide) / 2f, Middle + 30f, 0f, 2.4f, Palette.Accent);
        string[] steps = ["Checking the memory", "Looking for satellites", "Reading the tasks", "Ready"];
        return part =>
        {
            name.alpha = Between(part, 0f, 0.16f);
            what.alpha = Between(part, 0.08f, 0.24f);
            float done = Between(part, 0.15f, 0.9f);
            // It loads in jerks, as such things do.
            done = Mathf.Lerp(done, Mathf.Floor(done * 6f) / 6f, 0.6f);
            fill.rectTransform.sizeDelta = new Vector2(wide * done, 2.4f);
            PdaScreen.Set(step, part < 0.12f ? "" : steps[Math.Min(steps.Length - 1, (int)(Between(part, 0.12f, 0.95f) * steps.Length))]);
        };
    }

    /// <summary>A grey box with blocks that run through it.</summary>
    private Action<float> Handheld(PdaScreen screen)
    {
        const float wide = 232f, high = 122f, blocks = 14f;
        float left = (W - wide) / 2f, top = Middle - high / 2f - 6f;
        Image box = PdaScreen.Box(_page!, left, top, wide, high, Palette.Raised);
        screen.Skin.Edge(box);
        PdaScreen.Box(box.transform, 3f, 3f, wide - 6f, 17f, Palette.Accent);
        screen.Text(box.transform, 9f, 3f, wide - 18f, 17f, 13f, Palette.Ink, TextAlignmentOptions.Left, "Starting");
        // The PDA itself, small.
        Image small = PdaScreen.Box(box.transform, 18f, 35f, 46f, 31f, Palette.Case);
        screen.Skin.Edge(small);
        screen.Skin.Edge(PdaScreen.Box(small.transform, 7f, 5f, 28f, 21f, Palette.Accent), true);
        PdaScreen.Box(small.transform, 38f, 11f, 4.5f, 4.5f, Palette.Ink);
        screen.Text(box.transform, 78f, 31f, wide - 84f, 21f, 18f, Palette.Text, TextAlignmentOptions.Left, "TP-9M Handheld");
        TextMeshProUGUI step = screen.Text(box.transform, 78f, 52f, wide - 84f, 16f, 12.5f, Palette.Ash, TextAlignmentOptions.Left);
        Image bar = PdaScreen.Box(box.transform, 16f, 86f, wide - 32f, 18f, Palette.Ink);
        screen.Skin.Edge(bar, true);
        float each = (wide - 32f - 5f) / blocks;
        Image[] full = [.. Enumerable.Range(0, (int)blocks).Select(i => PdaScreen.Box(bar.transform, 3f + i * each, 3f, each - 1.8f, 12f, Palette.Accent))];
        string[] steps = ["Loading the map", "Loading your tasks", "Loading your settings"];
        return part =>
        {
            float done = Between(part, 0.06f, 0.92f);
            int count = (int)(done * blocks + 0.01f);
            for (int i = 0; i < full.Length; i++) full[i].enabled = i < count;
            PdaScreen.Set(step, steps[Math.Min(steps.Length - 1, (int)(done * steps.Length))]);
        };
    }

    /// <summary>A cross that finds its middle, and a list of what answers.</summary>
    private Action<float> Field(PdaScreen screen)
    {
        const float x = 128f, far = 74f;
        Image across = PdaScreen.Box(_page!, x, Middle, 0f, 1f, Palette.Edge), down = PdaScreen.Box(_page!, x, Middle, 1f, 0f, Palette.Edge);
        RectTransform[] corners = [.. Enumerable.Range(0, 4).Select(i =>
        {
            RectTransform corner = PdaScreen.Place(_page!, 0f, 0f, 16f, 16f);
            PdaScreen.Box(corner, 0f, i < 2 ? 0f : 14f, 16f, 2f, Palette.Accent);
            PdaScreen.Box(corner, i % 2 == 0 ? 0f : 14f, 0f, 2f, 16f, Palette.Accent);
            return corner;
        })];
        const float list = 236f;
        screen.Text(_page!, list, Middle - 70f, 190f, 26f, 23f, Palette.Text, TextAlignmentOptions.Left, "TP-9M");
        string[] parts = ["Receiver", "Map", "Tasks", "Diary", "Display"];
        (TextMeshProUGUI Name, TextMeshProUGUI Is)[] rows = [.. parts.Select((p, i) => (screen.Text(_page!, list, Middle - 36f + i * 18f, 110f, 17f, 13.5f, Palette.Ash, TextAlignmentOptions.Left, p),
            screen.Text(_page!, list + 90f, Middle - 36f + i * 18f, 70f, 17f, 13.5f, Palette.Green, TextAlignmentOptions.Right)))];
        Image line = PdaScreen.Box(_page!, 0f, H - 5f, 0f, 5f, Palette.Accent);
        return part =>
        {
            float open = 1f - Mathf.Pow(1f - Between(part, 0f, 0.3f), 3f), size = Mathf.Lerp(far + 26f, 34f, 1f - Mathf.Pow(1f - Between(part, 0.25f, 0.7f), 3f));
            across.rectTransform.sizeDelta = new Vector2(2f * far * open, 1f);
            across.rectTransform.anchoredPosition = new Vector2(x - far * open, -Middle);
            down.rectTransform.sizeDelta = new Vector2(1f, 2f * far * open);
            down.rectTransform.anchoredPosition = new Vector2(x, -(Middle - far * open));
            for (int i = 0; i < 4; i++)
            {
                corners[i].gameObject.SetActive(part > 0.12f);
                corners[i].anchoredPosition = new Vector2(x + (i % 2 == 0 ? -size : size - 16f), -(Middle + (i < 2 ? -size : size - 16f)));
            }
            for (int i = 0; i < rows.Length; i++)
            {
                float at = Between(part, 0.12f + i * 0.13f, 0.24f + i * 0.13f);
                rows[i].Name.enabled = at > 0f;
                PdaScreen.Set(rows[i].Is, at >= 1f ? "Ready" : at > 0f ? "..." : "");
            }
            line.rectTransform.sizeDelta = new Vector2(W * Between(part, 0.05f, 0.92f), 5f);
        };
    }
}
