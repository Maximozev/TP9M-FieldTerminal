using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The short list over the map: what is seen on it, switched on and off without leaving it. It lies at the side, so the player in the middle
/// of the map stays in view. The whole choice is on the settings page, and the last line leads there.
/// </summary>
internal sealed class LayersView
{
    private const float Wide = 172f, Head = 16f, Foot = 16f, Least = 13f, Most = 17f, Size = 11.5f;
    private const int Rows = 16;

    private sealed class Row
    {
        public required RectTransform Root;
        public required Image Back, Frame, Knob;
        public required TextMeshProUGUI Name, Value;
        public required ScreenButton Button;
        public PdaOption? Option;
        public int Index;
        public bool Over;
    }

    private readonly PdaScreen _screen;
    private readonly Skin _skin;
    private readonly RectTransform _root;
    private readonly Image _back, _endBack, _close;
    private readonly TextMeshProUGUI _endText;
    private readonly List<Row> _rows = [];
    private readonly ScreenButton _ground, _end;
    private readonly SideBar _bar;
    private readonly Action _changed, _settings;
    private readonly float _x, _y;
    private OptionCursor? _cursor;
    private bool _atEnd, _overEnd; // the last line, which is no option
    private string _state = "";

    public bool IsOpen { get; private set; }

    /// <param name="changed">Called after something was switched.</param>
    /// <param name="settings">Opens the settings of the map.</param>
    public LayersView(PdaScreen screen, Transform canvas, Action changed, Action settings, LayersView? before)
    {
        (_screen, _skin, _changed, _settings) = (screen, screen.Skin, changed, settings);
        (_x, _y) = (_skin.Right - Wide - 2f, _skin.Top + 2f);
        _root = PdaScreen.Place(canvas, 0f, 0f, PdaScreen.PageWidth, PdaScreen.PageHeight);
        ScreenButton Add(string name, float x, float y, float wide, float high, Action press, Action<bool>? over = null, Deed does = Deed.Choose)
        {
            var button = new ScreenButton(() => name, x, y, wide, high, () => IsOpen, press) { Does = does, Hover = over };
            screen.Buttons.Add(button);
            return button;
        }
        _back = PdaScreen.Box(_root, _x, _y, Wide, 10f, _skin.Bare ? Palette.Ink : Palette.Panel);
        _skin.Edge(_back);
        if (!_skin.Bare) Skin.Lines(_back.transform, Palette.Edge, Palette.Edge, 0.8f);
        // What is beside a line must not move the map below it.
        _ground = Add("layers list", _x, _y, Wide, 10f, () => { }, null, Deed.Click);
        Image head = PdaScreen.Box(_root, _x + 1f, _y + 1f, Wide - 2f, Head - 1f, _skin.Bare ? Palette.Accent : Palette.Raised);
        screen.Text(head.transform, 6f, 0f, 100f, Head - 1f, 12f, _skin.Bare ? Palette.Ink : Palette.Text, TextAlignmentOptions.Left, "Layers");
        _close = PdaScreen.Box(_root, _x + Wide - 38f, _y + 2f, 36f, Head - 3f, _skin.Bare ? Palette.Panel : Palette.Line);
        _skin.Edge(_close);
        screen.Text(_close.transform, 0f, 0f, 36f, Head - 3f, 10.5f, Palette.Text, TextAlignmentOptions.Center, "Close");
        Add("close the layers list", _x + Wide - 44f, _y, 44f, Head, () => Close("clicked"), over => _close.color = over ? Palette.Edge : _skin.Bare ? Palette.Panel : Palette.Line, Deed.Back);
        for (int i = 0; i < Rows; i++) _rows.Add(New());
        _endBack = PdaScreen.Box(_root, _x + 1f, _y, Wide - 2f, Foot - 1f, Palette.Panel);
        _endText = screen.Text(_endBack.transform, 6f, 0f, Wide - 14f, Foot - 1f, Size, Palette.Text, TextAlignmentOptions.Left, "All map settings");
        if (_skin.Bare) Skin.Lines(_endBack.transform, Palette.Line, Palette.Panel, 0.8f);
        _end = Add("all map settings", _x, _y, Wide, Foot, _settings, over => { _overEnd = over; _state = ""; Fill(); }, Deed.Settings);
        _bar = new SideBar(screen, _root, _x + Wide - 7f, _y + Head, 7f, 50f, part => { if (_cursor != null) { _cursor.ScrollTo(part); Fill(); } });
        IsOpen = before is { IsOpen: true };
        _atEnd = before is { _atEnd: true };
        Use(before?._cursor);
        _root.gameObject.SetActive(IsOpen);
    }

    private Row New()
    {
        RectTransform root = PdaScreen.Place(_root, _x + 1f, _y, Wide - 2f, Least);
        Row row = null!;
        var button = new ScreenButton(() => $"layer {row.Option?.Name}", _x, _y, Wide - 7f, Least, () => IsOpen && row.Option != null, () => { _atEnd = false; _cursor!.Pick(row.Index); Step(); }) { Hover = over => { row.Over = over; _state = ""; Fill(); }, Points = () => { if (_atEnd | _cursor!.Pick(row.Index)) { _atEnd = false; Fill(); } } };
        bool check = _skin.IsHandheld;
        row = new Row
        {
            Root = root, Button = button, Back = PdaScreen.Box(root, 0f, 0f, Wide - 2f, Least, Palette.Panel),
            Frame = check ? PdaScreen.Box(root, 6f, 2f, 10f, 10f, Palette.Ink) : PdaScreen.Box(root, 5f, 2f, 17f, 9f, Palette.Line),
            Knob = check ? PdaScreen.Box(root, 8.5f, 4.5f, 5f, 5f, Palette.Accent) : PdaScreen.Box(root, 6.2f, 3.2f, 6.6f, 6.6f, Palette.Ash),
            Name = _screen.Text(root, 27f, 0f, 100f, Least, Size, Palette.Text, TextAlignmentOptions.Left), Value = _screen.Text(root, 100f, 0f, 60f, Least, 10f, Palette.Ash, TextAlignmentOptions.Right),
        };
        row.Value.overflowMode = TextOverflowModes.Ellipsis;
        if (check) _skin.Edge(row.Frame, true);
        _screen.Buttons.Add(button);
        return row;
    }

    /// <summary>The choices of the map that is in use now.</summary>
    public void Use(OptionCursor? known = null)
    {
        IReadOnlyList<PdaOption> all = PdaOption.Short(PdaMap.Options).Select(o => o.In("Layers", "")).ToList();
        _cursor = all.Count == 0 ? null : known ?? _cursor;
        if (_cursor != null) _cursor.Use(all);
        else if (all.Count > 0) _cursor = new OptionCursor(all);
        _atEnd |= _cursor == null;
        // As high as its lines, and only so many that the list ends inside the window.
        float room = _skin.High - 4f - Head - Foot;
        float line = all.Count == 0 ? Least : Math.Clamp((float)Math.Floor(room / all.Count * 2f) / 2f, Least, Most);
        int lines = Math.Min(Math.Min(Rows, all.Count), (int)(room / line));
        if (_cursor != null) _cursor.Lines = lines;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            float y = Head + i * line;
            row.Root.anchoredPosition = new Vector2(_x + 1f, -(_y + y));
            row.Back.rectTransform.sizeDelta = new Vector2(Wide - 2f, line);
            row.Name.rectTransform.sizeDelta = new Vector2(row.Name.rectTransform.sizeDelta.x, line);
            row.Value.rectTransform.sizeDelta = new Vector2(row.Value.rectTransform.sizeDelta.x, line);
            foreach (Image part in new[] { row.Frame, row.Knob })
                part.rectTransform.anchoredPosition = new Vector2(part.rectTransform.anchoredPosition.x, -(line - part.rectTransform.sizeDelta.y) / 2f);
            (row.Button.Y, row.Button.Height) = (_y + y, line);
        }
        float end = Head + lines * line, high = end + Foot;
        _back.rectTransform.sizeDelta = new Vector2(Wide, high);
        _ground.Height = high;
        _endBack.rectTransform.anchoredPosition = new Vector2(_x + 1f, -(_y + end));
        _end.Y = _y + end;
        _bar.Stretch(lines * line);
        _state = "";
        Fill();
    }

    /// <summary>The page is drawn again after it.</summary>
    public void Open(string why)
    {
        if (IsOpen) return;
        Set(true);
        _atEnd = _cursor == null;
        ActionLog.Did($"{why}, layers of {PdaMap.Name} opened");
    }

    public void Close(string why)
    {
        if (!IsOpen) return;
        Set(false);
        ActionLog.Did($"{why}, layers of the map closed");
    }

    private void Set(bool open)
    {
        _root.gameObject.SetActive(IsOpen = open);
        PdaScreen.Touched = true;
        _state = "";
        Fill();
    }

    public bool Contains(float x, float y) => IsOpen && _ground.Contains(x, y);

    public bool Move(int direction)
    {
        if (_cursor == null) return false;
        bool moved = _atEnd ? direction < 0 : _cursor.Move(direction), past = !_atEnd && !moved && direction > 0;
        if (moved || past) _atEnd = past;
        Fill();
        return moved || past;
    }

    /// <summary>The wheel. With the pointer the list goes on under it, and else the picked line does.</summary>
    public bool Roll(int direction)
    {
        if (!Plugin.Settings.UsesPointer.Value) return Move(direction);
        if (_cursor == null || !_cursor.Scroll(direction)) return false;
        Fill();
        _screen.PointAgain();
        return true;
    }

    /// <summary>The OK key: switches the picked line, or goes to the settings.</summary>
    public void Press() { if (_atEnd) _settings(); else Step(); }

    public string Picked => _atEnd ? "all map settings" : $"{_cursor!.Selected.Name}, {_cursor.Selected.Value()}";

    private void Step()
    {
        if (_cursor!.Selected.Step(1, true)) _changed();
        Fill();
    }

    /// <summary>Now and then: it may have been changed somewhere else.</summary>
    public void Fill()
    {
        if (!IsOpen) { _bar.Show(0f, 1f); return; }
        IReadOnlyList<int> shown = _cursor?.Shown ?? [];
        IReadOnlyList<PdaOption> options = _cursor?.Options ?? [];
        string state = $"{_cursor?.Index}{_atEnd}{_overEnd}" + string.Concat(shown.Select(i => $"|{options[i].Value()}{options[i].Note()}"));
        if (state == _state) return;
        _state = state;
        PdaScreen.Touched = true;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Option = i < shown.Count ? options[shown[i]] : null;
            Skin.Show(row.Root, row.Option != null);
            if (row.Option is not { } option) continue;
            row.Index = shown[i];
            bool picked = !_atEnd && row.Index == _cursor!.Index, block = picked && _skin.Inverse;
            bool? on = option.IsOn();
            string note = option.Note();
            row.Back.color = block ? Palette.Accent : picked ? Palette.Picked : row.Over ? Palette.Raised : _skin.Bare ? Palette.Ink : Palette.Panel;
            row.Name.color = block ? Palette.Ink : on == false || note.Length > 0 ? Palette.Ash : picked || row.Over ? Palette.Text : Palette.Soft;
            row.Value.color = block ? Palette.Ink : Palette.Ash;
            const float left = 27f;
            Skin.Show(row.Frame, on != null);
            Skin.Show(row.Knob, on == true || on == false && !_skin.IsHandheld);
            if (!_skin.IsHandheld)
            {
                row.Frame.color = on == true ? Palette.Accent : Palette.Edge;
                row.Knob.color = on == true ? Palette.Ink : Palette.Ash;
                row.Knob.rectTransform.anchoredPosition = new Vector2(on == true ? 14.2f : 6.2f, row.Knob.rectTransform.anchoredPosition.y);
            }
            PdaScreen.Set(row.Value, note.Length > 0 ? note : on == null ? option.Value() : "");
            string name = option.Name;
            float room = Wide - 12f - left, taken = 0f;
            if (row.Value.text.Length > 0)
            {
                _screen.Fit(row.Name, name, Size, room);
                taken = Math.Max(1f, room - row.Name.GetPreferredValues(name).x - 5f); // the name comes first
                _screen.Fit(row.Value, row.Value.text, 10f, taken - 1f);
            }
            row.Value.rectTransform.anchoredPosition = new Vector2(left + room - taken, 0f);
            row.Name.rectTransform.anchoredPosition = new Vector2(left, 0f);
            _screen.Fit(row.Name, name, Size, room - taken);
        }
        _endBack.color = _atEnd && _skin.Inverse ? Palette.Accent : _atEnd ? Palette.Picked : _overEnd ? Palette.Raised : _skin.Bare ? Palette.Panel : Palette.Raised;
        _endText.color = _atEnd && _skin.Inverse ? Palette.Ink : Palette.Text;
        _bar.Show(_cursor?.Place ?? 0f, _cursor?.Size ?? 1f);
    }
}
