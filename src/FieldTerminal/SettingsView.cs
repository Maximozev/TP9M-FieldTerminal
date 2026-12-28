using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The settings page: one line for each setting. The select key begins to change one, then left and right do.</summary>
internal sealed class SettingsView
{
    private const float Side = 8f, Top = 6f, RowHeight = 22f, Gap = 2f, Header = 20f, Pad = 9f;
    private const float ValueWidth = 78f, Arrow = 13f, BarWidth = 90f, SwitchWidth = 24f, Swatch = 10f;
    private const int MostColours = 4;

    private sealed record Row(PdaOption Option, float Top, Image Back, TextMeshProUGUI Name, TextMeshProUGUI Value, TextMeshProUGUI Less, TextMeshProUGUI More,
        Image Track, Image Fill, Image Knob, Image[] Edges, Image[] Colours);

    private readonly List<Row> _rows = [];
    private readonly OptionCursor _cursor;
    private readonly PageScroll _scroll;
    private readonly float _wide;
    private string _shown = "-";

    public bool IsChanging => _cursor.IsChanging;
    public bool IsSwitch => _cursor.Picked.IsOn() != null;

    public SettingsView(PdaScreen screen, Transform panel, float width, float height)
    {
        IReadOnlyList<PdaOption> options = Plugin.Settings.Page();
        _cursor = new OptionCursor(options);
        _wide = width - 2f * Side;
        RectTransform content = PdaScreen.Place(panel, Side, 0f, _wide, height);
        float top = Top;
        string section = "";
        foreach (PdaOption option in options)
        {
            if (option.Section != section)
            {
                section = option.Section;
                TextMeshProUGUI title = screen.Text(content, 1f, top, 100f, Header - 3f, 12f, Palette.Brass, TextAlignmentOptions.Left, section);
                float x = title.GetPreferredValues(section).x + 9f;
                PdaScreen.Box(content, x, top + 8f, _wide - x, 0.8f, Palette.Line);
                top += Header;
            }
            Image back = PdaScreen.Box(content, 0f, top, _wide, RowHeight, Palette.Raised);
            Transform root = back.transform;
            float right = _wide - Pad, middle = RowHeight / 2f;
            var edges = new Image[MostColours];
            var colours = new Image[MostColours];
            for (int i = 0; i < MostColours; i++)
            {
                float x = right - ValueWidth - 2f * Arrow - 8f - (MostColours - i) * (Swatch + 2f);
                edges[i] = PdaScreen.Box(root, x, middle - Swatch / 2f, Swatch, Swatch, Palette.Edge);
                colours[i] = PdaScreen.Box(root, x + 0.8f, middle - Swatch / 2f + 0.8f, Swatch - 1.6f, Swatch - 1.6f, Palette.Ink);
            }
            bool number = option.Part() != null;
            float track = number ? right - Arrow - BarWidth : right - SwitchWidth, thick = number ? 3f : 11f;
            _rows.Add(new Row(option, top, back,
                screen.Text(root, Pad, 0f, 190f, RowHeight, 13.5f, Palette.Text, TextAlignmentOptions.Left, option.Name),
                screen.Text(root, 0f, 0f, ValueWidth, RowHeight, 13f, Palette.Text, TextAlignmentOptions.Center),
                screen.Text(root, 0f, 0f, Arrow, RowHeight, 13f, Palette.Ink, TextAlignmentOptions.Center, "<"),
                screen.Text(root, right - Arrow, 0f, Arrow, RowHeight, 13f, Palette.Ink, TextAlignmentOptions.Center, ">"),
                PdaScreen.Box(root, track, middle - thick / 2f, number ? BarWidth : SwitchWidth, thick, Palette.Line),
                PdaScreen.Box(root, track, middle - thick / 2f, 0f, thick, Palette.Brass),
                PdaScreen.Box(root, track, middle - (number ? 5f : 3.8f), number ? 3f : 9f, number ? 10f : 7.6f, Palette.Text), edges, colours));
            top += RowHeight + Gap;
        }
        _scroll = new PageScroll(panel, content, width, height);
        _scroll.SetHeight(top + 4f);
    }

    public bool Move(int direction)
    {
        bool moved = _cursor.Move(direction);
        // The heading above the first line of a part comes into view with it.
        Row row = _rows[_cursor.Index];
        bool first = _cursor.Index == 0 || _rows[_cursor.Index - 1].Option.Section != row.Option.Section;
        float above = first ? Header + Top : Gap;
        _scroll.Reveal(row.Top - above, RowHeight + above + Gap);
        return moved;
    }

    /// <summary>A click there on the page: a switch turns over, a number goes to that place on its bar, anything else to its next choice. False: nothing there.</summary>
    public bool Click(float x, float y)
    {
        x -= Side;
        y += _scroll.Now;
        int index = _rows.FindIndex(r => y >= r.Top && y < r.Top + RowHeight);
        if (index < 0 || x < 0f || x > _wide) return false;
        _cursor.Leave();
        _cursor.Pick(index);
        PdaOption option = _rows[index].Option;
        if (option.Part() == null) return option.Step(1);
        float left = _wide - Pad - Arrow - BarWidth;
        if (x > left - 6f) option.To((x - left) / BarWidth);
        return true;
    }

    /// <summary>With the pointer the wheel moves the page, and not the picked line.</summary>
    public bool Scroll(float notches) => _scroll.By(notches);

    public void Press() => _cursor.Press();
    public bool Change(int direction) => _cursor.Change(direction);
    public void Leave() => _cursor.Leave();

    /// <summary>The colours of the page were changed.</summary>
    public void Forget() => _shown = "-";

    /// <summary>Every frame while the page is shown. Returns true when something on it moved or changed.</summary>
    public bool Update(float deltaTime)
    {
        bool moving = _scroll.Update(deltaTime);
        // Any of them can also be changed in the F12 menu.
        string state = $"{_cursor.Index}|{_cursor.IsChanging}|" + string.Join('|', _rows.Select(r => r.Option.Value()));
        if (state == _shown) return moving;
        _shown = state;
        for (int i = 0; i < _rows.Count; i++) Fill(_rows[i], i == _cursor.Index);
        return true;
    }

    private void Fill(Row row, bool picked)
    {
        PdaOption option = row.Option;
        float? part = option.Part();
        bool? on = option.IsOn();
        bool changing = picked && _cursor.IsChanging;
        float right = _wide - Pad;
        row.Back.color = picked ? Palette.Bone : Palette.Raised;
        row.Name.color = picked ? Palette.Ink : Palette.Text;
        row.Value.color = picked ? Palette.Ink : Palette.Soft;
        row.Less.enabled = row.More.enabled = changing;
        PdaScreen.Set(row.Value, option.Value());

        float wide = part != null ? 40f : on != null ? 30f : ValueWidth;
        float x = part != null ? right - 2f * Arrow - BarWidth - wide : on != null ? right - SwitchWidth - wide - 4f : right - Arrow - wide;
        row.Value.rectTransform.sizeDelta = new Vector2(wide, RowHeight);
        row.Value.rectTransform.anchoredPosition = new Vector2(x, 0f);
        row.Less.rectTransform.anchoredPosition = new Vector2(part != null ? right - 2f * Arrow - BarWidth : x - Arrow, 0f);

        row.Track.enabled = row.Knob.enabled = part != null || on != null;
        row.Fill.enabled = part != null;
        if (part is { } at)
        {
            float left = right - Arrow - BarWidth;
            row.Track.color = picked ? Palette.Ash : Palette.Line;
            row.Fill.color = picked ? Palette.Ink : Palette.Brass;
            row.Knob.color = picked ? Palette.Ink : Palette.Text;
            row.Fill.rectTransform.sizeDelta = new Vector2(BarWidth * at, 3f);
            row.Knob.rectTransform.anchoredPosition = new Vector2(left + (BarWidth - 3f) * at, row.Knob.rectTransform.anchoredPosition.y);
        }
        else if (on is { } set)
        {
            row.Track.color = picked ? set ? Palette.Ink : Palette.Ash : set ? Palette.Brass : Palette.Line;
            row.Knob.color = picked ? Palette.Bone : set ? Palette.Ink : Palette.Ash;
            row.Knob.rectTransform.anchoredPosition = new Vector2(right - SwitchWidth + (set ? SwitchWidth - 10.7f : 1.7f), row.Knob.rectTransform.anchoredPosition.y);
        }

        int[] colours = option.Colours();
        for (int i = 0; i < MostColours; i++)
        {
            int which = i - (MostColours - colours.Length); // they end at the value
            row.Edges[i].enabled = row.Colours[i].enabled = which >= 0;
            if (which >= 0) row.Colours[i].color = Palette.Seen(colours[which]);
        }
    }
}
