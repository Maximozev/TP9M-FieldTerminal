using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The pictures in icons.png, four in a row, in the order in which tools/screen/make_chrome.py draws them.</summary>
internal enum Icon { Up, Down, Left, Right, Plus, Minus, Me, Whole, Near, On, Off, Next, Previous, Check, Open }

/// <summary>What the page asks the PDA to do.</summary>
internal sealed class PdaActions
{
    public required Action<PdaPage> Open;
    public required Action<float> Zoom, ZoomTo;
    public required Action<float, float> Pan;
    public required Action Follow, Shoot, CloseCamera, Flash, CameraKind, Steady, Heat;
    public required Action<float> CameraZoom;
    /// <summary>For an update from a USB drive: its button was clicked, or the pointer came to it. True for Install.</summary>
    public Action<bool> AnswerUpdate = _ => { }, PickUpdate = _ => { };
    /// <summary>What the start-up screen says about the updates of this PDA, or nothing.</summary>
    public Func<string> Version = () => "";
    /// <summary>The games, which go on where they were when the page is made anew. Each app is only on a PDA with its update.</summary>
    public SnakeApp Snake = new(() => "", _ => { });
    public BlocksApp Blocks = new(() => "", _ => { });
    public Func<DriveUpdate, bool> Has = _ => false;
    /// <summary>The PDA is up and nothing else has its keys: else the game waits.</summary>
    public Func<bool> CanPlay = () => false;
    public Action<GameCue> GameSound = _ => { };
    public PdaPlayer Player = new();
}

/// <summary>A place on the page that can be clicked. The mouse is over it in units of the page, from the top left.</summary>
/// <param name="name">For the log.</param>
internal sealed class ScreenButton(Func<string> name, float x, float y, float width, float height, Func<bool> shown, Action press)
{
    public float X = x, Y = y, Width = width, Height = height;

    /// <summary>While it is held down: where, 0 to 1 across and down, and for how long since the last time.</summary>
    public Action<float, float, float>? Hold;
    /// <summary>The same with places on the whole page, also outside of it. For what can be carried away.</summary>
    public Action<float, float, float>? Carry;
    /// <summary>The mouse has let go of it. False: something came in between.</summary>
    public Action<bool>? Release;
    /// <summary>It stops when the mouse leaves it.</summary>
    public bool HoldsInside;
    public Action<bool>? Hover;
    /// <summary>The pointer moves on it. Not when it only comes to lie under a pointer that rests, such as with another page.</summary>
    public Action? Points;
    /// <summary>What it does: the thumb presses the button of the device that is for this.</summary>
    public Deed Does = Deed.Choose;

    public string Name => name();
    public bool Shown => shown();
    public void Press() => press();
    /// <summary>Only this part of it counts, from its upper left corner. Null: all of it.</summary>
    public Func<float, float, bool>? Shape;
    public bool Contains(float px, float py) => px >= X && px < X + Width && py >= Y && py < Y + Height && Shape?.Invoke(px - X, py - Y) != false;
    public void HoldAt(float px, float py, float seconds)
    {
        Carry?.Invoke(px, py, seconds);
        if (!HoldsInside || Contains(px, py)) Hold?.Invoke(Mathf.Clamp01((px - X) / Width), Mathf.Clamp01((py - Y) / Height), seconds);
    }
}

/// <summary>The bar beside the window: how far a list is scrolled, or how close the map is. It can be pulled.</summary>
internal sealed class SideBar
{
    private readonly Image _grip;
    private readonly float _y;
    private readonly ScreenButton _button;
    private float _height, _size = 1f;

    public SideBar(PdaScreen screen, Transform canvas, float x, float y, float width, float height, Action<float> to)
    {
        (_y, _height) = (y + 2f, height - 4f);
        Skin skin = screen.Skin;
        float inset = skin.IsHandheld ? 0.5f : 1.8f;
        Color rest = skin.IsHandheld ? Palette.Raised : Palette.Edge;
        _grip = PdaScreen.Box(canvas, x + inset, _y, width - 2f * inset, 10f, rest);
        if (skin.IsHandheld) skin.Edge(_grip);
        screen.Buttons.Add(_button = new ScreenButton(() => "bar beside the window", x - 2f, _y, width + 6f, _height, () => _size < 1f, () => { })
        {
            Does = Deed.Click,
            Hold = (_, down, _) => to(_size < 1f ? Mathf.Clamp01((down - _size / 2f) / (1f - _size)) : 0f),
            Hover = over => _grip.color = over ? skin.IsHandheld ? Palette.Edge : Palette.Accent : rest,
        });
    }

    /// <summary>For a bar beside a list that can have another length.</summary>
    public void Stretch(float height) => _button.Height = _height = Math.Max(1f, height - 4f);

    /// <param name="place">0: at the top, 1: at the bottom.</param>
    /// <param name="size">The part of everything that can be seen. 1: nothing to scroll.</param>
    public void Show(float place, float size)
    {
        _size = Mathf.Clamp(size, 0.06f, 1f);
        bool shown = _size < 1f;
        if (_grip.gameObject.activeSelf != shown) { Skin.Show(_grip, shown); PdaScreen.Touched = true; }
        if (!shown) return;
        RectTransform rect = _grip.rectTransform;
        rect.sizeDelta = new Vector2(rect.sizeDelta.x, _height * _size);
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -(_y + Mathf.Clamp01(place) * _height * (1f - _size)));
    }
}

/// <summary>The line of buttons under the tabs: switches with a dot, or parts of the page.</summary>
/// <param name="room">How wide all of them may be together: what is too much is taken from between the words first, then from the letters.</param>
/// <param name="when">Whether its page is open.</param>
internal sealed class SegmentBar(PdaScreen screen, Transform canvas, float x, float y, float height, float room, Func<bool>? when = null)
{
    /// <param name="On">Null: not a switch.</param>
    /// <param name="Active">The part that is shown.</param>
    public readonly record struct Item(string Text, bool? On, bool Active, Action Press);

    private sealed class Segment
    {
        public required RectTransform Root;
        public required Image Back, Line;
        public required RawImage? Dot;
        public required TextMeshProUGUI Text;
        public required ScreenButton Button;
        public Item Item;
        public bool Over, Shown;
        public float Wide;
    }

    private const float Size = 11.5f, Gap = 2.5f, Pad = 14f, LeastPad = 6f;
    private readonly List<Segment> _all = [];
    private string _state = "-";

    /// <summary>Where the last button ends. 0 without any.</summary>
    public float End { get; private set; }
    /// <summary>They end at the right side of the room instead of beginning at the left.</summary>
    public bool AtRight { get; init; }

    public void Show(string page, params Item[] items)
    {
        string state = page + string.Concat(items.Select(i => $"|{i.Text}{i.On}{i.Active}"));
        if (state == _state) return;
        _state = state;
        PdaScreen.Touched = true;
        while (_all.Count < items.Length) _all.Add(New());
        float words = 0f, rest = 0f;
        for (int i = 0; i < items.Length; i++)
        {
            TextMeshProUGUI text = _all[i].Text;
            text.fontSize = Size * screen.Skin.LetterSize;
            words += _all[i].Wide = text.GetPreferredValues(items[i].Text).x;
            rest += (items[i].On == null ? 0f : 11f) + Gap;
        }
        rest -= Gap;
        float pad = Mathf.Clamp((room - words - rest) / Math.Max(1, items.Length), LeastPad, Pad), letters = Mathf.Clamp((room - rest - items.Length * pad) / Math.Max(1f, words), 0.6f, 1f);
        float at = x;
        if (AtRight) at += room - rest - items.Sum(_ => pad) - Enumerable.Range(0, items.Length).Sum(i => pad < Pad ? _all[i].Wide * letters : Mathf.Round(_all[i].Wide));
        for (int i = 0; i < _all.Count; i++)
        {
            Segment s = _all[i];
            s.Shown = i < items.Length;
            s.Root.gameObject.SetActive(s.Shown);
            if (!s.Shown) continue;
            s.Item = items[i];
            PdaScreen.Set(s.Text, items[i].Text);
            float dot = items[i].On == null ? 0f : 11f, wide = (pad < Pad ? s.Wide * letters : Mathf.Round(s.Wide)) + dot + pad;
            s.Text.fontSize = Size * screen.Skin.LetterSize * letters;
            if (s.Dot != null)
            {
                s.Dot.enabled = items[i].On != null;
                PdaScreen.SetIcon(s.Dot, items[i].On == true ? Icon.On : Icon.Off);
            }
            s.Root.anchoredPosition = new Vector2(at, -y);
            s.Back.rectTransform.sizeDelta = new Vector2(wide, height);
            s.Line.rectTransform.sizeDelta = new Vector2(wide, 1.2f);
            s.Line.enabled = items[i].Active && !screen.Skin.Inverse;
            s.Text.rectTransform.anchoredPosition = new Vector2(pad / 2f + dot, 0f);
            (s.Button.X, s.Button.Width) = (at, wide);
            Colour(s);
            at += wide + Gap;
        }
        End = items.Length > 0 ? at - Gap : 0f;
    }

    private void Colour(Segment s)
    {
        bool lit = s.Item.Active || s.Item.On == true, block = s.Item.Active && screen.Skin.Inverse;
        s.Text.color = block ? Palette.Ink : s.Over || lit ? Palette.Text : Palette.Ash;
        s.Back.color = block ? Palette.Accent : s.Over || screen.Skin.IsHandheld ? Palette.Raised : Palette.Panel;
        if (s.Dot != null) s.Dot.color = s.Item.On == true ? Palette.Accent : Palette.Ash;
    }

    private Segment New()
    {
        RectTransform root = PdaScreen.Place(canvas, x, y, 10f, height);
        Segment? segment = null;
        var button = new ScreenButton(() => $"{segment!.Item.Text}{(segment.Item.On is { } on ? on ? ", was on" : ", was off" : "")}", x, y, 10f, height, () => segment!.Shown && when?.Invoke() != false, () => segment!.Item.Press()) { Hover = over => { segment!.Over = over; Colour(segment); } };
        segment = new Segment
        {
            Root = root, Button = button, Back = PdaScreen.Box(root, 0f, 0f, 10f, height, Palette.Panel), Line = PdaScreen.Box(root, 0f, height - 1.2f, 10f, 1.2f, Palette.Accent),
            Dot = PdaScreen.Sign(root, Icon.Off, 4.5f, height / 2f - 5f, 10f, Palette.Ash), Text = screen.Text(root, 7f, 0f, 160f, height, Size, Palette.Ash, TextAlignmentOptions.Left),
        };
        if (screen.Skin.IsHandheld) screen.Skin.Edge(segment.Back);
        screen.Skin.Round(segment.Back, null, 4f);
        screen.Buttons.Add(button);
        return segment;
    }
}

/// <summary>The buttons in the corner of the map: move, zoom, back to the player.</summary>
internal sealed class MapPad
{
    private const float Cell = 15.5f, Gap = 1f, Speed = 130f, Step = 8f;
    public const float Size = 3f * Cell + 2f * Gap;

    private readonly RectTransform _root;
    private readonly RawImage? _me;
    private readonly GameObject _layers;
    private bool _shown = true;

    /// <param name="layers">What the wide button above them does.</param>
    public MapPad(PdaScreen screen, Transform canvas, float x, float y, PdaActions actions, Action layers)
    {
        _root = PdaScreen.Place(canvas, x, y, Size, Size);
        RawImage? Key(int column, int row, Icon icon, Deed does, Action press, Action<float, float, float>? hold = null)
        {
            float left = column * (Cell + Gap), top = row * (Cell + Gap);
            Image back = PdaScreen.Box(_root, left, top, Cell, Cell, Faint(Palette.Case));
            screen.Skin.Edge(back);
            RawImage? sign = PdaScreen.Sign(_root, icon, left + 2.5f, top + 2.5f, Cell - 5f, Palette.Text);
            screen.Buttons.Add(new ScreenButton(() => $"map button {icon}", x + left, y + top, Cell + Gap, Cell + Gap, () => _shown, press) { Does = does, Hold = hold, HoldsInside = true, Hover = over => back.color = over ? Palette.Raised : Faint(Palette.Case) });
            return sign;
        }
        Image wide = PdaScreen.Box(_root, 0f, -Cell - Gap, Size, Cell, Faint(Palette.Case));
        _layers = wide.gameObject;
        screen.Skin.Edge(wide);
        screen.Fit(screen.Text(wide.transform, 0f, 0f, Size, Cell, 11f, Palette.Text, TextAlignmentOptions.Center), "Layers", 11f, Size - 5f, false);
        screen.Buttons.Add(new ScreenButton(() => "map button Layers", x, y - Cell - Gap, Size, Cell + Gap, () => _shown && Plugin.Settings.LayersList.Value, layers) { Does = Deed.Layers, Hover = over => wide.color = over ? Palette.Raised : Faint(Palette.Case) });
        void Way(int column, int row, Icon icon, float right, float up) => Key(column, row, icon, up > 0f ? Deed.Up : up < 0f ? Deed.Down : right > 0f ? Deed.Right : Deed.Left, () => actions.Pan(right * Step, up * Step), (_, _, dt) => actions.Pan(right * Speed * dt, up * Speed * dt));
        Key(0, 0, Icon.Whole, Deed.ZoomOut, () => actions.ZoomTo(0f));
        Way(1, 0, Icon.Up, 0f, 1f);
        Key(2, 0, Icon.Plus, Deed.ZoomIn, () => actions.Zoom(1.5f));
        Way(0, 1, Icon.Left, -1f, 0f);
        _me = Key(1, 1, Icon.Me, Deed.Follow, () => actions.Follow());
        Way(2, 1, Icon.Right, 1f, 0f);
        Key(0, 2, Icon.Near, Deed.ZoomIn, () => actions.ZoomTo(0.75f));
        Way(1, 2, Icon.Down, 0f, -1f);
        Key(2, 2, Icon.Minus, Deed.ZoomOut, () => actions.Zoom(-1.5f));
    }

    private static Color Faint(Color c) => new(c.r, c.g, c.b, 0.85f);

    public void Show(bool shown, bool moved)
    {
        if (_shown != shown) { _root.gameObject.SetActive(_shown = shown); PdaScreen.Touched = true; }
        if (_layers.activeSelf != Plugin.Settings.LayersList.Value) { _layers.SetActive(!_layers.activeSelf); PdaScreen.Touched = true; }
        if (_me != null) _me.color = moved ? Palette.Text : Palette.Accent; // lit while the map follows the player
    }
}
