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
    private void Open(PdaStyle kind, float ease)
    {
        switch (kind)
        {
            case PdaStyle.Handheld: _page!.gameObject.SetActive(ease < 0.5f); break;                 // is simply gone
            case PdaStyle.Field: _page!.sizeDelta = new Vector2(W, H * (1f - ease)); break;          // rolls up
            case PdaStyle.Console: _page!.gameObject.SetActive(false); break;
            case PdaStyle.Slate: _page!.anchoredPosition = new Vector2(0f, H * ease); break;             // slides up, like a sheet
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
        _load = screen.Skin.Kind switch { PdaStyle.Handheld => Handheld(screen), PdaStyle.Field => Field(screen), PdaStyle.Command => Command(screen), PdaStyle.Slate => Slate(screen), PdaStyle.Console => Console(screen), _ => Zone(screen) };
        if (screen.Version is { Length: > 0 } version) screen.Text(_page, 0f, H - 26f, W, 16f, 12f, Palette.Ash, TextAlignmentOptions.Center, version);
    }

    private static float Between(float part, float from, float to) => Mathf.Clamp01((part - from) / (to - from));

    /// <summary>A name on worn glass, and a line that fills.</summary>
    private Action<float> Zone(PdaScreen screen)
    {
        TextMeshProUGUI name = screen.Text(_page!, 0f, Middle - 44f, W, 40f, 34f, Palette.Text, TextAlignmentOptions.Center, "PDA-7M"),
            what = screen.Text(_page!, 0f, Middle - 6f, W, 18f, 13f, Palette.Ash, TextAlignmentOptions.Center, "Field Terminal"), step = screen.Text(_page!, 0f, Middle + 40f, W, 16f, 12f, Palette.Ash, TextAlignmentOptions.Center);
        const float wide = 170f;
        PdaScreen.Box(_page!, (W - wide) / 2f, Middle + 30f, wide, 2.4f, Palette.Line);
        Image fill = PdaScreen.Box(_page!, (W - wide) / 2f, Middle + 30f, 0f, 2.4f, Palette.Accent);
        string[] steps = ["Checking the memory", "Looking for satellites", "Reading the tasks", "Ready"];
        return part =>
        {
            name.alpha = Between(part, 0f, 0.16f);
            what.alpha = Between(part, 0.08f, 0.24f);
            fill.rectTransform.sizeDelta = new Vector2(wide * Reboot.Bar(part), 2.4f);
            PdaScreen.Set(step, part < 0.12f ? "" : steps[Math.Min(steps.Length - 1, (int)(Between(part, 0.12f, 0.95f) * steps.Length))]);
        };
    }

    /// <summary>The lines of a map sheet are drawn, then its title block is filled in.</summary>
    private Action<float> Command(PdaScreen screen)
    {
        const float cell = 36f;
        var across = new List<Image>();
        var down = new List<Image>();
        for (float y = cell / 2f; y < H; y += cell) across.Add(PdaScreen.Box(_page!, 0f, y, 0f, 0.8f, Palette.Line));
        for (float x = cell / 2f; x < W; x += cell) down.Add(PdaScreen.Box(_page!, x, 0f, 0.8f, 0f, Palette.Line));
        const float wide = 236f, high = 104f, left = (W - wide) / 2f, top = Middle - high / 2f;
        Image block = PdaScreen.Box(_page!, left, top, wide, high, Palette.Case);
        Skin.Lines(block.transform, Palette.Edge, Palette.Edge, 1f);
        PdaScreen.Box(block.transform, 0f, 38f, wide, 1f, Palette.Edge);
        PdaScreen.Box(block.transform, 0f, 72f, wide, 1f, Palette.Edge);
        screen.Text(block.transform, 12f, 3f, 150f, 33f, 25f, Palette.Text, TextAlignmentOptions.Left, "PDA-7M v2");
        screen.Text(block.transform, wide - 92f, 3f, 80f, 33f, 13f, Palette.Accent, TextAlignmentOptions.Right, "Command");
        TextMeshProUGUI step = screen.Text(block.transform, 12f, 39f, wide - 24f, 32f, 13f, Palette.Soft, TextAlignmentOptions.Left);
        PdaScreen.Box(block.transform, 12f, 84f, wide - 24f, 8f, Palette.Line);
        Image fill = PdaScreen.Box(block.transform, 12f, 84f, 0f, 8f, Palette.Accent);
        string[] steps = ["Drawing the map sheet", "Finding the position", "Marking the tasks", "Ready"];
        return part =>
        {
            for (int i = 0; i < across.Count; i++) across[i].rectTransform.sizeDelta = new Vector2(W * Between(part, i * 0.02f, 0.2f + i * 0.02f), 0.8f);
            for (int i = 0; i < down.Count; i++) down[i].rectTransform.sizeDelta = new Vector2(0.8f, H * Between(part, 0.05f + i * 0.015f, 0.22f + i * 0.015f));
            block.gameObject.SetActive(part > 0.2f);
            fill.rectTransform.sizeDelta = new Vector2((wide - 24f) * Reboot.Bar(part), 8f);
            PdaScreen.Set(step, steps[Math.Min(steps.Length - 1, (int)(Between(part, 0.2f, 0.95f) * steps.Length))]);
        };
    }

    /// <summary>Four tiles that appear one after the other, and dots that run below them.</summary>
    private Action<float> Slate(PdaScreen screen)
    {
        const float tile = 25f, gap = 5f, side = 2f * tile + gap;
        float left = (W - side) / 2f, top = Middle - 62f;
        Color[] colours = [Palette.Accent, Palette.Edge, Palette.Edge, Palette.Accent];
        Image[] tiles = [.. Enumerable.Range(0, 4).Select(i => PdaScreen.Box(_page!, left + i % 2 * (tile + gap), top + i / 2 * (tile + gap), tile, tile, colours[i]))];
        foreach (Image one in tiles) screen.Skin.Round(one);
        TextMeshProUGUI name = screen.Text(_page!, 0f, Middle + 8f, W, 30f, 24f, Palette.Text, TextAlignmentOptions.Center, "PDA-7M v2");
        const int dots = 5;
        Image[] dot = [.. Enumerable.Range(0, dots).Select(i => PdaScreen.Box(_page!, W / 2f + (i - (dots - 1) / 2f) * 14f - 3f, Middle + 56f, 6f, 6f, Palette.Accent))];
        foreach (Image one in dot) screen.Skin.Round(one, null, 3f);
        return part =>
        {
            for (int i = 0; i < 4; i++)
            {
                float open = Between(part, i * 0.07f, 0.16f + i * 0.07f), size = tile * open * (2f - open);
                tiles[i].rectTransform.sizeDelta = new Vector2(size, size);
                tiles[i].rectTransform.anchoredPosition = new Vector2(left + i % 2 * (tile + gap) + (tile - size) / 2f, -(top + i / 2 * (tile + gap) + (tile - size) / 2f));
                Skin.Show(tiles[i], size > 10f);
            }
            name.alpha = Between(part, 0.28f, 0.45f);
            for (int i = 0; i < dots; i++)
            {
                Skin.Show(dot[i], part > 0.35f);
                dot[i].color = Reboot.Bar(part) * dots > i ? Palette.Accent : Palette.Line;
            }
        };
    }

    /// <summary>What a computer says while it starts, line after line.</summary>
    private Action<float> Console(PdaScreen screen)
    {
        (string What, string Is)[] lines = [("PDA-7M v2 console", ""), ("memory", "ok"), ("battery", "ok"), ("display", "ok"), ("receiver", "ok"), ("map", "loaded"), ("tasks", "loaded"), ("diary", "loaded"), ("start pages", "")];
        const float row = 17f, left = 16f;
        (TextMeshProUGUI What, TextMeshProUGUI Is)[] rows = [.. lines.Select((line, i) => (screen.Text(_page!, left, 18f + i * row, 200f, row, 13f, i == 0 ? Palette.Accent : Palette.Text, TextAlignmentOptions.Left, line.What),
            screen.Text(_page!, left + 150f, 18f + i * row, 100f, row, 13f, Palette.Green, TextAlignmentOptions.Left, line.Is)))];
        Image cursor = PdaScreen.Box(_page!, left, 0f, 7f, 12f, Palette.Accent);
        return part =>
        {
            float at = Between(part, 0.04f, 0.92f) * rows.Length;
            int last = Math.Min(rows.Length - 1, (int)at);
            for (int i = 0; i < rows.Length; i++) (rows[i].What.enabled, rows[i].Is.enabled) = (at > 0f && i <= last, i < last || at - i > 0.6f);
            cursor.rectTransform.anchoredPosition = new Vector2(left, -(18f + (last + 1) * row + 2.5f));
            cursor.enabled = part * 16f % 2f < 1.2f;
        };
    }

    /// <summary>A grey box with a row of blocks that fills from one block into the next.</summary>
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
        screen.Text(box.transform, 78f, 31f, wide - 84f, 21f, 18f, Palette.Text, TextAlignmentOptions.Left, "PDA-7M Handheld");
        TextMeshProUGUI step = screen.Text(box.transform, 78f, 52f, wide - 84f, 16f, 12.5f, Palette.Ash, TextAlignmentOptions.Left);
        Image bar = PdaScreen.Box(box.transform, 16f, 86f, wide - 32f, 18f, Palette.Ink);
        screen.Skin.Edge(bar, true);
        float each = (wide - 32f - 5f) / blocks;
        Image[] full = [.. Enumerable.Range(0, (int)blocks).Select(i => PdaScreen.Box(bar.transform, 3f + i * each, 3f, each - 1.8f, 12f, Palette.Accent))];
        string[] steps = ["Loading the map", "Loading your tasks", "Loading your settings"];
        return part =>
        {
            float done = Reboot.Bar(part);
            for (int i = 0; i < full.Length; i++) full[i].rectTransform.sizeDelta = new Vector2((each - 1.8f) * Mathf.Clamp01(done * blocks - i), 12f);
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
        screen.Text(_page!, list, Middle - 70f, 190f, 26f, 23f, Palette.Text, TextAlignmentOptions.Left, "PDA-7M");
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
            line.rectTransform.sizeDelta = new Vector2(W * Reboot.Bar(part), 5f);
        };
    }
}
