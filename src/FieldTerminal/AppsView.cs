using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The pictures in apps.png, in this order. The first ten belong to the sections of the settings.</summary>
internal enum AppSign { Camera, Light, Look, Screen, Hold, Sound, Weather, Mouse, Map, Reset, Gear, Disc, Ring, Pin, Cross, Player, Snake, Blocks, Games }

/// <summary>
/// The fifth page. First the apps: round signs that the player pins and arranges. Behind one of them are the settings: a list of their
/// sections, with the mouse on top, and behind each its lines, see SettingsView. Another one is the player for recordings, see PlayerView, and one may be a game, see GameView.
/// </summary>
internal sealed class AppsView
{
    private const float Side = 8f, Edge = 6f, Gap = 4f, BadgeSize = 15f;
    private const int MostSections = 12;
    internal static Texture2D? Pictures;

    /// <summary>With the original colours each has its own. With a theme they are shades of that one's.</summary>
    private static readonly int[] Colours = [0x46566A, 0xE0A21B, 0x8E5BD0, 0x2F7FE0, 0x1FA58F, 0xE0457B, 0x38A9D8, 0x5A5FD6, 0x3FA652, 0xD8483C, 0x7C838C];
    private const int PlayerColour = 0xC2571A, SnakeColour = 0x2E8B45, BlocksColour = 0x3D55B8, GamesColour = 0xA63D8F;

    private readonly record struct App(string Id, string Name, AppSign Sign, PdaOption? Line, string? Section);

    /// <summary>All that decides how an app looks, apart from where it is. Only what is different is drawn again: texts take the longest.</summary>
    private sealed record Look(App App, string Value, bool Off, bool Picked, bool Lifted, bool Goes, int Shade, PdaAppSize Size, int Colours, Color Accent);

    private sealed class Cell
    {
        public required RectTransform Root;
        public required RawImage? Ring, Disc, Sign, Badge, Cross;
        public required TextMeshProUGUI Name, Value;
        public required ScreenButton Button;
        public bool Over;
        public int Index;
        public Look? Drawn; // null: everything has to be drawn
        public float Glow; // of the ring
        public Vector2 NameSize; // as wide and high as its letters are
        public Color RingColour;
    }

    private sealed class Entry
    {
        public required Image Back, Mark;
        public required RawImage? Disc, Sign, Next;
        public required TextMeshProUGUI Name;
        public required ScreenButton Button;
        public bool Over;
    }

    private readonly PdaScreen _screen;
    private readonly Skin _skin;
    private readonly AppBoard _board;
    private readonly Action _changed;
    private readonly GameObject _lines, _playerPage; // the page of one section, and the one of the player
    private readonly PlayerView _player;
    private readonly RectTransform _home, _list;
    private readonly List<Cell> _cells = [];
    private readonly List<Entry> _entries = [];
    private readonly TextMeshProUGUI _hint, _mouseValue;
    private readonly Image _frame, _knob;
    private IReadOnlyList<PdaOption> _options;
    private List<App> _apps = [];
    private int _app, _entry, _first; // the picked app, the picked line of the list (0: the mouse), the first row of apps that is seen
    private float _seen; // the same row while the page glides there
    private (int, int, int) _fits; // the grid and the number of apps for which that row was right
    private IReadOnlyList<string>? _readFrom;
    private IReadOnlyList<PdaOption>? _readOf;
    // What the pointer does with an app. It is taken along once the pointer has moved, and before that a click opens it.
    private const float Slack = 5f, HoldsStill = 0.6f, ScrollEdge = 18f, ScrollAfter = 0.45f;
    private int _holds = -1;
    private bool _drags;
    private float _fromX, _fromY, _heldFor, _liftX, _liftY, _grabX, _grabY;
    // Where each app is drawn, from the top of the first row. One that has to make room, or was let go, slides to its place.
    private readonly Dictionary<string, Vector2> _drawn = [];
    private bool _slides, _fades;
    private float _atEdge;
    // The ring fades over from one app to the next. When it jumped, drivers that draw pictures between the game's own ones (Smooth Motion, frame
    // generation) took it for something that flies from one to the other, and for a moment the two apps ran into each other.
    private const float RingFades = 0.07f;
    private float _step;
    private float _keysX = float.NaN, _keysY; // where the pointer was then
    private bool _byKeys; // the last one was picked with the keys, so it has the ring without the pointer
    private readonly GameView _snake, _blocks;
    private (bool Snake, bool Blocks) _hasGames;
    private bool _inGames, _readGames, _readMouse; // the apps are the ones in Games, and _app and _first count among those
    private (int App, int First) _other; // the same for the apps that are not seen now
    private bool _fromHome; // the section was opened by an app of its own
    private string _state = "";

    public AppPlace Place { get; private set; }
    /// <summary>Round signs are seen: all apps, or the games.</summary>
    public bool IsGrid => Place is AppPlace.Home or AppPlace.Games;
    /// <summary>With more than one game they are together in an app of their own.</summary>
    private bool GamesTogether => _screen.HasSnake && _screen.HasBlocks;
    /// <summary>The apps can be moved and taken away.</summary>
    public bool IsArranging { get; private set; }

    internal static RawImage? Sign(Transform on, AppSign sign, float x, float y, float size, Color colour)
    {
        RawImage? image = PdaScreen.Picture(on, Pictures, x, y, size, size, colour);
        if (image != null) Set(image, sign);
        return image;
    }

    private static void Set(RawImage image, AppSign sign) => image.uvRect = new Rect((int)sign % 8 / 8f, 1f - ((int)sign / 8 + 1) / 3f, 1f / 8f, 1f / 3f);

    /// <summary>The disc in the pictures, as large as it is and without the edge around it.</summary>
    internal static Rect DiscPart { get; } = new((int)AppSign.Disc % 8 / 8f + 1f / 8f / 96f, 1f - ((int)AppSign.Disc / 8 + 1) / 3f + 1f / 3f / 96f, 94f / 96f / 8f, 94f / 96f / 3f);

    /// <param name="lines">What shows one section. It is there only while one is open.</param>
    /// <param name="page">Where the player is. The same goes for it.</param>
    /// <param name="shown">Whether the page is open.</param>
    /// <param name="before">The same page before it was made anew: what was open and picked stays so.</param>
    public AppsView(PdaScreen screen, RectTransform panel, GameObject lines, GameObject page, PlayerView player, GameView snake, GameView blocks, AppBoard board, IReadOnlyList<PdaOption> options, Func<bool> shown, Action changed, AppsView? before)
    {
        (_screen, _skin, _lines, _board, _options, _changed) = (screen, screen.Skin, lines, board, options, changed);
        (_playerPage, _player, _snake, _blocks) = (page, player, snake, blocks);
        if (before != null) (Place, _app, _entry, _first, _fromHome) = (before.Place, before._app, before._entry, before._first, before._fromHome);
        if (before != null) (_inGames, _other) = (before._inGames, before._other);
        if (before != null) player.Follow(before._player);
        _seen = _first;
        float wide = _skin.Wide, high = _skin.High;

        _home = PdaScreen.Place(panel, 0f, 0f, wide, high);
        _hint = screen.Note(_home, 0f, high - 38f, wide, 34f, 12f, Palette.Ash, TextAlignmentOptions.Center);
        (int columns, int rows) = AppGrid.Of(PdaAppSize.Small); // the most there can be
        for (int i = 0; i < columns * (rows + 1); i++) _cells.Add(NewCell(shown)); // while it glides, a part of one more row is seen

        _list = PdaScreen.Place(panel, 0f, 0f, wide, high);
        float line = (high - 2f * Edge - 5f * Gap) / 6f, half = (wide - 2f * Edge - Gap) / 2f;
        for (int i = 0; i <= MostSections; i++)
        {
            int n = i;
            float x = i == 0 ? Edge : Edge + (i - 1) % 2 * (half + Gap), y = i == 0 ? Edge : Edge + ((i - 1) / 2 + 1) * (line + Gap);
            _entries.Add(NewEntry(n, x, y, i == 0 ? wide - 2f * Edge : half, line, shown));
        }
        Transform mouse = _entries[0].Back.transform;
        float end = wide - 2f * Edge - 12f, middle = line / 2f;
        bool check = _skin.IsHandheld;
        _mouseValue = screen.Text(mouse, end - 76f, 0f, 40f, line, 13f, Palette.Soft, TextAlignmentOptions.Right);
        _frame = check ? PdaScreen.Box(mouse, end - 14f, middle - 7f, 14f, 14f, Palette.Ink) : PdaScreen.Box(mouse, end - 26f, middle - 6.5f, 26f, 13f, Palette.Line);
        _knob = check ? PdaScreen.Box(mouse, end - 11f, middle - 4f, 8f, 8f, Palette.Accent) : PdaScreen.Box(mouse, end - 24f, middle - 4.5f, 10f, 9f, Palette.Text);
        if (check) _skin.Edge(_frame, true);
        Go(Place);
    }

    private Cell NewCell(Func<bool> shown)
    {
        RectTransform root = PdaScreen.Place(_home, 0f, 0f, 10f, 10f);
        Cell cell = null!;
        var button = new ScreenButton(() => $"app {(cell.Index < _apps.Count ? _apps[cell.Index].Name : "")}", 0f, 0f, 10f, 10f, () => shown() && IsGrid && root.gameObject.activeSelf, () => { })
        {
            Shape = (x, y) => IsOn(cell, x, y),
            Does = Deed.Click, Carry = (x, y, seconds) => Hold(cell.Index, x - _skin.Left, y - _skin.Top, seconds), Release = LetGo,
            // The ring goes with the pointer. While they are arranged it stays on the one that was picked.
            // While the page glides it goes to the one that comes to lie under the pointer.
            Hover = over => { cell.Over = over; _byKeys = false; if (over && _seen != _first && !IsArranging && !_drags) _app = cell.Index; Fill(); },
            Points = () => { if (!IsArranging && !_drags && _app != cell.Index) { _app = cell.Index; Fill(); } },
        };
        cell = new Cell
        {
            Root = root, Button = button,
            Ring = Sign(root, AppSign.Ring, 0f, 0f, 10f, Palette.Text), Disc = Sign(root, AppSign.Disc, 0f, 0f, 10f, Palette.Raised), Sign = Sign(root, AppSign.Gear, 0f, 0f, 10f, Palette.Text),
            Value = _screen.Text(root, 0f, 0f, 10f, 10f, 13f, Palette.Text, TextAlignmentOptions.Center), Name = _screen.Text(root, 0f, 0f, 10f, 10f, 13f, Palette.Soft, TextAlignmentOptions.Top),
            Badge = Sign(root, AppSign.Disc, 0f, 0f, BadgeSize, Palette.Rust), Cross = Sign(root, AppSign.Cross, 0f, 0f, BadgeSize - 6f, Palette.Ink),
        };
        _screen.Buttons.Add(button);
        return cell;
    }

    /// <summary>The pointer is on the round sign or on the name below it. An app has more room than that, and it was picked from far away.</summary>
    private bool IsOn(Cell cell, float x, float y)
    {
        if (IsArranging) return true; // the cross reaches out of the sign
        // Only the part of a cell that is seen is its button.
        y += Math.Max(0f, _seen * _skin.High / Grid.Rows - cell.Index / Grid.Columns * _skin.High / Grid.Rows);
        float d = Disc, dx = x - (_skin.Wide - 2f * Side) / Grid.Columns / 2f, dy = y - TopOf - d / 2f, ring = d * 0.59f + 1f;
        return dx * dx + dy * dy <= ring * ring || dy > 0f && Math.Abs(dx) <= cell.NameSize.x / 2f + 2f && y <= -cell.Name.rectTransform.anchoredPosition.y + cell.NameSize.y + 1f;
    }

    /// <summary>The picked app has its ring. With the pointer only the one that it is on, or the page would look as if that one was meant.</summary>
    private bool RingShows => !Plugin.Settings.UsesPointer.Value || _byKeys || IsArranging || _drags;

    private Entry NewEntry(int n, float x, float y, float wide, float high, Func<bool> shown)
    {
        Image back = PdaScreen.Box(_list, x, y, wide, high, Palette.Raised);
        if (_skin.IsHandheld) _skin.Edge(back);
        Transform on = back.transform;
        _skin.Round(back);
        const float disc = 20f;
        Entry entry = null!;
        var button = new ScreenButton(() => n == 0 ? "mouse on the PDA" : $"settings {_screen.Options.Cursor.Sections.ElementAtOrDefault(n - 1)}", _skin.Left + x, _skin.Top + y, wide, high,
            () => shown() && Place == AppPlace.List && back.gameObject.activeSelf, () => { _entry = n; Press(); }) { Hover = over => { entry.Over = over; Fill(); }, Points = () => Enter(n) };
        entry = new Entry
        {
            Back = back, Button = button, Mark = PdaScreen.Box(on, 0f, 0f, 2.5f, high, Palette.Accent),
            Disc = Sign(on, AppSign.Disc, 9f, (high - disc) / 2f, disc, Palette.Raised), Sign = Sign(on, AppSign.Mouse, 9f + disc * 0.2f, (high - disc * 0.6f) / 2f, disc * 0.6f, Palette.Text),
            Name = _screen.Text(on, 37f, 0f, wide - 60f, high, 14f, Palette.Soft, TextAlignmentOptions.Left, n == 0 ? "Mouse pointer" : ""),
            Next = n == 0 ? null : PdaScreen.Sign(on, Icon.Next, wide - 20f, high / 2f - 6f, 12f, Palette.Ash),
        };
        _screen.Buttons.Add(button);
        return entry;
    }

    /// <summary>Another list of settings, such as with another map.</summary>
    public void Use(IReadOnlyList<PdaOption> options)
    {
        _options = options;
        _state = "";
        Fill();
    }

    // ---- where the player is

    /// <summary>What the line under the tabs says.</summary>
    public string Title => Place switch { AppPlace.Home => IsArranging ? "Arrange apps" : "Apps", AppPlace.List => "Settings", AppPlace.Player => _player.IsList ? AppNames.Player : "Recording", AppPlace.Snake => AppNames.Snake, AppPlace.Blocks => AppNames.Blocks, AppPlace.Games => IsArranging ? "Arrange games" : AppNames.Games, _ => _screen.Options.Cursor.Section };
    /// <summary>Where the way back leads. Null: nowhere.</summary>
    public string? Before => Place == AppPlace.Home ? null : InRecording ? AppNames.Player : Place is AppPlace.List or AppPlace.Player or AppPlace.Games || Game != null || _fromHome ? Game != null && GamesTogether ? AppNames.Games : "Apps" : "Settings";

    public string Where => Place switch
    {
        AppPlace.Home or AppPlace.Games => $"on the app {Picked?.Name}{(IsArranging ? ", arranging" : "")}", AppPlace.List => $"on the list, {(_entry == 0 ? "mouse" : Sections.ElementAtOrDefault(_entry - 1))}",
        AppPlace.Player => _player.IsList ? "on the list of recordings" : "on a recording",
        AppPlace.Snake or AppPlace.Blocks => Game!.Where,
        _ => $"on {_screen.Options.Cursor.Section} / {_screen.Options.Cursor.Selected.Name}",
    };

    private IReadOnlyList<string> Sections => _screen.Options.Cursor.Sections;
    private App? Picked => _app < _apps.Count ? _apps[_app] : null;

    private void Go(AppPlace place)
    {
        Place = place;
        IsArranging &= IsGrid;
        if (IsGrid && _inGames != (place == AppPlace.Games)) (_inGames, _app, _first, _other) = (!_inGames, _other.App, _other.First, (_app, _first));
        (_holds, _drags, _slides) = (-1, false, false);
        _drawn.Clear();
        (_seen, _fits) = (_first, default);
        _home.gameObject.SetActive(IsGrid);
        _list.gameObject.SetActive(place == AppPlace.List);
        foreach ((GameView game, AppPlace at) in ((GameView, AppPlace)[])[(_snake, AppPlace.Snake), (_blocks, AppPlace.Blocks)]) if (game.Page.activeSelf != (place == at)) game.Page.SetActive(place == at);
        Game?.Open();
        if (_lines.activeSelf != (place == AppPlace.Section)) _lines.SetActive(place == AppPlace.Section);
        if (_playerPage.activeSelf != (place == AppPlace.Player)) _playerPage.SetActive(place == AppPlace.Player);
        PdaScreen.Touched = true;
        _state = "";
        Fill();
    }

    /// <summary>The tab was pressed again.</summary>
    public void Home() { IsArranging = false; if (Place != AppPlace.Home) { ActionLog.Did("back to the apps"); Go(AppPlace.Home); } else Fill(); }

    /// <summary>Another page is open now.</summary>
    public void Rest() { (_holds, _drags, _seen) = (-1, false, _first); Arrange(false); }

    /// <summary>Straight to one section.</summary>
    public void Open(string section, bool fromHome = false)
    {
        _screen.Options.Cursor.Open(section);
        _entry = Sections.ToList().IndexOf(section) + 1;
        _fromHome = fromHome;
        Go(AppPlace.Section);
    }

    /// <param name="list">All recordings. Else the text of the one in the player.</param>
    public void OpenPlayer(bool list = true)
    {
        if (Place != AppPlace.Player) Go(AppPlace.Player);
        _player.Open(list);
    }

    private bool InRecording => Place == AppPlace.Player && !_player.IsList;

    public void Back()
    {
        if (Place == AppPlace.Home) return;
        if (Game is { } game && game.Back()) return;
        if (InRecording) _player.Open(true);
        else Go(Place is AppPlace.List or AppPlace.Player or AppPlace.Games || Game != null || _fromHome ? Game != null && GamesTogether ? AppPlace.Games : AppPlace.Home : AppPlace.List);
        ActionLog.Did($"back, {Where}");
    }

    /// <summary>Whether the key for going back has anything to do here, or it is the main screen.</summary>
    public bool HasBack => IsArranging || Place != AppPlace.Home;

    /// <summary>One step towards the main screen. Arranging ends first.</summary>
    public void StepBack() { if (IsArranging) Rest(); else Back(); }

    public void Arrange(bool on)
    {
        if (IsArranging == on) return;
        IsArranging = on && IsGrid;
        ActionLog.Did(IsArranging ? "arranging the apps" : "apps arranged");
        _state = "";
        Fill();
    }

    // ---- keys and wheel

    private PdaAppSize Size => AppGrid.Fitting(Plugin.Settings.AppSize.Value, _apps.Count);
    private (int Columns, int Rows) Grid => AppGrid.Of(Size);

    /// <summary>Whether a step to that side stays on this page. Else it goes to the page beside it.</summary>
    public bool Takes(int side) => Place != AppPlace.Home || IsArranging || side > 0 && _app + 1 < _apps.Count || side < 0 && _app % Grid.Columns > 0;

    /// <summary>The keys led here, so the picked app has its ring at once.</summary>
    public void ByKeys() => (_byKeys, _keysX) = (true, float.NaN);

    /// <summary>The pointer went from one place to another. Once it is used again, the ring that the keys have shown goes.</summary>
    public void PointerWent(float fromX, float fromY, float x, float y)
    {
        if (!_byKeys || !IsGrid) return;
        if (float.IsNaN(_keysX)) (_keysX, _keysY) = (fromX, fromY);
        if (Math.Abs(x - _keysX) + Math.Abs(y - _keysY) < Slack) return;
        _byKeys = false;
        Fill();
    }

    public bool Turn(int side)
    {
        ByKeys();
        if (Place == AppPlace.Games && side < 0 && !IsArranging && _app % Grid.Columns == 0) { Back(); return true; }
        if (IsGrid) return Step(side, 0);
        if (Place == AppPlace.Player && side > 0) return _player.Next();
        // The mouse is as wide as the whole list.
        if (Place is AppPlace.Section or AppPlace.Player or AppPlace.Snake or AppPlace.Blocks || side < 0 && (_entry == 0 || _entry % 2 == 1)) { if (side < 0) Back(); return side < 0; }
        return _entry > 0 && _entry % 2 == 1 && _entry < Sections.Count && Enter(_entry + 1) || side < 0 && Enter(_entry - 1);
    }

    /// <summary>The keys up and down.</summary>
    public bool Move(int direction) => Place switch
    {
        AppPlace.Home or AppPlace.Games => Step(0, direction),
        AppPlace.List => Enter(direction > 0 ? _entry == 0 ? 1 : _entry + 2 <= Sections.Count ? _entry + 2 : (_entry + 1) / 2 < (Sections.Count + 1) / 2 ? Sections.Count : _entry : Math.Max(0, _entry - 2)),
        AppPlace.Player => _player.Move(direction),
        AppPlace.Snake or AppPlace.Blocks => Game!.Move(direction),
        _ => _screen.Options.Cursor.Move(direction),
    };

    /// <summary>The wheel: one after the other. With the pointer the page itself goes up and down, as pages do, and what it points at is picked.</summary>
    public bool Roll(int direction) => Place switch { AppPlace.Home or AppPlace.Games => Plugin.Settings.UsesPointer.Value ? Scroll(_first + direction) : Step(direction, 0, true), AppPlace.List => !Plugin.Settings.UsesPointer.Value && Enter(Math.Clamp(_entry + direction, 0, Sections.Count)), AppPlace.Player => _player.Roll(direction), AppPlace.Snake or AppPlace.Blocks => Game!.Move(direction), _ => _screen.Options.Roll(direction) };

    private bool Enter(int entry)
    {
        if (entry == _entry) return false;
        _entry = entry;
        Fill();
        return true;
    }

    private bool Step(int right, int down, bool line = false)
    {
        ByKeys();
        int next = line ? Math.Clamp(_app + right, 0, Math.Max(0, _apps.Count - 1)) : AppGrid.Step(_app, _apps.Count, Grid.Columns, right, down) ?? _app;
        return next != _app && To(next);
    }

    /// <summary>The picked app is another one, or, while they are arranged, it goes there itself.</summary>
    private bool To(int next)
    {
        if ((IsArranging || _drags) && _app < _apps.Count && next < _apps.Count && !_board.Move(_apps[_app].Id, _apps[next].Id)) return false;
        _app = next;
        Reveal();
        Fill();
        return true;
    }

    /// <summary>A game is going on: the keys steer it, and do nothing else.</summary>
    public bool IsPlaying => Game is { Steers: true };
    private GameView? Game => Place switch { AppPlace.Snake => _snake, AppPlace.Blocks => _blocks, _ => null };
    /// <summary>The player needs the keys for something else.</summary>
    public void StopGame() { if (IsPlaying) Game!.Press(); }
    public bool Steer(SnakeWay way) => IsPlaying && Game!.Steer(way);
    /// <summary>Which of the keys are down, in every frame of a game.</summary>
    public void Hold(bool left, bool right, bool down) => Game?.Hold(left, right, down);
    /// <summary>The key for all the way down. False: this game has no use for it.</summary>
    public bool Throw() => IsPlaying && Game!.Throw();

    private void Reveal() => _first = AppGrid.Reveal(_first, _app, _apps.Count, Grid.Columns, Grid.Rows);

    private bool Scroll(int first)
    {
        first = Math.Clamp(first, 0, Math.Max(0, AllRows - Grid.Rows));
        if (first == _first) return false;
        _first = first;
        Fill();
        return true;
    }

    /// <summary>The picked one goes along when the page was scrolled away from it.</summary>
    private void Follow()
    {
        if (!IsArranging && !_drags) _app = Math.Min(Math.Clamp(_app / Grid.Columns, _first, _first + Grid.Rows - 1) * Grid.Columns + _app % Grid.Columns, Math.Max(0, _apps.Count - 1));
    }

    /// <summary>The OK key, or a click on what is picked.</summary>
    public void Press()
    {
        if (Place == AppPlace.Section) { _screen.Options.Step(1, true); return; }
        if (Place == AppPlace.Player) { _player.Enter(); return; }
        if (Game is { } game) { game.Press(); return; }
        if (Place == AppPlace.List)
        {
            if (_entry == 0) { Plugin.Settings.UsesPointer.Value = !Plugin.Settings.UsesPointer.Value; _changed(); Fill(); }
            else if (_entry <= Sections.Count) Open(Sections[_entry - 1]);
            return;
        }
        if (IsArranging) { Arrange(false); return; }
        // First it has to be seen which one is meant.
        if (!RingShows && !_cells.Any(c => c.Over)) { ByKeys(); Fill(); return; }
        if (Picked is not { } app) return;
        ActionLog.Did($"app {app.Name}");
        if (app.Section != null) Open(app.Section, true);
        else if (app.Id == AppNames.Player) OpenPlayer();
        else if (app.Id == AppNames.Games) Go(AppPlace.Games);
        else if (app.Id == AppNames.Snake) Go(AppPlace.Snake);
        else if (app.Id == AppNames.Blocks) Go(AppPlace.Blocks);
        else if (app.Line == null) Go(AppPlace.List);
        else if (app.Line.IsButton || app.Line.IsOn() != null) { if (app.Line.Step(1, true) && !app.Line.IsButton) _changed(); Fill(); }
        else
        {
            // A value has its arrows and its bar there.
            _screen.Options.Cursor.Pick(_screen.Options.Cursor.Options.ToList().IndexOf(app.Line));
            Open(app.Line.Section, true);
        }
    }

    /// <summary>The OK key was held: arranging begins, or takes the picked app away. On a setting: it becomes an app.</summary>
    public void PressLong()
    {
        if (IsGrid)
        {
            ByKeys();
            if (!IsArranging) Arrange(true);
            else Remove(_app);
            return;
        }
        if (Place is AppPlace.Player or AppPlace.Snake or AppPlace.Blocks) return;
        string? name = Place == AppPlace.Section ? _screen.Options.Cursor.Selected.Name : _entry == 0 ? "Mouse pointer" : Sections.ElementAtOrDefault(_entry - 1);
        bool? pinned = Place == AppPlace.Section ? _screen.Options.Pin() : _entry == 0 ? null : name is null or "Reset" ? null : _board.Toggle(AppNames.Of(name));
        if (pinned is { } on) ActionLog.Did($"{name} {(on ? "pinned to" : "taken from")} the apps");
        _state = "";
        Fill();
    }

    private void Remove(int at)
    {
        if (at < 0 || at >= _apps.Count || AppNames.Stays(_apps[at].Id)) return;
        ActionLog.Did($"{_apps[at].Name} taken from the apps");
        _board.Toggle(_apps[at].Id);
        _app = at; // or the page would go to the one that was picked before
        Fill();
    }

    private static bool IsMouse(PdaOption o) => o.Name == Settings.PointerLine;

    /// <summary>What the keys do here, for the line at the bottom.</summary>
    public IEnumerable<(string, string)> Hints()
    {
        Settings keys = Plugin.Settings;
        string ok = FootBar.Name(keys.Select.Value), left = FootBar.Name(keys.Left.Value);
        if (IsArranging) return [(keys.Up.Value == KeyCode.UpArrow ? "Arrows" : FootBar.Name(keys.Down.Value), "Move"), (ok, "Done"), ($"Hold {ok}", "Remove")];
        return Place switch
        {
            AppPlace.Home => [(ok, Picked?.Line is { } line && IsMouse(line) ? "Switch" : "Open"), ($"Hold {ok}", "Arrange")],
            AppPlace.Games => [(ok, "Open"), ($"Hold {ok}", "Arrange"), (left, "Back")],
            AppPlace.Blocks when _blocks.Steers => [(keys.Up.Value == KeyCode.UpArrow ? "Arrows" : "Direction keys", "Move, turn"), (FootBar.Name(keys.LevelDown.Value), "Drop"), (ok, "Pause")],
            AppPlace.Snake when _snake.Steers => [(keys.Up.Value == KeyCode.UpArrow ? "Arrows" : "Direction keys", "Steer"), (ok, "Pause")],
            AppPlace.Snake or AppPlace.Blocks => [(ok, "Choose"), (left, "Back")],
            AppPlace.List => _entry == 0 ? [(ok, "Switch"), (left, "Back")] : [(ok, "Open"), ($"Hold {ok}", "Pin"), (left, "Back")],
            AppPlace.Player when _player.IsList => [(ok, "Play"), (left, "Back")],
            AppPlace.Player when _player.HasMore => [(ok, "Play / stop"), (FootBar.Name(keys.Right.Value), "Next one"), (left, "List")],
            AppPlace.Player => [(ok, "Play / stop"), (FootBar.Name(keys.Down.Value), "Next line"), (left, "List")],
            _ => [(ok, "Change"), ($"Hold {ok}", "Pin"), (left, "Back")],
        };
    }

    /// <summary>Changes with what Hints says.</summary>
    public int HintState => HashCode.Combine(Place, IsArranging, Place == AppPlace.List && _entry == 0, Place == AppPlace.Home && Picked?.Id == AppNames.Mouse, Place == AppPlace.Player && _player.HasMore, InRecording, IsPlaying);

    // ---- the bar beside the window

    private int AllRows => (_apps.Count + Grid.Columns - 1) / Grid.Columns;
    public float Scrolled => Place == AppPlace.Player ? _player.Scrolled : Place == AppPlace.Section ? _screen.Options.Cursor.Place : IsGrid && AllRows > Grid.Rows ? Mathf.Clamp01(_seen / (AllRows - Grid.Rows)) : 0f;
    public float Part => Place == AppPlace.Player ? _player.Part : Place == AppPlace.Section ? _screen.Options.Cursor.Size : IsGrid && AllRows > Grid.Rows ? Grid.Rows / (float)AllRows : 1f;

    public void ScrollTo(float part)
    {
        if (Place == AppPlace.Section) { _screen.Options.Cursor.ScrollTo(part); return; }
        if (Place == AppPlace.Player) { _player.ScrollTo(part); return; }
        if (!IsGrid || AllRows <= Grid.Rows) return;
        if (!Scroll(Mathf.RoundToInt(part * (AllRows - Grid.Rows)))) return;
        Follow();
        Fill();
    }

    // ---- the pointer

    /// <summary>An app is held with the pointer, which is there now, from the corner of the window.</summary>
    /// <param name="seconds">0 for the click itself.</param>
    private void Hold(int app, float x, float y, float seconds)
    {
        if (!IsGrid) return;
        (int columns, int rows) = Grid;
        if (seconds <= 0f)
        {
            (_holds, _drags, _heldFor, _fromX, _fromY) = (-1, false, 0f, x, y);
            if (app >= _apps.Count) return;
            Vector2 corner = _cells[app % _cells.Count].Root.anchoredPosition, badge = BadgeAt;
            (_grabX, _grabY) = (x - corner.x, y + corner.y);
            float dx = _grabX - badge.x, dy = _grabY - badge.y;
            if (IsArranging && dx * dx + dy * dy < BadgeSize * BadgeSize * 0.6f && !AppNames.Stays(_apps[app].Id)) { Remove(app); return; }
            _app = _holds = app;
            Fill();
            return;
        }
        if (_holds < 0) return;
        _heldFor += seconds;
        if (!_drags)
        {
            // Held still, as on a phone: all of them can be moved and taken away.
            if (!IsArranging && _heldFor > HoldsStill) Arrange(true);
            if (Math.Abs(x - _fromX) + Math.Abs(y - _fromY) < Slack) return;
            (_drags, _atEdge) = (true, 0f);
            ActionLog.Did($"dragging the app {Picked?.Name}");
        }
        (_liftX, _liftY) = (Math.Clamp(x, 0f, _skin.Wide), Math.Clamp(y, 0f, _skin.High));
        // At the upper or lower edge the other rows come into view.
        int turn = y < ScrollEdge ? -1 : y > _skin.High - ScrollEdge ? 1 : 0;
        _atEdge = turn == 0 ? 0f : _atEdge + seconds;
        if (_atEdge > ScrollAfter && _first + turn >= 0 && _first + turn <= AllRows - rows) (_first, _atEdge) = (_first + turn, 0f);
        int at = Math.Clamp((int)(y / _skin.High * rows + _seen), _first, _first + rows - 1) * columns + Math.Clamp((int)((x - Side) / (_skin.Wide - 2f * Side) * columns), 0, columns - 1);
        at = Math.Min(at, _apps.Count - 1);
        if (at == _app || !To(at)) Fill();
    }

    private void LetGo(bool done)
    {
        bool opens = done && _holds >= 0 && !_drags && !IsArranging && _heldFor <= HoldsStill;
        if (_drags) ActionLog.Did($"app {Picked?.Name} put down at place {_app + 1}");
        (_holds, _drags) = (-1, false);
        _state = "";
        if (opens) Press(); else Fill();
    }

    // ---- drawing

    private float Disc => Size switch { PdaAppSize.Large => 62f, PdaAppSize.Small => 36f, _ => 56f } - (_skin.IsHandheld ? 4f : 0f);
    /// <summary>The middle of the cross, on the upper left of a sign.</summary>
    private Vector2 BadgeAt { get { float a = (_skin.Wide - 2f * Side) / Grid.Columns, d = Disc; return new Vector2((a - d) / 2f + d * 0.13f, TopOf + d * 0.13f); } }
    private float TopOf { get { float b = _skin.High / Grid.Rows; return Math.Max(Grid.Rows == 3 ? 3.5f : 6f, (b - Disc - (Grid.Rows == 3 ? 24f : 28f)) / 2f); } }

    /// <summary>Every frame in which the page is shown and may have changed. True: it did.</summary>
    public bool Update()
    {
        if (Place == AppPlace.Section) return _screen.Options.Update();
        if (Place == AppPlace.Player) return _player.Update();
        // The app belongs to one PDA, and this may be another.
        if (Place == AppPlace.Snake && !_screen.HasSnake || Place == AppPlace.Blocks && !_screen.HasBlocks || Place == AppPlace.Games && !GamesTogether) Go(AppPlace.Home);
        if (Game is { } game) return game.Update();
        _step = Time.deltaTime;
        bool changed = Fill();
        _step = 0f;
        return changed;
    }

    /// <summary>Only when something was pinned, taken away or moved: it looks through all lines for each app.</summary>
    private void Read()
    {
        IReadOnlyList<string> board = _board.All;
        (bool Snake, bool Blocks) games = (_screen.HasSnake, _screen.HasBlocks);
        if (ReferenceEquals(board, _readFrom) && ReferenceEquals(_options, _readOf) && games == _hasGames && _inGames == _readGames && Plugin.Settings.UsesPointer.Value == _readMouse) return;
        (_readFrom, _readOf, _hasGames, _readGames, _readMouse) = (board, _options, games, _inGames, Plugin.Settings.UsesPointer.Value);
        bool seen = _inGames || !GamesTogether; // a game of its own
        var all = new List<App>();
        foreach (string id in board)
        {
            if (_inGames && id is not (AppNames.Snake or AppNames.Blocks)) continue;
            if (id == AppNames.Games && AppNames.Stays(id)) { if (!seen) all.Add(new(id, "Games", AppSign.Games, null, null)); continue; }
            if (id == AppNames.Settings) { all.Add(new(id, "Settings", AppSign.Gear, null, null)); continue; }
            if (id == AppNames.Player && AppNames.Stays(id)) { all.Add(new(id, "Player", AppSign.Player, null, null)); continue; }
            if (id == AppNames.Snake && AppNames.Stays(id)) { if (games.Snake && seen) all.Add(new(id, "Snake", AppSign.Snake, null, null)); continue; }
            if (id == AppNames.Blocks && AppNames.Stays(id)) { if (games.Blocks && seen) all.Add(new(id, AppNames.Blocks, AppSign.Blocks, null, null)); continue; }
            if (_options.FirstOrDefault(o => AppNames.Of(o) == id) is { } line) all.Add(new(id, id == AppNames.Camera ? "Camera" : id == AppNames.MapFrom ? "Map Type" : IsMouse(line) ? _readMouse ? "Mouse: on" : "Mouse: off" : line.Name, SignOf(line.Section), line, null));
            else if (_options.FirstOrDefault(o => AppNames.Of(o.Section) == id) is { } first) all.Add(new(id, first.Section, SignOf(first.Section), null, first.Section));
        }
        _apps = all;
    }

    private static AppSign SignOf(string section) => section switch
    {
        Settings.Lens => AppSign.Camera, Settings.Lamp => AppSign.Light, "Look" => AppSign.Look, "Screen" => AppSign.Screen, "Hold" => AppSign.Hold, "Sound" => AppSign.Sound, "Weather" => AppSign.Weather, "Mouse" => AppSign.Mouse,
        Settings.Map => AppSign.Map, "Reset" => AppSign.Reset, _ => AppSign.Gear,
    };

    private static int Mix(int a, int b, float t)
    {
        static int Part(int c, int by) => c >> by & 255;
        int One(int by) => (int)(Part(a, by) + (Part(b, by) - Part(a, by)) * t + 0.5f);
        return One(16) << 16 | One(8) << 8 | One(0);
    }

    /// <summary>The ground of a sign and what is drawn on it.</summary>
    private (Color Ground, Color Sign) Colour(AppSign sign, int place)
    {
        if (Plugin.Settings.ColoursApps) return (Palette.Seen(sign == AppSign.Player ? PlayerColour : sign == AppSign.Snake ? SnakeColour : sign == AppSign.Blocks ? BlocksColour : sign == AppSign.Games ? GamesColour : Colours[(int)sign]), Palette.Seen(0xF7F7F7));
        int accent = _screen.Colours.Accent;
        bool dark = (accent >> 16 & 255) * 0.3f + (accent >> 8 & 255) * 0.59f + (accent & 255) * 0.11f > 128f;
        return (Palette.Seen(Mix(accent, 0x0D0D0D, dark ? 0.09f * place : 0.06f + 0.13f * place)), Palette.Seen(dark ? 0x0D0D0D : 0xF7F7F7));
    }

    private static void Lay(Graphic? part, float x, float y, float wide, float high)
    {
        if (part == null) return;
        part.rectTransform.anchoredPosition = new Vector2(x, -y);
        part.rectTransform.sizeDelta = new Vector2(wide, high);
    }

    /// <summary>Draws what is different now. The page follows everything that may have been changed elsewhere, too.</summary>
    public bool Fill()
    {
        if (Place is AppPlace.Section or AppPlace.Player or AppPlace.Snake or AppPlace.Blocks) return false;
        Settings set = Plugin.Settings;
        _entry = Math.Clamp(_entry, 0, Sections.Count);
        if (IsGrid)
        {
            Read();
            _app = Math.Clamp(_app, 0, Math.Max(0, _apps.Count - 1));
            if (_fits != (Grid.Columns, Grid.Rows, _apps.Count))
            {
                // In another grid all of them have other places. Sliding there they would run into each other.
                if ((_fits.Item1, _fits.Item2) != (Grid.Columns, Grid.Rows)) { _drawn.Clear(); _slides = false; }
                _fits = (Grid.Columns, Grid.Rows, _apps.Count);
                Reveal();
                _seen = _drawn.Count == 0 ? _first : Math.Clamp(_seen, 0f, Math.Max(0, AllRows - Grid.Rows));
            }
        }
        string state = $"{Place}{_app}{_entry}{_first}{IsArranging}{RingShows}{set.ColourChoice}{Palette.Accent}{Size}{set.UsesPointer.Value}{set.AppLayout.Value}{set.Select.Value}"
            + (IsGrid ? string.Concat(_apps.Select(a => a.Name + a.Line?.Value())) + (_drags ? $"{_liftX:F1} {_liftY:F1}" : "") + string.Concat(_cells.Select(c => c.Over ? '1' : '0')) : string.Concat(_entries.Select(e => e.Over ? '1' : '0')) + string.Concat(Sections));
        if (state == _state && !((_slides || _fades || _seen != _first) && _step > 0f)) return false;
        if (_state.Length == 0) foreach (Cell cell in _cells) cell.Drawn = null;
        _state = state;
        PdaScreen.Touched = true;
        if (IsGrid) FillHome(); else FillList();
        return true;
    }

    private void FillHome()
    {
        (int columns, int rows) = Grid;
        float a = (_skin.Wide - 2f * Side) / columns, b = _skin.High / rows, step = Math.Min(_step, 0.05f), nearer = 1f - Mathf.Exp(-20f * step);
        if (_seen != _first && step > 0f)
        {
            float away = _first - _seen;
            _seen = Math.Abs(away) < 0.004f ? _first : _seen + away * (1f - Mathf.Exp(-14f * step));
            if (_seen == _first) Follow();
        }
        float up = _seen * b;
        int from = (int)_seen * columns, to = Math.Min(_apps.Count, (int)Math.Ceiling(_seen + rows) * columns);
        // Only where they are moved. On a page that was opened they are just there, and one that comes into view has nowhere to come from.
        bool eases = IsArranging || _drags || _slides;
        (_slides, _fades) = (false, false);
        for (int n = 0; n < _apps.Count; n++) if (n < from || n >= to) _drawn.Remove(_apps[n].Id);
        for (int i = 0; i < _cells.Count; i++)
        {
            // An app keeps its cell while the page glides, so that nothing in it has to be written again.
            Cell cell = _cells[i];
            int n = i < from ? i + (from - i + _cells.Count - 1) / _cells.Count * _cells.Count : i;
            bool there = n < to, was = cell.Root.gameObject.activeSelf;
            if (was != there) cell.Root.gameObject.SetActive(there);
            if (!there) continue;
            cell.Index = n;
            App app = _apps[n];
            float x = Side + n % columns * a, y = n / columns * b;
            bool lifted = _drags && n == _app, picked = n == _app, lit = picked && RingShows || cell.Over;
            Vector2 place = lifted ? new Vector2(_liftX - _grabX, -(_liftY - _grabY) - up) : new Vector2(x, -y);
            if (!lifted && eases && _drawn.TryGetValue(app.Id, out Vector2 before))
            {
                float dx = place.x - before.x, dy = place.y - before.y;
                if (dx * dx + dy * dy > 0.25f) { place = new Vector2(before.x + dx * nearer, before.y + dy * nearer); _slides = true; }
            }
            _drawn[app.Id] = place;
            cell.Root.anchoredPosition = new Vector2(place.x, place.y + up);
            if (lifted) cell.Root.SetAsLastSibling(); // over the others
            // Only the part that is seen can be clicked.
            float above = Math.Max(0f, y - up), below = Math.Min(_skin.High, y - up + b);
            (cell.Button.X, cell.Button.Y, cell.Button.Width, cell.Button.Height) = (_skin.Left + x, _skin.Top + above, a, Math.Max(0f, below - above));

            if (!was || cell.Drawn?.App.Id != app.Id) cell.Glow = lit ? 1f : 0f;
            else if (step > 0f) cell.Glow = Mathf.MoveTowards(cell.Glow, lit ? 1f : 0f, step / RingFades);
            _fades |= cell.Glow != (lit ? 1f : 0f);
            if (lit) cell.RingColour = (IsArranging || _drags) && picked ? Palette.Accent : picked ? Palette.Text : Palette.Ash;
            if (cell.Ring != null) { cell.Ring.enabled = cell.Glow > 0f; cell.Ring.color = new Color(cell.RingColour.r, cell.RingColour.g, cell.RingColour.b, cell.Glow); }

            var look = new Look(app, app.Line?.Part() != null ? app.Line.Value() : "", app.Line?.IsOn() == false, lit, lifted, IsArranging && !AppNames.Stays(app.Id), (n % columns + n / columns) % 4, Size, Plugin.Settings.ColourChoice, Palette.Accent);
            if (look != cell.Drawn) Dress(cell, look, a);
        }
        bool room = _apps.Count <= columns && !IsArranging && !_inGames;
        Skin.Show(_hint, room);
        if (room) PdaScreen.Set(_hint, Plugin.Settings.UsesPointer.Value ? "Pin a setting to have it here. Drag the apps to move them." : $"Hold {FootBar.Name(Plugin.Settings.Select.Value)} on a setting to pin it here");
    }

    private void Dress(Cell cell, Look look, float a)
    {
        cell.Drawn = look;
        bool small = Grid.Rows == 3;
        float d = Disc, top = TopOf, l = (a - d) / 2f, size = small ? 10f : 13f;
        // In the hand it is a little larger, and without its name, which would lie on the names of the others.
        float more = look.Lifted ? d * 0.05f : 0f, u = d + 2f * more, ux = l - more, uy = top - more;
        Lay(cell.Ring, ux - u * 0.09f, uy - u * 0.09f, u * 1.18f, u * 1.18f);
        Lay(cell.Disc, ux, uy, u, u);
        Lay(cell.Sign, ux + u * 0.21f, uy + u * 0.21f, u * 0.58f, u * 0.58f);
        Skin.Show(cell.Name, !look.Lifted);
        Lay(cell.Value, l + 2f, top, d - 4f, d);
        Lay(cell.Name, 0f, top + d + (small ? 3.5f : d * 0.10f + 1f), a, small ? 25f : 30f);
        (Color ground, Color sign) = look.Off ? (Palette.Line, Palette.Soft) : Colour(look.App.Sign, look.Shade);
        if (cell.Disc != null) cell.Disc.color = ground;
        // A number says itself how much it is. All others have the sign of their section.
        bool number = look.Value.Length > 0;
        Skin.Show(cell.Value, number);
        if (cell.Sign != null) { cell.Sign.enabled = !number; cell.Sign.color = sign; Set(cell.Sign, look.App.Sign); }
        if (number) { _screen.Fit(cell.Value, look.Value, d * 0.31f, d - 10f, false); cell.Value.color = sign; }
        cell.Name.color = look.Picked ? Palette.Text : Palette.Soft;
        _screen.Fit(cell.Name, TwoLines(cell.Name, look.App.Name, size, a - 6f), size, a - 4f, false);
        Vector2 letters = cell.Name.GetPreferredValues(cell.Name.text);
        cell.NameSize = new Vector2(Math.Min(letters.x, a), letters.y);
        Vector2 badge = BadgeAt;
        if (cell.Badge != null) { cell.Badge.enabled = look.Goes; Lay(cell.Badge, badge.x - BadgeSize / 2f, badge.y - BadgeSize / 2f, BadgeSize, BadgeSize); cell.Badge.color = Palette.Text; }
        if (cell.Cross != null) { cell.Cross.enabled = look.Goes; Lay(cell.Cross, badge.x - BadgeSize / 2f + 3f, badge.y - BadgeSize / 2f + 3f, BadgeSize - 6f, BadgeSize - 6f); cell.Cross.color = Palette.Ink; }
    }

    /// <summary>Longer than its place: the words go below each other, about as many letters in each line.</summary>
    private string TwoLines(TextMeshProUGUI label, string name, float size, float room)
    {
        label.fontSize = size * _skin.LetterSize;
        if (!name.Contains(' ') || label.GetPreferredValues(name).x <= room) return name;
        int cut = -1;
        for (int i = 0; i < name.Length; i++) if (name[i] == ' ' && (cut < 0 || Math.Abs(2 * i - name.Length) < Math.Abs(2 * cut - name.Length))) cut = i;
        return name[..cut] + "\n" + name[(cut + 1)..];
    }

    private void FillList()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            Entry e = _entries[i];
            Skin.Show(e.Back, i <= Sections.Count);
            if (i > Sections.Count) continue;
            bool picked = i == _entry, lit = picked || e.Over;
            AppSign sign = i == 0 ? AppSign.Mouse : SignOf(Sections[i - 1]);
            (Color ground, Color on) = Colour(sign, i % 4);
            e.Back.color = picked ? Palette.Picked : Palette.Raised;
            e.Mark.enabled = picked;
            if (e.Disc != null) e.Disc.color = ground;
            if (e.Sign != null) { e.Sign.color = on; Set(e.Sign, sign); }
            if (i > 0) PdaScreen.Set(e.Name, Sections[i - 1]);
            e.Name.color = lit ? Palette.Text : Palette.Soft;
            if (e.Next != null) e.Next.color = lit ? Palette.Accent : Palette.Ash;
        }
        bool uses = Plugin.Settings.UsesPointer.Value;
        PdaScreen.Set(_mouseValue, uses ? "On" : "Off");
        float end = _skin.Wide - 2f * Edge - 12f;
        if (_skin.IsHandheld) { Skin.Show(_knob, uses); return; }
        _frame.color = uses ? Palette.Accent : Palette.Line;
        _knob.color = uses ? Palette.Ink : Palette.Ash;
        _knob.rectTransform.anchoredPosition = new Vector2(end - 26f + (uses ? 14f : 2f), _knob.rectTransform.anchoredPosition.y);
    }
}
