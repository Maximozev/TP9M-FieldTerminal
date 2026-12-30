using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The app that plays the recordings: a button, how far it is, and what is said. The words go along with it, and each can be clicked.</summary>
internal sealed class PlayerView
{
    private const float Side = 8f, Key = 34f, Left = Side + Key + 10f, Head = 52f, TimeWide = 92f, SpeakerHigh = 15f, Around = 5f, Gap = 2f;
    /// <summary>So long the page stays where the player has scrolled it.</summary>
    private const float Waits = 5f;

    private sealed record Line(RectTransform Root, Image Back, TextMeshProUGUI Speaker, TextMeshProUGUI Text) { public float Top, High; }

    private readonly PdaScreen _screen;
    private readonly PdaPlayer _player;
    private readonly RectTransform _content;
    private readonly PageScroll _scroll;
    private readonly GameObject _head;
    private readonly RawImage? _play;
    private readonly Image _back, _fill, _knob;
    private readonly Image[] _pause;
    private readonly TextMeshProUGUI _name, _time, _empty, _emptyHint;
    private readonly List<Line> _lines = [];
    private readonly float _wide, _bar, _view;
    private IReadOnlyList<SpokenLine>? _shown;
    private (Recording?, int, int, bool, bool, int) _state;
    private float _drag = -1f, _until, _all, _clickY;
    private bool _over;

    public float Scrolled => _scroll.Place;
    public float Part => _scroll.Size;

    /// <param name="left">Of the window on the page, as top.</param>
    public PlayerView(PdaScreen screen, RectTransform panel, float left, float top, float wide, float high, PdaPlayer player, Func<bool> shown)
    {
        (_screen, _player, _wide, _bar, _view) = (screen, player, wide - 2f * Side, wide - Left - Side, high - Head);
        Skin skin = screen.Skin;
        RectTransform window = PdaScreen.Place(panel, 0f, Head, wide, _view);
        window.gameObject.AddComponent<RectMask2D>();
        _content = PdaScreen.Place(window, Side, 0f, _wide, 10f);
        _scroll = new PageScroll(_content, _view);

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
        screen.Buttons.Add(new ScreenButton(() => "player button", left + Side, top + Side, Key, Key, There, () => Press()) { Hover = over => { _over = over; Update(); } });
        screen.Buttons.Add(new ScreenButton(() => "player next", left + Left, top + 4f, _bar - TimeWide, 22f, () => There() && _player.Place.Of > 1, () => Next()));
        screen.Buttons.Add(new ScreenButton(() => "player bar", left + Left, top + 28f, _bar, 18f, There, () => { })
        {
            Does = Deed.Click, Hold = (x, _, _) => { _drag = x; Update(); },
            Release = done => { if (done && _drag >= 0f) { _player.To(_drag * _player.Deck.Length); _until = 0f; } _drag = -1f; Update(); },
        });
        screen.Buttons.Add(new ScreenButton(() => "player text", left, top + Head, wide, _view, There, () => { })
        {
            Does = Deed.Click, Carry = (_, y, seconds) => { if (seconds <= 0f) _clickY = y - top - Head; },
            Release = done => { if (done) Click(_clickY); },
        });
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

    /// <summary>The OK key, or the button.</summary>
    public void Press()
    {
        _until = 0f;
        _player.Toggle();
        Update();
    }

    /// <summary>The key to the right, or a click on the name: the next recording.</summary>
    public bool Next()
    {
        if (!_player.Next()) return false;
        _until = 0f;
        Update();
        return true;
    }

    public bool HasMore => _player.Place.Of > 1;

    /// <summary>The keys up and down: from line to line.</summary>
    public bool Move(int direction)
    {
        _until = 0f;
        if (_player.Deck.Lines.Count == 0 || !_player.Step(direction)) return false;
        Update();
        return true;
    }

    /// <summary>The wheel only moves the words.</summary>
    public bool Roll(int direction)
    {
        if (!_scroll.By(direction)) return false;
        _until = Time.time + Waits;
        return true;
    }

    public void ScrollTo(float part)
    {
        _scroll.To(part);
        _until = Time.time + Waits;
    }

    /// <summary>Every frame in which the page is shown and may have changed. True: it did.</summary>
    public bool Update()
    {
        RecordingPlayer deck = _player.Deck;
        bool there = deck.What != null;
        if (!ReferenceEquals(_shown, deck.Lines)) { _shown = deck.Lines; Fill(); _state = default; }
        float time = _drag >= 0f ? _drag * deck.Length : deck.Time;
        var state = (deck.What, (int)(time * 2f) * 2 + (there ? 1 : 0), deck.At, _player.IsOn, _over, _player.Place.Of);
        bool changed = state != _state;
        if (changed)
        {
            bool other = _state.Item3 != state.At || _state.Item1 != state.What;
            _state = state;
            PdaScreen.Touched = true;
            if (_head.activeSelf != there) _head.SetActive(there);
            _content.gameObject.SetActive(there);
            _empty.enabled = _emptyHint.enabled = !there;
            PdaScreen.Set(_name, deck.What == null ? "" : _player.Place is { Of: > 1 } place ? $"{place.At}/{place.Of}  {deck.What.Name}" : deck.What.Name);
            PdaScreen.Set(_time, $"{RecordingPlayer.Clock(time)} / {RecordingPlayer.Clock(deck.Length)}");
            float x = deck.Length > 0f ? _bar * Mathf.Clamp01(time / deck.Length) : 0f;
            _fill.rectTransform.sizeDelta = new Vector2(x, 5f);
            _knob.rectTransform.anchoredPosition = new Vector2(Left + Mathf.Clamp(x - 2f, 0f, _bar - 4f), -31f);
            _back.color = _over ? Palette.Text : Palette.Accent;
            if (_play != null) _play.enabled = !_player.IsOn;
            foreach (Image bar in _pause) bar.enabled = _player.IsOn;
            if (other) Light(deck.At);
        }
        if (there && Time.time >= _until && deck.At is >= 0 and var at && at < _lines.Count && _all > _view)
            _scroll.To((_lines[at].Top + _lines[at].High / 2f - _view / 2f) / (_all - _view));
        return _scroll.Update(Time.deltaTime) || changed;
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
