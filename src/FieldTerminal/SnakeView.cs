using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The game from the drive with Snake, see SnakeApp. Above are the points and the best ones, below the field, and over the field its menus. The snake is
/// made of discs and boxes, see SnakePicture, and each keeps its place on the page, so that only what has moved is laid out again.
/// </summary>
internal sealed class SnakeView
{
    private sealed record Line(Image Back, Image Mark, TextMeshProUGUI Name) { public bool Over; }

    private sealed class Piece { public required RawImage Image; public required RectTransform Place; public SnakePart Drawn; }

    /// <summary>One spot, which is repeated along the snake.</summary>
    internal static Texture2D? Spot;

    private static readonly Rect DiscMiddle = new(AppsView.DiscPart.x + AppsView.DiscPart.width * 0.48f, AppsView.DiscPart.y + AppsView.DiscPart.height * 0.48f, AppsView.DiscPart.width * 0.04f, AppsView.DiscPart.height * 0.04f);

    private const int MostLines = 3, Ready = 56; // so many pieces are there from the start: making them during a game would take time
    // An app has its own colours, whatever the theme is.
    private static readonly int[] Inks = [0x17251B, 0x1A2A1F, 0x8A5A3C, 0x6CC24A, 0x93DB6E, 0xF4F7EE, 0x10180F, 0xE5484D, 0xE23B32, 0x4C8F3A, 0xF7A8A0, 0xF2B92C];

    private readonly PdaScreen _screen;
    private readonly SnakeApp _app;
    private readonly Func<bool> _held;
    private readonly Action<SnakeCue> _sound;
    private readonly SnakeLayout _at;
    private readonly RectTransform _field, _card;
    private readonly Image[] _walls;
    private readonly TextMeshProUGUI _points, _best, _count, _title, _below;
    private readonly GameObject _pause;
    private readonly List<Line> _lines = [];
    private readonly List<Piece> _pieces = [];
    private readonly List<SnakePart> _parts = [];
    private readonly Color[] _colours = [.. Inks.Select(Palette.Seen)];
    private float _time, _wait;
    private (SnakeStage, int, int, int, int, SnakeSpeed, bool, int)? _state;
    private float _drawn = -1f;

    public GameObject Page { get; }
    /// <summary>The keys steer the snake.</summary>
    public bool Steers => _app.Steers;
    public SnakeStage Stage => _app.Stage;

    /// <param name="left">Of the window on the page, as top.</param>
    /// <param name="shown">Whether the game is open.</param>
    /// <param name="held">The keys and the pointer reach it now.</param>
    public SnakeView(PdaScreen screen, RectTransform panel, float left, float top, float wide, float high, SnakeApp app, Func<bool> shown, Func<bool> held, Action<SnakeCue> sound)
    {
        (_screen, _app, _held, _sound, _at) = (screen, app, held, sound, new SnakeLayout(wide, high));
        app.Read();
        Page = panel.gameObject;
        Skin skin = screen.Skin;
        float x = _at.FieldX, y = _at.FieldY, across = _at.FieldWide, down = _at.FieldHigh;
        _points = screen.Text(panel, x, 3f, across / 2f - 16f, SnakeLayout.Head - 4f, 15f, Palette.Text, TextAlignmentOptions.Left);
        _best = screen.Text(panel, x + across / 2f, 3f, across / 2f - 26f, SnakeLayout.Head - 4f, 13f, Palette.Soft, TextAlignmentOptions.Right);
        RectTransform pause = PdaScreen.Place(panel, x + across - 18f, 5f, 18f, 18f);
        _pause = pause.gameObject;
        foreach (float at in (float[])[4f, 11f]) PdaScreen.Box(pause, at, 3f, 3.5f, 12f, Palette.Soft);

        const float wall = 2f;
        _walls = [PdaScreen.Box(panel, x - wall, y - wall, across + 2f * wall, wall, Palette.Line), PdaScreen.Box(panel, x - wall, y + down, across + 2f * wall, wall, Palette.Line),
            PdaScreen.Box(panel, x - wall, y, wall, down, Palette.Line), PdaScreen.Box(panel, x + across, y, wall, down, Palette.Line)];
        _field = PdaScreen.Place(panel, x, y, across, down);
        _field.gameObject.AddComponent<RectMask2D>();
        SnakePicture.Field(_parts);
        foreach (SnakePart part in _parts) PdaScreen.Box(_field, part.X * _at.Cell, part.Y * _at.Cell, part.Wide * _at.Cell, part.High * _at.Cell, _colours[(int)part.Ink]);

        while (_pieces.Count < Ready) _pieces.Add(NewPiece());
        _count = screen.Text(panel, x, y, across, down, 64f, _colours[(int)SnakeInk.Eye], TextAlignmentOptions.Center);
        Image card = PdaScreen.Box(panel, _at.MenuX, y, SnakeLayout.MenuWide, 10f, Palette.Panel);
        _card = card.rectTransform;
        skin.Round(card);
        _title = screen.Text(_card, 0f, SnakeLayout.Around, SnakeLayout.MenuWide, SnakeLayout.TitleHigh, 20f, Palette.Text, TextAlignmentOptions.Center);
        _below = screen.Text(_card, 0f, SnakeLayout.Around + SnakeLayout.TitleHigh - 2f, SnakeLayout.MenuWide, SnakeLayout.BelowHigh - 2f, 12.5f, Palette.Soft, TextAlignmentOptions.Center);

        bool Playing() => shown() && _app.Steers;
        screen.Buttons.Add(new ScreenButton(() => "Snake, the field", left + x, top + y, across, down, Playing, () => { })
        {
            // Steering cannot wait for a thumb: it turns as soon as the button is down.
            Does = Deed.Click, Carry = (px, py, seconds) => { if (seconds <= 0f) _app.Tap((px - left - x) / _at.Cell, (py - top - y) / _at.Cell); },
        });
        screen.Buttons.Add(new ScreenButton(() => "Snake, pause", left + x + across - 24f, top, 28f, SnakeLayout.Head, Playing, () => { _app.Pause(); Fill(); }));
        for (int i = 0; i < MostLines; i++)
        {
            int n = i;
            Image back = PdaScreen.Box(_card, SnakeLayout.Around, SnakeLayout.LineY(i), SnakeLayout.MenuWide - 2f * SnakeLayout.Around, SnakeLayout.LineHigh, Palette.Raised);
            if (skin.IsHandheld) skin.Edge(back);
            skin.Round(back);
            var line = new Line(back, PdaScreen.Box(back.transform, 0f, 0f, 2.5f, SnakeLayout.LineHigh, Palette.Accent),
                screen.Text(back.transform, 0f, 0f, SnakeLayout.MenuWide - 2f * SnakeLayout.Around, SnakeLayout.LineHigh, 14f, Palette.Soft, TextAlignmentOptions.Center));
            _lines.Add(line);
            var button = new ScreenButton(() => $"Snake, {_app.Lines.ElementAtOrDefault(n)}", 0f, 0f, SnakeLayout.MenuWide - 2f * SnakeLayout.Around, SnakeLayout.LineHigh, () => shown() && n < _app.LineCount, () => { _app.Pick(n); Press(); })
            { Hover = over => { line.Over = over; _state = null; Fill(); }, Points = () => { if (_app.Pick(n)) Fill(); } };
            _buttons.Add(button);
            screen.Buttons.Add(button);
        }
        (_left, _top) = (left, top);
        Fill();
    }

    private readonly List<ScreenButton> _buttons = [];
    private readonly float _left, _top;

    public string Where => _app.Steers ? $"playing, {_app.Points} points" : $"in the menu ({_app.Stage}), {_app.Lines.ElementAtOrDefault(_app.Picked)}";

    /// <summary>The OK key: it chooses in a menu, and stops a game.</summary>
    public void Press()
    {
        if (_app.Pause()) ActionLog.Did("Snake paused");
        else { _app.Choose(); ActionLog.Did($"Snake: {Where}"); }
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

    /// <summary>Every frame in which the app is open. True: something is different.</summary>
    public bool Update()
    {
        SnakeStage before = _app.Stage;
        float seconds = _app.StepTo(Time.time, _held(), out SnakeCue cue);
        if (cue != SnakeCue.None) _sound(cue);
        if (_app.Stage != before) ActionLog.Did($"Snake: {_app.Stage}, {_app.Points} points, {_app.Round?.Apples} apples{(cue == SnakeCue.Record ? ", a new best" : "")}");
        if (_app.Steers)
        {
            // The screen is not drawn more often than this, whatever the game's frame rate is.
            (_time, _wait) = (_time + seconds, _wait + seconds);
            if (_app.Stage == before && _wait < ScreenRefresh.Quick * 0.9f) return false;
            _wait = 0f;
        }
        return Fill() | _app.Steers;
    }

    /// <summary>The page is opened.</summary>
    public void Open() { _app.Read(); _state = null; _drawn = -1f; Fill(); }

    private bool Fill()
    {
        // What moves is drawn in every frame, and all else only when it is different.
        float drawn = _app.Round == null ? 0f : _time + _app.Part;
        if (_app.Steers || drawn != _drawn || _state == null || _state.Value.Item1 != _app.Stage) Draw();
        _drawn = drawn;
        var state = (_app.Stage, _app.Picked, _app.Points, _app.Best, _app.Left, _app.Speed, _app.Walls, 0);
        if (_state == state) return false;
        _state = state;
        PdaScreen.Touched = true;
        PdaScreen.Set(_points, _app.Round == null ? "" : $"{_app.Points} points");
        PdaScreen.Set(_best, _app.Best > 0 && _app.Stage != SnakeStage.Menu ? $"Best {_app.Best}" : "");
        PdaScreen.Set(_count, _app.Left > 0 ? _app.Left.ToString() : "");
        if (_pause.activeSelf != _app.Steers) _pause.SetActive(_app.Steers);
        // A wall that is there is seen as one.
        foreach (Image wall in _walls) wall.color = _app.Walls ? _colours[(int)SnakeInk.Wall] : Palette.Line;

        IReadOnlyList<string> lines = _app.Lines;
        bool menu = lines.Count > 0;
        if (_card.gameObject.activeSelf != menu) _card.gameObject.SetActive(menu);
        if (!menu) return true;
        float y = _at.MenuY(lines.Count);
        _card.anchoredPosition = new Vector2(_at.MenuX, -y);
        _card.sizeDelta = new Vector2(SnakeLayout.MenuWide, SnakeLayout.MenuHigh(lines.Count));
        (string title, string below) = _app.Heading;
        PdaScreen.Set(_title, title);
        _title.color = _app.IsRecord && _app.Stage == SnakeStage.Over ? Palette.Accent : Palette.Text;
        _screen.Fit(_below, below, 12.5f, SnakeLayout.MenuWide - 12f, false);
        for (int i = 0; i < _lines.Count; i++)
        {
            Line line = _lines[i];
            bool there = i < lines.Count, picked = i == _app.Picked;
            if (line.Back.gameObject.activeSelf != there) line.Back.gameObject.SetActive(there);
            if (!there) continue;
            (_buttons[i].X, _buttons[i].Y) = (_left + _at.MenuX + SnakeLayout.Around, _top + y + SnakeLayout.LineY(i));
            line.Back.color = picked ? Palette.Picked : Palette.Raised;
            line.Mark.enabled = picked;
            line.Name.color = picked || line.Over ? Palette.Text : Palette.Soft;
            PdaScreen.Set(line.Name, lines[i]);
        }
        return true;
    }

    private void Draw()
    {
        _parts.Clear();
        if (_app.Round is { } round) SnakePicture.Draw(round, _app.Part, _time, _app.Stage == SnakeStage.Over && !round.IsWon, _parts);
        for (int i = 0; i < _parts.Count; i++)
        {
            SnakePart part = _parts[i];
            if (i == _pieces.Count) _pieces.Add(NewPiece());
            Piece piece = _pieces[i];
            if (piece.Drawn == part) continue;
            RawImage image = piece.Image;
            // Without its picture a row of spots would be a box.
            bool shows = part.Spots == 0 || Spot != null;
            if (image.enabled != shows) image.enabled = shows;
            if (piece.Drawn.Round != part.Round || piece.Drawn.Spots != part.Spots || piece.Drawn.Wide <= 0f || part.Spots > 0)
            {
                // A box is the middle of the disc: with one picture for all of them they are drawn in one go.
                Texture2D? picture = part.Spots > 0 ? Spot : AppsView.Pictures;
                if (image.texture != picture) image.texture = picture;
                image.uvRect = part.Round ? AppsView.DiscPart : part.Spots == 0 ? DiscMiddle : part.Wide > part.High ? new Rect(0f, 0f, Math.Max(1, part.Spots), 1f) : new Rect(0f, 0f, 1f, Math.Max(1, part.Spots));
            }
            if (piece.Drawn.Ink != part.Ink || piece.Drawn.Wide <= 0f) image.color = _colours[(int)part.Ink];
            piece.Place.anchoredPosition = new Vector2(part.X * _at.Cell, -part.Y * _at.Cell);
            if (piece.Drawn.Wide != part.Wide || piece.Drawn.High != part.High) piece.Place.sizeDelta = new Vector2(part.Wide * _at.Cell, part.High * _at.Cell);
            piece.Drawn = part;
        }
        for (int i = _parts.Count; i < _pieces.Count && _pieces[i].Drawn.Wide > 0f; i++) { _pieces[i].Image.enabled = false; _pieces[i].Drawn = default; }
    }

    private Piece NewPiece()
    {
        RectTransform place = PdaScreen.Place(_field, 0f, 0f, 1f, 1f);
        var image = place.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.enabled = false;
        return new Piece { Image = image, Place = place };
    }
}
