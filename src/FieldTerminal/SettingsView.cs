using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The settings page: one line for each setting, with arrows, a bar or a switch.</summary>
internal sealed class SettingsView
{
    private const float Side = 6f, Top = 6f, Arrow = 20f, BarWidth = 104f, ChoiceWidth = 92f, SwitchWidth = 26f;
    private const float TabHeight = 15.5f, NameLeft = 12f;
    private float NameSize => _low ? 12.5f : 14f;
    private const float PinWide = 22f; // the column for the pins
    private bool _low = Plugin.Settings.CompactSettings.Value;
    private const int Rows = 11; // while they glide, a part of one more is seen
    private int Most => _low ? Rows - 1 : 6; // lines on the page. With groups above them it is one less on most interfaces

    private sealed class Row
    {
        public required RectTransform Root;
        public required Image Back, Mark, Track, Fill, Grip, Frame, Knob, Button;
        public required RawImage? Less, More, Pin;
        public required TextMeshProUGUI Name, Value, Note;
        public readonly List<ScreenButton> Buttons = [];
        public int Index = -1, Line; // in the whole list, and in the shown group
        public bool Stays; // it does not glide out of the page
        public int Over; // 1: less, 2: more, 3: the rest, 4: the pin
        public PdaOption? Option;
    }

    private readonly PdaScreen _screen;
    private readonly SegmentBar _groups; // the parts of a long section
    private IReadOnlyList<PdaOption> _options;
    private readonly float _top, _high;
    private float _under = -1f; // where the first line is
    private readonly OptionCursor _cursor;
    private readonly List<Row> _rows = [];
    private readonly RectTransform _list; // the lines end at its edges
    private float _glide; // so many lines the page is still away from its place
    private (int Group, int First, int Lines) _seen = (-1, 0, 0);
    private readonly float _width, _track, _right;
    private readonly AppBoard _board;
    private readonly Skin _skin;
    private float RowHeight => _low ? 21f : _skin.LineHeight;
    private float RowGap => _low ? Math.Min(2f, _skin.LineGap) : _skin.LineGap;
    private readonly Action _changed;
    private string _state = "";
    private (int, int, string?) _at;
    private float _nextState;
    private float _pulled; // so long a bar is held: the pointer may leave its line without picking another one

    public OptionCursor Cursor => _cursor;

    /// <param name="shown">Whether this page is open.</param>
    /// <param name="changed">Called after a setting was changed.</param>
    /// <param name="before">The same page before it was made anew: the same line stays picked.</param>
    public SettingsView(PdaScreen screen, Transform panel, float left, float top, float width, float height, IReadOnlyList<PdaOption> options, AppBoard board, Func<bool> shown, Action changed, SettingsView? before)
    {
        (_screen, _options, _changed, _width, _skin, _top, _high) = (screen, options, () => { _state = ""; changed(); }, width - 2f * Side, screen.Skin, top, height);
        _board = board;
        _cursor = before?._cursor ?? new OptionCursor(options) { KeepsSection = true };
        float thick = _track = _skin.Kind switch { PdaStyle.Handheld => 4f, PdaStyle.Field => 6f, _ => 3f };
        float right = _right = _width - 4f - PinWide;
        _list = PdaScreen.Place(panel, 0f, 0f, width, height);
        _list.gameObject.AddComponent<RectMask2D>();
        // All of them, however high they are: Arrange gives them their places and heights, so compact ones need no new page.
        for (int i = 0; i < Rows; i++)
        {
            const float middle = 0f;
            RectTransform root = PdaScreen.Place(_list, Side, 0f, _width, RowHeight);
            Row row = null!;
            row = new Row
            {
                Root = root, Back = PdaScreen.Box(root, 0f, 0f, _width, RowHeight, Palette.Raised), Mark = PdaScreen.Box(root, 0f, 0f, 2.5f, RowHeight, Palette.Accent),
                Name = screen.Text(root, NameLeft, 0f, 200f, RowHeight, NameSize, Palette.Text, TextAlignmentOptions.Left), Note = screen.Text(root, NameLeft, 0f, 10f, RowHeight, 11f, Palette.Ash, TextAlignmentOptions.Left),
                Button = PdaScreen.Box(root, right - ChoiceWidth, 0f, ChoiceWidth, RowHeight, Palette.Line),
                Track = PdaScreen.Box(root, right - Arrow - BarWidth, middle - thick / 2f, BarWidth, thick, _skin.IsHandheld ? Palette.Panel : _skin.IsZone ? Palette.Edge : Palette.Line),
                Fill = PdaScreen.Box(root, right - Arrow - BarWidth, middle - thick / 2f, 0f, thick, Palette.Accent),
                Grip = _skin.IsHandheld ? PdaScreen.Box(root, 0f, middle - 8f, 8f, 16f, Palette.Raised) : PdaScreen.Box(root, 0f, middle - 6f, 4f, 12f, Palette.Text),
                Frame = _skin.IsHandheld ? PdaScreen.Box(root, right - 14f, middle - 7f, 14f, 14f, Palette.Ink) : PdaScreen.Box(root, right - SwitchWidth, middle - 6.5f, SwitchWidth, 13f, Palette.Line),
                Knob = _skin.IsHandheld ? PdaScreen.Box(root, 0f, middle - 4f, 8f, 8f, Palette.Accent) : PdaScreen.Box(root, 0f, middle - 4.5f, 10f, 9f, Palette.Text),
                Less = PdaScreen.Sign(root, Icon.Previous, 0f, middle - 6f, 12f, Palette.Ash), More = PdaScreen.Sign(root, Icon.Next, right - 14f, middle - 6f, 12f, Palette.Ash),
                Pin = AppsView.Sign(root, AppSign.Pin, _width - PinWide + 3f, middle - 7f, 14f, Palette.Ash),
                Value = screen.Text(root, 0f, 0f, ChoiceWidth, RowHeight, _low ? 12f : 13f, Palette.Text, TextAlignmentOptions.Center),
            };
            _rows.Add(row);
            row.Mark.enabled = false;
            _skin.Round(row.Back);
            if (_skin.IsHandheld)
            {
                _skin.Edge(row.Button);
                _skin.Edge(row.Track, true);
                _skin.Edge(row.Grip);
                _skin.Edge(row.Frame, true);
            }
            bool Has() => shown() && row.Option != null && row.Stays;
            bool Steps() => Has() && row.Option!.IsOn() == null && !row.Option.IsButton;
            void Part(float x, float wide, int over, Func<bool> here, Action press, Action<float, float, float>? hold = null)
            {
                var button = new ScreenButton(() => $"setting {row.Option?.Name}{(over == 1 ? ", back" : over == 2 ? ", forward" : over == 4 ? ", pin" : hold != null ? ", slider" : "")}", left + Side + x, top, wide, RowHeight, here, press) { Does = hold != null ? Deed.Click : Deed.Choose, Hold = hold, Hover = on => { row.Over = on ? over : 0; _state = ""; }, Points = () => { if (Time.time > _pulled) _cursor.Pick(row.Index); } };
                screen.Buttons.Add(button);
                row.Buttons.Add(button);
            }
            // The whole line picks it. A switch or a button also does its work, wherever it is clicked.
            Part(0f, _width, 3, Has, () => { _cursor.Pick(row.Index); if (!Steps()) Step(1, true); });
            Part(_width - PinWide, PinWide, 4, () => Has() && CanPin(row.Option!), () => { _cursor.Pick(row.Index); Pin(); });
            Part(right - Arrow, Arrow + 4f, 2, Steps, () => { _cursor.Pick(row.Index); Step(1, false); });
            Part(right - 2f * Arrow - ChoiceWidth, Arrow, 1, () => Steps() && row.Option!.Part() == null, () => { _cursor.Pick(row.Index); Step(-1, false); });
            Part(right - 2f * Arrow - BarWidth, Arrow, 1, () => Steps() && row.Option!.Part() != null, () => { _cursor.Pick(row.Index); Step(-1, false); });
            Part(right - Arrow - BarWidth, BarWidth, 3, () => Steps() && row.Option!.Part() != null, () => _cursor.Pick(row.Index), (x, _, _) => { _pulled = Time.time + 0.1f; if (row.Option!.To(x)) _changed(); });
        }
        // The bar places its buttons on the page, and this puts its pictures at the same place.
        _groups = new SegmentBar(screen, PdaScreen.Place(panel, -left, -top, PdaScreen.PageWidth, PdaScreen.PageHeight), left + Side, top + Top, TabHeight, _width, shown);
        Fill();
    }

    private static bool CanPin(PdaOption line) => line.Section != "Reset";

    /// <summary>The picked line becomes an app, or stops being one. Null: it cannot be one.</summary>
    public bool? Pin()
    {
        if (!CanPin(_cursor.Selected)) return null;
        bool pinned = _board.Toggle(AppNames.Of(_cursor.Selected));
        _state = "";
        return pinned;
    }

    /// <summary>The wheel. With the pointer the page goes on under it, and else the picked line does.</summary>
    public bool Roll(int direction)
    {
        if (!Plugin.Settings.UsesPointer.Value) return _cursor.Move(direction);
        if (!_cursor.Scroll(direction)) return false;
        Fill();
        _screen.PointAgain();
        PdaScreen.Touched = true;
        return true;
    }

    /// <summary>Another list of lines.</summary>
    public void Use(IReadOnlyList<PdaOption> options)
    {
        _seen = (-1, 0, 0);
        _options = options;
        _cursor.Use(options);
        _state = "";
        Fill();
    }

    /// <summary>Changes the picked setting by one step.</summary>
    /// <param name="around">After the last value comes the first.</param>
    public bool Step(int direction, bool around)
    {
        if (!_cursor.Selected.Step(direction, around)) return false;
        _changed();
        return true;
    }

    /// <summary>Every frame while the page is shown. Returns true when something changed.</summary>
    public bool Update()
    {
        bool glides = _glide != 0f;
        if (glides)
        {
            _glide *= Mathf.Exp(-22f * Math.Min(Time.deltaTime, 0.05f));
            if (Math.Abs(_glide) < 0.01f) _glide = 0f;
            Lay();
        }
        // The texts of all lines say whether one of them was changed elsewhere. That is only seldom so, and asking takes time.
        var at = (_cursor.Index, _cursor.First, _cursor.Group);
        if (_state.Length > 0 && at == _at && Time.time < _nextState) return glides;
        (_at, _nextState) = (at, Time.time + 0.1f);
        IReadOnlyList<int> shown = _cursor.Shown;
        string state = $"{_cursor.Index}/{_cursor.First}{Plugin.Settings.CompactSettings.Value}{Plugin.Settings.AppLayout.Value}" + string.Concat(shown.Select(i => $"|{_options[i].Value()}{_options[i].Note()}"));
        if (state == _state) return glides;
        Fill();
        _state = state;
        return true;
    }

    /// <summary>A section with groups has their tabs on top, and the lines go below them.</summary>
    private void Arrange()
    {
        IReadOnlyList<string> groups = _cursor.Groups;
        _groups.Show("groups", groups.Select(g => new SegmentBar.Item(g, null, g == _cursor.Group, () => _cursor.OpenGroup(g))).ToArray());
        float under = Top + (groups.Count > 0 ? TabHeight + 4f : 0f);
        bool low = Plugin.Settings.CompactSettings.Value;
        if (under == _under && low == _low) return;
        (_under, _low) = (under, low);
        _cursor.Lines = Math.Min(Most, (int)((_high - under) / (RowHeight + RowGap)));
        _list.anchoredPosition = new Vector2(0f, -under);
        _list.sizeDelta = new Vector2(_list.sizeDelta.x, _high - under);
        float high = RowHeight, middle = high / 2f, inset = _low ? 2.5f : 5f;
        static void Lay(Graphic? part, float y, float? high = null)
        {
            if (part == null) return;
            RectTransform at = part.rectTransform;
            at.anchoredPosition = new Vector2(at.anchoredPosition.x, -y);
            if (high is { } h) at.sizeDelta = new Vector2(at.sizeDelta.x, h);
        }
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Root.sizeDelta = new Vector2(_width, high);
            // The whole line has the gap below it, too, so that the pointer is never between two.
            for (int b = 0; b < row.Buttons.Count; b++) row.Buttons[b].Height = high + (b == 0 || b == row.Buttons.Count - 1 ? RowGap : 0f);
            foreach (Graphic part in new Graphic[] { row.Back, row.Mark, row.Name, row.Note, row.Value }) Lay(part, 0f, high);
            row.Value.fontSize = (_low ? 12f : 13f) * _skin.LetterSize;
            Lay(row.Button, inset, high - 2f * inset);
            Lay(row.Track, middle - _track / 2f);
            Lay(row.Fill, middle - _track / 2f);
            Lay(row.Grip, middle - (_skin.IsHandheld ? 8f : 6f));
            Lay(row.Frame, middle - (_skin.IsHandheld ? 7f : 6.5f));
            Lay(row.Knob, middle - (_skin.IsHandheld ? 4f : 4.5f));
            Lay(row.Less, middle - 6f);
            Lay(row.More, middle - 6f);
            Lay(row.Pin, middle - 7f);
        }
    }

    /// <summary>Puts the lines in their places. They can be clicked where they will be, even while they still glide there.</summary>
    private void Lay()
    {
        float step = RowHeight + RowGap;
        foreach (Row row in _rows)
        {
            if (row.Option == null) continue;
            float at = row.Line - _cursor.First;
            row.Stays = at >= 0f && at < _cursor.Lines;
            Skin.Show(row.Root, row.Stays || _glide != 0f);
            row.Root.anchoredPosition = new Vector2(Side, -(at + _glide) * step);
            foreach (ScreenButton button in row.Buttons) button.Y = _top + _under + at * step;
        }
    }

    private void Fill()
    {
        Arrange();
        (int Group, int First, int Lines) now = (_cursor.At(0), _cursor.First, _cursor.Lines);
        _glide = now.Group == _seen.Group && now.Lines == _seen.Lines ? Math.Clamp(_glide + now.First - _seen.First, -1f, 1f) : 0f;
        _seen = now;
        // The one that glides out is still drawn. Each line keeps its row, so a step changes the texts of one row only.
        int from = _glide > 0f ? now.First - 1 : now.First, to = Math.Min(_cursor.Count, now.First + now.Lines + (_glide < 0f ? 1 : 0));
        foreach (Row row in _rows) row.Option = null;
        for (int line = from; line < to; line++) (_rows[line % Rows].Line, _rows[line % Rows].Option) = (line, _options[_cursor.At(line)]);
        Lay();
        float right = _right;
        foreach (Row row in _rows)
        {
            if (row.Option is not { } option) { Skin.Show(row.Root, false); continue; }
            row.Index = _cursor.At(row.Line);
            bool picked = row.Index == _cursor.Index, button = option.IsButton, steps = !button && option.IsOn() == null;
            float? part = option.Part();
            bool handheld = _skin.IsHandheld;
            // On the bare pages only the name is lit up, so the bars and switches stay easy to read.
            row.Back.color = _skin.Bare ? !picked ? Palette.Ink : Palette.Raised : picked ? Palette.Picked : Palette.Raised;
            row.Mark.enabled = picked;
            row.Name.color = picked && _skin.Bare ? Palette.Accent : picked || row.Over > 0 ? Palette.Text : Palette.Soft;
            if (row.Pin != null)
            {
                // Quiet, until it is one or could become one.
                bool pinned = _board.Has(AppNames.Of(option));
                row.Pin.enabled = CanPin(option) && (pinned || picked || row.Over > 0);
                row.Pin.color = pinned ? Palette.Accent : row.Over == 4 ? Palette.Text : Palette.Ash;
            }
            PdaScreen.Set(row.Value, option.Value());
            Skin.Show(row.Button, button);
            row.Button.color = handheld ? row.Over > 0 ? Palette.Raised : Palette.Panel : row.Over > 0 ? Palette.Edge : Palette.Line;
            row.Value.color = button || picked ? Palette.Text : Palette.Soft;

            Skin.Show(row.Track, part != null);
            Skin.Show(row.Fill, part != null);
            Skin.Show(row.Grip, part != null);
            if (part is { } at)
            {
                row.Fill.rectTransform.sizeDelta = new Vector2(BarWidth * at, _track);
                row.Grip.rectTransform.anchoredPosition = new Vector2(right - Arrow - BarWidth + BarWidth * at - (handheld ? 4f : 2f), row.Grip.rectTransform.anchoredPosition.y);
            }
            Skin.Show(row.Frame, option.IsOn() != null);
            Skin.Show(row.Knob, option.IsOn() is { } knob && (knob || !handheld));
            if (option.IsOn() is { } on && handheld) row.Knob.rectTransform.anchoredPosition = new Vector2(right - 11f, row.Knob.rectTransform.anchoredPosition.y);
            else if (option.IsOn() != null)
            {
                on = option.IsOn() == true;
                row.Frame.color = on ? Palette.Accent : Palette.Line;
                row.Knob.color = on ? Palette.Ink : Palette.Ash;
                row.Knob.rectTransform.anchoredPosition = new Vector2(right - SwitchWidth + (on ? SwitchWidth - 12f : 2f), row.Knob.rectTransform.anchoredPosition.y);
            }
            float wide = part != null ? BarWidth : ChoiceWidth, less = right - Arrow - wide - 18f;
            if (row.Less != null) { row.Less.enabled = steps; row.Less.color = row.Over == 1 ? Palette.Accent : Palette.Ash; row.Less.rectTransform.anchoredPosition = new Vector2(less, row.Less.rectTransform.anchoredPosition.y); }
            if (row.More != null) { row.More.enabled = steps; row.More.color = row.Over == 2 ? Palette.Accent : Palette.Ash; }
            // Beside the bar, between the arrows, on the button, or left of the switch.
            row.Value.rectTransform.anchoredPosition = new Vector2(part != null ? less - 46f : button ? right - ChoiceWidth : steps ? right - Arrow - ChoiceWidth : right - SwitchWidth - 40f, 0f);
            row.Value.rectTransform.sizeDelta = new Vector2(part != null || !steps && !button ? 40f : ChoiceWidth, RowHeight);
            // The name has the room up to there, and shares it with the note.
            float room = (part != null ? less - 46f : button ? right - ChoiceWidth : steps ? less : right - SwitchWidth - 40f) - NameLeft - 6f;
            string note = option.Note();
            Skin.Show(row.Note, note.Length > 0);
            float aside = 0f;
            if (note.Length > 0)
            {
                _screen.Fit(row.Note, note, 11f, room * 0.5f);
                aside = Math.Min(room * 0.5f, row.Note.GetPreferredValues(note).x) + 8f;
            }
            _screen.Fit(row.Name, option.Name, NameSize, room - aside);
            if (note.Length > 0) row.Note.rectTransform.anchoredPosition = new Vector2(NameLeft + Math.Min(room - aside, row.Name.GetPreferredValues(row.Name.text).x) + 8f, 0f);
        }
    }
}
