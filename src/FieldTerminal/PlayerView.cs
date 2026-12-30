using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The app that plays the recordings. Above are a button and how far it is, and below either the list of all recordings on this PDA, or what is said in the one
/// that was picked there. Over the list the button and the bar are only there while something plays. The words go along with it, and each can be clicked.
/// </summary>
internal sealed class PlayerView
{
    private const float Side = 8f, Key = 34f, Left = Side + Key + 10f, Head = 52f, TimeWide = 92f, SpeakerHigh = 15f, Around = 5f, Gap = 2f, RowHigh = 36f, RowGap = 4f;
    /// <summary>So long the page stays where the player has scrolled it.</summary>
    private const float Waits = 5f;

    private sealed record Line(RectTransform Root, Image Back, TextMeshProUGUI Speaker, TextMeshProUGUI Text) { public float Top, High; }

    private sealed record Row(RectTransform Root, Image Back, Image Mark, RawImage? Sign, TextMeshProUGUI Name, TextMeshProUGUI State);

    private readonly PdaScreen _screen;
    private readonly PdaPlayer _player;
    private readonly RectTransform _content, _list, _listWindow;
    private readonly ScreenButton _listButton;
    private readonly PageScroll _scroll, _listScroll;
    private readonly GameObject _head;
    private readonly RawImage? _play;
    private readonly Image _back, _fill, _knob;
    private readonly Image[] _pause;
    private readonly TextMeshProUGUI _name, _time, _empty, _emptyHint;
    private readonly List<Line> _lines = [];
    private readonly List<Row> _rows = [];
    private readonly float _wide, _bar, _view;
    private IReadOnlyList<SpokenLine>? _shown;
    private (Recording?, int, int, bool, bool, int, bool, int) _state;
    private float _drag = -1f, _until, _all, _clickY, _pointY;
    private bool _over;
    private int _picked;
    private float _listView;

    /// <summary>The list of all recordings is open, and not the text of one.</summary>
    public bool IsList { get; private set; } = true;
    public float Scrolled => (IsList ? _listScroll : _scroll).Place;
    public float Part => (IsList ? _listScroll : _scroll).Size;

    /// <param name="left">Of the window on the page, as top.</param>
    public PlayerView(PdaScreen screen, RectTransform panel, float left, float top, float wide, float high, PdaPlayer player, Func<bool> shown)
    {
        (_screen, _player, _wide, _bar, _view) = (screen, player, wide - 2f * Side, wide - Left - Side, high - Head);
        Skin skin = screen.Skin;
        RectTransform window = PdaScreen.Place(panel, 0f, Head, wide, _view);
        window.gameObject.AddComponent<RectMask2D>();
        _content = PdaScreen.Place(window, Side, 0f, _wide, 10f);
        _scroll = new PageScroll(_content, _view);
        _listView = _view;
        _listWindow = PdaScreen.Place(panel, 0f, Head, wide, _view);
        _listWindow.gameObject.AddComponent<RectMask2D>();
        _list = PdaScreen.Place(_listWindow, Side, 0f, _wide, 10f);
        _listScroll = new PageScroll(_list, _view);

        RectTransform head = PdaScreen.Place(panel, 0f, 0f, wide, Head);
        _head = head.gameObject;
        _back = PdaScreen.Box(head, Side, Side, Key, Key, Palette.Accent);
        skin.Edge(_back);
        skin.Round(_back);
        _play = AppsView.Sign(_back.transform, AppSign.Player, 7f, 7f, Key - 14f, Palette.Ink);
        _pause = [PdaScreen.Box(_back.transform, 10f, 9f, 5f, Key - 18f, Palette.Ink), PdaScreen.Box(_back.transform, Key - 15f, 9f, 5f, Key - 18f, Palette.Ink)];
        _name = screen.Text(head, Left, 6f, _bar - TimeWide, 20f, 16f, Palette.Text, TextAlignmentOptions.Left);
        _name.overflowMode = TextOverflowModes.Ellipsis;
        _time = screen.Text(head, Left + _bar - TimeWide, 6f, TimeWide, 20f, 13f, Palette.Soft, TextAlignmentOptions.Right);
        PdaScreen.Box(head, Left, 34f, _bar, 5f, Palette.Line);
        _fill = PdaScreen.Box(head, Left, 34f, 0f, 5f, Palette.Accent);
        _knob = PdaScreen.Box(head, Left, 31f, 4f, 11f, Palette.Text);

        _empty = screen.Text(panel, 0f, high / 2f - 26f, wide, 22f, 15.5f, Palette.Text, TextAlignmentOptions.Center, "No recordings");
        _emptyHint = screen.Note(panel, 0f, high / 2f - 2f, wide, 40f, 12.5f, Palette.Ash, TextAlignmentOptions.Top);
        PdaScreen.Set(_emptyHint, "Plug in a USB drive that has one on it.");

        bool There() => shown() && _player.Deck.What != null;
        bool Bar() => There() && HasBar;
        screen.Buttons.Add(new ScreenButton(() => "player button", left + Side, top + Side, Key, Key, Bar, () => Press()) { Hover = over => { _over = over; Update(); } });
        screen.Buttons.Add(new ScreenButton(() => "player name", left + Left, top + 4f, _bar - TimeWide, 22f, Bar, () => Open(!IsList)));
        screen.Buttons.Add(new ScreenButton(() => "player bar", left + Left, top + 28f, _bar, 18f, Bar, () => { })
        {
            Does = Deed.Click, Hold = (x, _, _) => { _drag = x; Update(); },
            Release = done => { if (done && _drag >= 0f) { _player.To(_drag * _player.Deck.Length); _until = 0f; } _drag = -1f; Update(); },
        });
        screen.Buttons.Add(new ScreenButton(() => "player text", left, top + Head, wide, _view, () => There() && !IsList, () => { })
        {
            Does = Deed.Click, Carry = (_, y, seconds) => { if (seconds <= 0f) _clickY = y - top - Head; },
            Release = done => { if (done) Click(_clickY); },
        });
        screen.Buttons.Add(_listButton = new ScreenButton(() => $"recording {_player.Here.ElementAtOrDefault(_picked)?.Name}", left, top + Head, wide, _view, () => There() && IsList, () => { })
        {
            Does = Deed.Click, Shape = (_, y) => { _pointY = y; return true; }, Points = () => { if (RowAt(_pointY) is >= 0 and var row) Pick(row); },
            Carry = (_, y, seconds) => { if (seconds <= 0f) _clickY = y - _listButton!.Y; },
            Release = done => { if (done && RowAt(_clickY) is >= 0 and var row) { Pick(row); Choose(); } },
        });
        _pageTop = top;
        Fit();
    }

    private readonly float _pageTop;
    /// <summary>The button and the bar are there: always at the text, and over the list only while something plays.</summary>
    private bool HasBar => !IsList || _player.IsOn || _drag >= 0f;

    /// <summary>Without the bar the list has its room too.</summary>
    private void Fit()
    {
        float from = HasBar ? Head : Side, high = _view + Head - from;
        if (_listView == high) return;
        _listView = _listButton.Height = high;
        _listButton.Y = _pageTop + from;
        _listWindow.anchoredPosition = new Vector2(0f, -from);
        _listWindow.sizeDelta = new Vector2(_listWindow.sizeDelta.x, high);
        _listScroll.SetView(high);
    }

    /// <summary>The page is made anew, as with another theme.</summary>
    public void Follow(PlayerView before) => (IsList, _picked) = (before.IsList, before._picked);

    /// <summary>The list of all recordings, or the text of the one in the player.</summary>
    public void Open(bool list)
    {
        IsList = list;
        _until = 0f;
        _state = default;
        if (list) { _picked = Math.Max(0, _player.Place.At - 1); Reveal(); }
        PdaScreen.Touched = true;
        Update();
    }

    private int RowAt(float y)
    {
        y += _list.anchoredPosition.y;
        int at = (int)(y / (RowHigh + RowGap));
        return y >= 0f && at < _player.Place.Of && y - at * (RowHigh + RowGap) < RowHigh ? at : -1;
    }

    private bool Pick(int row)
    {
        if (row == _picked || row < 0 || row >= _player.Place.Of) return false;
        _picked = row;
        Update();
        return true;
    }

    /// <summary>The picked one is in the middle, as far as the list goes.</summary>
    private void Reveal()
    {
        Fit();
        float all = ListHigh;
        _listScroll.SetHeight(all);
        if (all > _listView) _listScroll.To((_picked * (RowHigh + RowGap) + RowHigh / 2f - _listView / 2f) / (all - _listView));
    }

    private float ListHigh => _player.Place.Of * (RowHigh + RowGap) - RowGap + Side;

    /// <summary>The picked recording plays, and its text comes up.</summary>
    private void Choose()
    {
        if (_picked < _player.Place.Of && _player.Play(_player.Here[_picked])) Open(false);
    }

    private void Click(float y)
    {
        y += _content.anchoredPosition.y;
        int at = _lines.FindIndex(l => l.Root.gameObject.activeSelf && y >= l.Top && y < l.Top + l.High);
        if (at < 0 || _shown == null || at >= _shown.Count) return;
        _player.To(_shown[at].Start);
        ActionLog.Did($"player: line {at + 1} of {_shown.Count}");
        Update();
    }

    /// <summary>The OK key: in the list it plays the picked one.</summary>
    public void Enter() { if (IsList && _player.Deck.What != null) Choose(); else Press(); }

    /// <summary>The button, or the OK key at the text.</summary>
    public void Press()
    {
        _until = 0f;
        _player.Toggle();
        Update();
    }

    /// <summary>The key to the right at the text: the next recording.</summary>
    public bool Next()
    {
        if (IsList || !_player.Next()) return false;
        _until = 0f;
        Update();
        return true;
    }

    public bool HasMore => _player.Place.Of > 1;

    /// <summary>The keys up and down: from one recording to the other, or from line to line.</summary>
    public bool Move(int direction)
    {
        if (IsList)
        {
            if (!Pick(_picked + direction)) return false;
            Reveal();
            return true;
        }
        _until = 0f;
        if (_player.Deck.Lines.Count == 0 || !_player.Step(direction)) return false;
        Update();
        return true;
    }

    /// <summary>The wheel only moves the words, and the list. Without the pointer it picks in the list.</summary>
    public bool Roll(int direction)
    {
        if (IsList) return Plugin.Settings.UsesPointer.Value ? _listScroll.By(direction) : Move(direction);
        if (!_scroll.By(direction)) return false;
        _until = Time.time + Waits;
        return true;
    }

    public void ScrollTo(float part)
    {
        if (IsList) { _listScroll.To(part); return; }
        _scroll.To(part);
        _until = Time.time + Waits;
    }

    /// <summary>Every frame in which the page is shown and may have changed. True: it did.</summary>
    public bool Update()
    {
        RecordingPlayer deck = _player.Deck;
        bool there = deck.What != null;
        bool text = there && !IsList;
        if (_content.gameObject.activeSelf != text) _content.gameObject.SetActive(text);
        // Only while it is seen: words that were hidden since they were made are measured as if they were one line.
        if (!ReferenceEquals(_shown, deck.Lines) && _content.gameObject.activeInHierarchy) { _shown = deck.Lines; Fill(); _state = default; }
        float time = _drag >= 0f ? _drag * deck.Length : deck.Time;
        var state = (deck.What, (int)(time * 2f) * 2 + (there ? 1 : 0), deck.At, _player.IsOn, _over, _player.Place.Of, IsList, _picked);
        bool changed = state != _state;
        if (changed)
        {
            bool other = _state.Item3 != state.At || _state.Item1 != state.What;
            _state = state;
            PdaScreen.Touched = true;
            Fit();
            if (_head.activeSelf != (there && HasBar)) _head.SetActive(there && HasBar);
            _list.gameObject.SetActive(there && IsList);
            if (there && IsList) FillList();
            _empty.enabled = _emptyHint.enabled = !there;
            PdaScreen.Set(_name, deck.What == null ? "" : !IsList && _player.Place is { Of: > 1 } place ? $"{place.At}/{place.Of}  {deck.What.Name}" : deck.What.Name);
            PdaScreen.Set(_time, $"{RecordingPlayer.Clock(time)} / {RecordingPlayer.Clock(deck.Length)}");
            float x = deck.Length > 0f ? _bar * Mathf.Clamp01(time / deck.Length) : 0f;
            _fill.rectTransform.sizeDelta = new Vector2(x, 5f);
            _knob.rectTransform.anchoredPosition = new Vector2(Left + Mathf.Clamp(x - 2f, 0f, _bar - 4f), -31f);
            _back.color = _over ? Palette.Text : Palette.Accent;
            if (_play != null) _play.enabled = !_player.IsOn;
            foreach (Image bar in _pause) bar.enabled = _player.IsOn;
            if (other) Light(deck.At);
        }
        if (text && ReferenceEquals(_shown, deck.Lines) && Time.time >= _until && deck.At is >= 0 and var at && at < _lines.Count && _all > _view)
            _scroll.To((_lines[at].Top + _lines[at].High / 2f - _view / 2f) / (_all - _view));
        return (IsList ? _listScroll : _scroll).Update(Time.deltaTime) || changed;
    }

    private void FillList()
    {
        IReadOnlyList<Recording> here = _player.Here;
        _picked = Math.Clamp(_picked, 0, Math.Max(0, here.Count - 1));
        for (int i = 0; i < Math.Max(here.Count, _rows.Count); i++)
        {
            if (i >= _rows.Count) _rows.Add(NewRow(i));
            Row row = _rows[i];
            bool there = i < here.Count, picked = i == _picked;
            if (row.Root.gameObject.activeSelf != there) row.Root.gameObject.SetActive(there);
            if (!there) continue;
            bool isIn = here[i] == _player.Deck.What, plays = isIn && _player.IsOn;
            PdaScreen.Set(row.Name, here[i].Name);
            PdaScreen.Set(row.State, plays ? "Playing" : isIn && _player.Deck.Time > 0f && _player.Deck.Part < 1f ? $"Stopped at {RecordingPlayer.Clock(_player.Deck.Time)}" : "");
            row.Back.color = picked ? Palette.Picked : Palette.Raised;
            row.Mark.enabled = picked;
            row.Name.color = picked || plays ? Palette.Text : Palette.Soft;
            row.State.color = plays ? Palette.Accent : Palette.Soft;
            if (row.Sign != null) row.Sign.color = plays || picked ? Palette.Accent : Palette.Soft;
        }
        _listScroll.SetHeight(ListHigh);
    }

    private Row NewRow(int at)
    {
        const float sign = 16f, state = 116f;
        Image back = PdaScreen.Box(_list, 0f, at * (RowHigh + RowGap), _wide, RowHigh, Palette.Raised);
        if (_screen.Skin.IsHandheld) _screen.Skin.Edge(back);
        _screen.Skin.Round(back);
        Transform on = back.transform;
        TextMeshProUGUI name = _screen.Text(on, 36f, 0f, _wide - 36f - state - 14f, RowHigh, 14.5f, Palette.Soft, TextAlignmentOptions.Left);
        name.overflowMode = TextOverflowModes.Ellipsis;
        return new(back.rectTransform, back, PdaScreen.Box(on, 0f, 0f, 2.5f, RowHigh, Palette.Accent), AppsView.Sign(on, AppSign.Player, 11f, (RowHigh - sign) / 2f, sign, Palette.Soft), name,
            _screen.Text(on, _wide - state - 10f, 0f, state, RowHigh, 12.5f, Palette.Soft, TextAlignmentOptions.Right));
    }

    private void Light(int at)
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            Line line = _lines[i];
            line.Back.enabled = i == at;
            line.Text.color = i == at ? Palette.Text : Palette.Soft;
        }
    }

    private void Fill()
    {
        IReadOnlyList<SpokenLine> said = _shown!;
        float top = 0f, room = _wide - 16f;
        for (int i = 0; i < Math.Max(said.Count, _lines.Count); i++)
        {
            if (i >= _lines.Count) _lines.Add(NewLine(room));
            Line line = _lines[i];
            line.Root.gameObject.SetActive(i < said.Count);
            if (i >= said.Count) continue;
            // Only where somebody else speaks than before.
            bool named = said[i].Speaker.Length > 0 && (i == 0 || said[i - 1].Speaker != said[i].Speaker);
            PdaScreen.Set(line.Speaker, named ? said[i].Speaker : "");
            PdaScreen.Set(line.Text, said[i].Text);
            float high = line.Text.GetPreferredValues(said[i].Text, room, 0f).y, y = Around + (named ? SpeakerHigh : 0f);
            line.Text.rectTransform.anchoredPosition = new Vector2(8f, -y);
            line.Text.rectTransform.sizeDelta = new Vector2(room, high);
            (line.Top, line.High) = (top, y + high + Around);
            line.Root.anchoredPosition = new Vector2(0f, -top);
            line.Back.rectTransform.sizeDelta = new Vector2(_wide, line.High);
            top += line.High + Gap;
        }
        _all = said.Count == 0 ? 0f : top - Gap + Side;
        _scroll.SetHeight(_all);
        _scroll.To(0f);
    }

    private Line NewLine(float room)
    {
        RectTransform root = PdaScreen.Place(_content, 0f, 0f, _wide, 10f);
        Image back = PdaScreen.Box(root, 0f, 0f, _wide, 10f, Palette.Picked);
        TextMeshProUGUI text = _screen.Text(root, 8f, Around, room, 10f, 13f, Palette.Soft, TextAlignmentOptions.TopLeft);
        text.textWrappingMode = TextWrappingModes.Normal;
        return new(root, back, _screen.Text(root, 8f, Around - 1f, room, SpeakerHigh, 11.5f, Palette.Accent, TextAlignmentOptions.Left), text);
    }
}
