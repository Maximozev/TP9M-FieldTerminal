using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The game from the drive with Snake, see SnakeApp. Above are the points and the best ones, and below the field. The snake is
/// made of discs and boxes, see SnakePicture, and each keeps its place on the page, so that only what has moved is laid out again.
/// </summary>
internal sealed class SnakeView : GameView
{
    private sealed class Piece { public required RawImage Image; public required RectTransform Place; public SnakePart Drawn; }

    /// <summary>One spot, which is repeated along the snake.</summary>
    internal static Texture2D? Spot;

    private static readonly Rect DiscMiddle = new(AppsView.DiscPart.x + AppsView.DiscPart.width * 0.48f, AppsView.DiscPart.y + AppsView.DiscPart.height * 0.48f, AppsView.DiscPart.width * 0.04f, AppsView.DiscPart.height * 0.04f);

    private const int Ready = 56; // so many pieces are there from the start: making them during a game would take time
    // An app has its own colours, whatever the theme is.
    private static readonly int[] Inks = [0x17251B, 0x1A2A1F, 0x8A5A3C, 0x6CC24A, 0x93DB6E, 0xF4F7EE, 0x10180F, 0xE5484D, 0xE23B32, 0x4C8F3A, 0xF7A8A0, 0xF2B92C];

    private readonly SnakeApp _app;
    private readonly SnakeLayout _at;
    private readonly RectTransform _field;
    private readonly Image[] _walls;
    private readonly TextMeshProUGUI _points, _best;
    private readonly List<Piece> _pieces = [];
    private readonly List<SnakePart> _parts = [];
    private readonly Color[] _colours = [.. Inks.Select(Palette.Seen)];
    private float _time, _wait;

    public SnakeView(PdaScreen screen, RectTransform panel, float left, float top, float wide, float high, SnakeApp app, Func<bool> shown, Func<bool> held, Action<GameCue> sound)
        : base(screen, panel, left, top, app, "Snake", shown, held, sound)
    {
        (_app, _at) = (app, new SnakeLayout(wide, high));
        float x = _at.FieldX, y = _at.FieldY, across = _at.FieldWide, down = _at.FieldHigh;
        _points = screen.Text(panel, x, 3f, across / 2f - 16f, SnakeLayout.Head - 4f, 15f, Palette.Text, TextAlignmentOptions.Left);
        _best = screen.Text(panel, x + across / 2f, 3f, across / 2f - 26f, SnakeLayout.Head - 4f, 13f, Palette.Soft, TextAlignmentOptions.Right);
        MakePause(panel, x + across - 18f, 5f);
        _walls = MakeField(panel, x, y, across, down);
        _field = PdaScreen.Place(panel, x, y, across, down);
        _field.gameObject.AddComponent<RectMask2D>();
        SnakePicture.Field(_parts);
        foreach (SnakePart part in _parts) PdaScreen.Box(_field, part.X * _at.Cell, part.Y * _at.Cell, part.Wide * _at.Cell, part.High * _at.Cell, _colours[(int)part.Ink]);

        while (_pieces.Count < Ready) _pieces.Add(NewPiece());
        MakeMenu(panel);
    }

    protected override void Click(float x, float y, float seconds) { if (seconds <= 0f) _app.Tap(x / _at.Cell, y / _at.Cell); }

    protected override void Tell()
    {
        PdaScreen.Set(_points, _app.Round == null ? "" : $"{_app.Points} points");
        PdaScreen.Set(_best, _app.Best > 0 && _app.Stage != GameStage.Menu ? $"Best {_app.Best}" : "");
        // A wall that is there is seen as one.
        foreach (Image wall in _walls) wall.color = _app.Walls ? _colours[(int)SnakeInk.Wall] : Palette.Line;
    }

    protected override bool Draw(float seconds, bool again)
    {
        if (!_app.Steers && !again) return false; // nothing moves in the menus
        // The screen is not drawn more often than this, whatever the game's frame rate is.
        (_time, _wait) = (_time + seconds, _wait + seconds);
        if (!again && _wait < ScreenRefresh.Quick * 0.9f) return false;
        _wait = 0f;
        Draw();
        return true;
    }

    private void Draw()
    {
        _parts.Clear();
        if (_app.Round is { } round) SnakePicture.Draw(round, _app.Part, _time, _app.Stage == GameStage.Over && !round.IsWon, _parts);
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
