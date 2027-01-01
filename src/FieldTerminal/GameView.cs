using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// What every game on the PDA has on its page, see GameApp: the numbers over its field, the card with its menus, and what the keys and the pointer do there.
/// A game adds its field and what moves on it.
/// </summary>
internal abstract class GameView
{
    private sealed record Line(Image Back, Image Mark, TextMeshProUGUI Name, ScreenButton Button) { public bool Over; }

    private const int MostLines = 3;

    protected readonly PdaScreen Screen;
    protected readonly float Left, Top;
    private readonly GameApp _app;
    private readonly string _name;
    private readonly Func<bool> _shown, _held;
    private readonly Action<GameCue> _sound;
    private readonly List<Line> _lines = [];
    private Rect _field;
    private RectTransform _card = null!;
    private TextMeshProUGUI _count = null!, _title = null!, _below = null!;
    private GameObject _pause = null!;
    private (GameStage, int, int, int, int, int, int)? _state;

    public GameObject Page { get; }
    /// <summary>The keys steer the game.</summary>
    public bool Steers => _app.Steers;
    public GameStage Stage => _app.Stage;

    /// <param name="left">Of the window on the page, as top.</param>
    /// <param name="shown">Whether the game is open.</param>
    /// <param name="held">The keys and the pointer reach it now.</param>
    protected GameView(PdaScreen screen, RectTransform panel, float left, float top, GameApp app, string name, Func<bool> shown, Func<bool> held, Action<GameCue> sound)
    {
        (Screen, Left, Top, _app, _name, _shown, _held, _sound, Page) = (screen, left, top, app, name, shown, held, sound, panel.gameObject);
        app.Read();
    }

    // ---- what a game adds

    /// <summary>What moves. True: something is different.</summary>
    /// <param name="again">All of it, whatever it was before.</param>
    protected abstract bool Draw(float seconds, bool again);
    /// <summary>The numbers, only when one of them is another.</summary>
    protected abstract void Tell();
    /// <summary>What it tells beside the points, as one number.</summary>
    protected virtual int Tells => 0;
    protected abstract void Click(float x, float y, float seconds);

    // ---- its page

    protected bool IsShown => _shown();

    /// <summary>The frame around the field, and with that where the field is.</summary>
    protected Image[] MakeField(RectTransform panel, float x, float y, float across, float down)
    {
        _field = new Rect(x, y, across, down);
        const float wall = 2f;
        Screen.Buttons.Add(new ScreenButton(() => $"{_name}, the field", Left + x, Top + y, across, down, () => _shown() && _app.Steers, () => { })
        {
            // A game cannot wait for a thumb: it follows as soon as the button is down.
            Does = Deed.Click, Carry = (px, py, seconds) => Click(px - Left - x, py - Top - y, seconds),
        });
        return [PdaScreen.Box(panel, x - wall, y - wall, across + 2f * wall, wall, Palette.Line), PdaScreen.Box(panel, x - wall, y + down, across + 2f * wall, wall, Palette.Line),
            PdaScreen.Box(panel, x - wall, y, wall, down, Palette.Line), PdaScreen.Box(panel, x + across, y, wall, down, Palette.Line)];
    }

    protected void MakePause(RectTransform panel, float x, float y)
    {
        RectTransform pause = PdaScreen.Place(panel, x, y, 18f, 18f);
        _pause = pause.gameObject;
        foreach (float at in (float[])[4f, 11f]) PdaScreen.Box(pause, at, 3f, 3.5f, 12f, Palette.Soft);
        Screen.Buttons.Add(new ScreenButton(() => $"{_name}, pause", Left + x - 6f, Top + y - 5f, 28f, 26f, () => _shown() && _app.Steers, () => { _app.Pause(); Fill(); }));
    }

    /// <summary>The countdown and the menus. They come last, so they lie over the field.</summary>
    protected void MakeMenu(RectTransform panel)
    {
        Skin skin = Screen.Skin;
        const float wide = GameMenu.Wide - 2f * GameMenu.Around;
        _count = Screen.Text(panel, _field.x, _field.y, _field.width, _field.height, 64f, Palette.Seen(0xF4F7EE), TextAlignmentOptions.Center);
        Image card = PdaScreen.Box(panel, MenuX, _field.y, GameMenu.Wide, 10f, Palette.Panel);
        _card = card.rectTransform;
        skin.Round(card);
        _title = Screen.Text(_card, 0f, GameMenu.Around, GameMenu.Wide, GameMenu.TitleHigh, 20f, Palette.Text, TextAlignmentOptions.Center);
        _below = Screen.Text(_card, 0f, GameMenu.Around + GameMenu.TitleHigh - 2f, GameMenu.Wide, GameMenu.BelowHigh - 2f, 12.5f, Palette.Soft, TextAlignmentOptions.Center);
        for (int i = 0; i < MostLines; i++)
        {
            int n = i;
            Image back = PdaScreen.Box(_card, GameMenu.Around, GameMenu.LineY(i), wide, GameMenu.LineHigh, Palette.Raised);
            if (skin.IsHandheld) skin.Edge(back);
            skin.Round(back);
            var button = new ScreenButton(() => $"{_name}, {_app.Lines.ElementAtOrDefault(n)}", 0f, 0f, wide, GameMenu.LineHigh, () => _shown() && n < _app.LineCount, () => { _app.Pick(n); Press(); });
            var line = new Line(back, PdaScreen.Box(back.transform, 0f, 0f, 2.5f, GameMenu.LineHigh, Palette.Accent), Screen.Text(back.transform, 0f, 0f, wide, GameMenu.LineHigh, 14f, Palette.Soft, TextAlignmentOptions.Center), button);
            button.Hover = over => { line.Over = over; _state = null; Fill(); };
            button.Points = () => { if (_app.Pick(n)) Fill(); };
            _lines.Add(line);
            Screen.Buttons.Add(button);
        }
        Fill();
    }

    private float MenuX => _field.x + (_field.width - GameMenu.Wide) / 2f;

    // ---- keys and pointer

    public string Where => _app.Steers ? $"playing, {_app.Points} points" : $"in the menu ({_app.Stage}), {_app.Lines.ElementAtOrDefault(_app.Picked)}";

    /// <summary>The OK key: it chooses in a menu, and stops a game.</summary>
    public void Press()
    {
        if (_app.Pause()) ActionLog.Did($"{_name} paused");
        else { _app.Choose(); ActionLog.Did($"{_name}: {Where}"); }
        Fill();
    }

    /// <summary>One step back. False: out of the app.</summary>
    public bool Back()
    {
        bool stays = _app.Back();
        Fill();
        return stays;
    }

    public bool Move(int direction)
    {
        if (!_app.Pick(_app.Picked + direction)) return false;
        Fill();
        return true;
    }

    public bool Steer(SnakeWay way) => _app.Turn(way);
    public bool Throw() => _app.Throw();
    public void Hold(bool left, bool right, bool down) => _app.Hold(left, right, down);

    // ---- drawing

    /// <summary>Every frame in which the app is open. True: something is different.</summary>
    public bool Update()
    {
        GameStage before = _app.Stage;
        float seconds = _app.StepTo(Time.time, _held(), out GameCue cue);
        if (cue != GameCue.None) _sound(cue);
        if (_app.Stage != before) ActionLog.Did($"{_name}: {_app.Stage}, {_app.Points} points{(cue == GameCue.Record ? ", a new best" : "")}");
        return Draw(seconds, _app.Stage != before) | Fill();
    }

    /// <summary>The page is opened.</summary>
    public void Open() { _app.Read(); _state = null; Fill(); }

    private bool Fill()
    {
        var state = (_app.Stage, _app.Picked, _app.Points, _app.Best, _app.Left, _app.Switches, Tells);
        if (_state == state) return false;
        bool other = _state == null || _state.Value.Item1 != _app.Stage;
        _state = state;
        if (other) Draw(0f, true);
        PdaScreen.Touched = true;
        Tell();
        PdaScreen.Set(_count, _app.Left switch { 1 => "1", 2 => "2", 3 => "3", _ => "" });
        if (_pause.activeSelf != _app.Steers) _pause.SetActive(_app.Steers);
        bool menu = _app.LineCount > 0;
        if (_card.gameObject.activeSelf != menu) _card.gameObject.SetActive(menu);
        if (!menu) return true;
        IReadOnlyList<string> lines = _app.Lines;
        float high = GameMenu.High(lines.Count), y = _field.y + (_field.height - high) / 2f;
        _card.anchoredPosition = new Vector2(MenuX, -y);
        _card.sizeDelta = new Vector2(GameMenu.Wide, high);
        (string title, string below) = _app.Heading;
        PdaScreen.Set(_title, title);
        _title.color = _app.IsRecord && _app.Stage == GameStage.Over ? Palette.Accent : Palette.Text;
        Screen.Fit(_below, below, 12.5f, GameMenu.Wide - 12f, false);
        for (int i = 0; i < _lines.Count; i++)
        {
            Line line = _lines[i];
            bool there = i < lines.Count, picked = i == _app.Picked;
            if (line.Back.gameObject.activeSelf != there) line.Back.gameObject.SetActive(there);
            if (!there) continue;
            (line.Button.X, line.Button.Y) = (Left + MenuX + GameMenu.Around, Top + y + GameMenu.LineY(i));
            line.Back.color = picked ? Palette.Picked : Palette.Raised;
            line.Mark.enabled = picked;
            line.Name.color = picked || line.Over ? Palette.Text : Palette.Soft;
            PdaScreen.Set(line.Name, lines[i]);
        }
        return true;
    }
}
