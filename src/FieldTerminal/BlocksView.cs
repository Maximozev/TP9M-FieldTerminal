using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The game from the drive with Falling Blocks, see BlocksApp. The field and the next piece are one small picture, see BlocksPicture: it goes to the graphics card only when
/// a piece has moved, and the page has two images to lay out, however full the field is.
/// </summary>
internal sealed class BlocksView : GameView
{
    // It is kept: the page is made anew with every other theme, and the picture is the same size in all of them.
    private static Texture2D? _texture;

    private readonly BlocksApp _app;
    private readonly BlocksLayout _at;
    private readonly BlocksPicture _picture;
    private readonly RawImage _next;
    private readonly TextMeshProUGUI _points, _best, _level, _lines;
    private float _carried;
    private int _nextKind = -2; // -1: none is shown
    private bool _beside;

    public BlocksView(PdaScreen screen, RectTransform panel, float left, float top, float wide, float high, BlocksApp app, Func<bool> shown, Func<bool> held, Action<GameCue> sound)
        : base(screen, panel, left, top, app, "Falling Blocks", shown, held, sound)
    {
        (_app, _at, _picture) = (app, new BlocksLayout(wide, high), new BlocksPicture(Seen));
        if (_texture == null)
        {
            _texture = new Texture2D(BlocksPicture.Wide, BlocksPicture.High, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, name = "PDA falling blocks" };
            Compat.FullSize.Keep(_texture);
        }
        MakeField(panel, _at.FieldX, _at.FieldY, _at.FieldWide, _at.FieldHigh);
        const float below = 2f / (BlocksRound.Rows + 2);
        NewImage(panel, _at.FieldX, _at.FieldY, _at.FieldWide, _at.FieldHigh).uvRect = new Rect(0f, below, 1f, 1f - below);

        float side = _at.SideWide, x = BlocksLayout.Gap, y = _at.FieldY;
        screen.Text(panel, x, y, side, 16f, 12.5f, Palette.Soft, TextAlignmentOptions.Right).text = "Points";
        _points = screen.Text(panel, x, y + 15f, side, 26f, 21f, Palette.Text, TextAlignmentOptions.Right);
        _best = screen.Text(panel, x, y + 41f, side, 16f, 12.5f, Palette.Soft, TextAlignmentOptions.Right);
        _level = screen.Text(panel, x, y + _at.FieldHigh - 38f, side, 18f, 14f, Palette.Text, TextAlignmentOptions.Right);
        _lines = screen.Text(panel, x, y + _at.FieldHigh - 19f, side, 18f, 14f, Palette.Text, TextAlignmentOptions.Right);
        screen.Text(panel, _at.RightX, y, side - 24f, 16f, 12.5f, Palette.Soft, TextAlignmentOptions.Left).text = "Next";
        _next = NewImage(panel, _at.RightX, y + 20f, 1f, 1f);
        MakePause(panel, _at.RightX + side - 14f, y);
        MakeMenu(panel);
    }

    private static uint Seen(int rgb)
    {
        Color32 c = Palette.Seen(rgb);
        return (uint)(c.r | c.g << 8 | c.b << 16 | 255 << 24);
    }

    private static RawImage NewImage(RectTransform on, float x, float y, float wide, float high)
    {
        var image = PdaScreen.Place(on, x, y, wide, high).gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.texture = _texture;
        return image;
    }

    protected override int Tells => _app.Round == null ? -1 : _app.Round.Lines;

    protected override void Tell()
    {
        bool plays = _app.Round != null;
        PdaScreen.Set(_points, _app.Points.ToString());
        PdaScreen.Set(_best, _app.Best > 0 ? $"Best {_app.Best}" : "");
        PdaScreen.Set(_level, plays ? $"Level {_app.Level}" : "");
        PdaScreen.Set(_lines, plays ? $"Rows {_app.Round!.Lines}" : "");
    }

    protected override bool Draw(float seconds, bool again)
    {
        if (again) _picture.Forget(); // another page may have drawn into the same texture
        if (!_picture.Draw(_app.Round, _app.Part, _app.Shadow)) return false;
        unsafe { fixed (uint* from = _picture.Pixels) _texture!.LoadRawTextureData((nint)from, _picture.Pixels.Length * 4); }
        _texture!.Apply(false, false);
        int next = _app.Round?.Next ?? -1;
        if (next == _nextKind) return true;
        _nextKind = next;
        _next.enabled = next >= 0;
        if (next < 0) return true;
        (int wide, int high) = BlocksPicture.NextSize(next);
        float cell = _at.Cell, across = 1f / BlocksRound.Columns, down = 1f / (BlocksRound.Rows + 2);
        _next.uvRect = new Rect(0f, (2 - high) * down, wide * across, high * down);
        _next.rectTransform.sizeDelta = new Vector2(wide * cell, high * cell);
        return true;
    }

    /// <summary>A click beside the piece moves it, and as long as the button is down it follows the pointer.</summary>
    protected override void Click(float x, float y, float seconds)
    {
        (x, y) = (x / _at.Cell, y / _at.Cell);
        if (seconds <= 0f) { int was = _app.Round?.X ?? 0; _app.Tap(x, y); (_carried, _beside) = (0f, _app.Round != null && _app.Round.X != was && Math.Abs(_app.Round.X - was) == 1); return; }
        if (!_beside) return;
        _carried += seconds;
        if (_carried < BlocksApp.Waits) return;
        _carried -= BlocksApp.Again;
        _app.Follow(x);
    }
}
