using FieldTerminal.Core;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The PDA's screen: a small interface drawn by its own camera into a sharp picture.
/// Drawing it straight into the game world made the map soft and blocky.
/// </summary>
internal sealed class PdaScreen
{
    private const int PixelsWide = 1480, PixelsHigh = 976, UiLayer = 5;
    private const float UiScale = 3.4f; // sets how large all texts are

    private readonly Shader _plain;
    private readonly Camera _camera;
    private readonly GameObject _root;
    private readonly RenderTexture _picture;
    private readonly ScreenRefresh _refresh = new();

    private TMP_FontAsset? _font;
    private readonly RawImage? _rows;
    private readonly Transform _canvas;
    private readonly PowerView _power;
    private readonly PdaActions _actions;
    private IReadOnlyList<PdaOption> _options;
    private readonly Action _changed;
    private PdaPage _page;

    // Everything from here on is made anew when the PDA restarts with another interface.
    private readonly GameObject?[] _panels = new GameObject?[PdaPages.Count]; // the map has none
    private readonly Tab?[] _tabs = new Tab?[PdaPages.Count]; // null: that page is switched off
    private int _tabsShown;
    private RectTransform? _under, _over; // what lies behind the map and in front of it
    private Image? _unread;
    private TextMeshProUGUI _placeName = null!, _raid = null!, _clock = null!, _raidName = null!, _notice = null!;
    private Image? _raidBox; // around the raid time, handheld only
    private ContextBar _context = null!;
    private FootBar _foot = null!;
    private SideBar _bar = null!;
    private MapPad _pad = null!;

    public Skin Skin { get; private set; } = null!;

    private static readonly string[] TabNames = ["Map", "Tasks", "Diary", "Stats", "Apps"];

    private sealed class Tab
    {
        public required Graphic?[] Back, Edges;
        public required Image Top;
        public required TextMeshProUGUI Text;
        public RawImage? Sign;
        public ScreenButton? Button;
        public bool Over;
    }

    public PdaPage Page => _page;

    /// <summary>Everything that can be clicked. What was added later lies on top.</summary>
    public List<ScreenButton> Buttons { get; } = [];
    private ScreenButton? _hovered;

    public RectTransform Host { get; }
    /// <summary>The marks of the players, over the map.</summary>
    public PingView? Pings { get; private set; }

    public TaskListView Tasks { get; private set; } = null!;
    public NoticeListView Notices { get; private set; } = null!;
    public StatsView Stats { get; private set; } = null!;
    public SettingsView Options { get; private set; } = null!;
    /// <summary>The fifth page: the apps, and behind them the settings.</summary>
    public AppsView Apps { get; private set; } = null!;
    private readonly AppBoard _board = new(() => Plugin.Settings.AppLayout.Value, text => Plugin.Settings.AppLayout.Value = text);
    internal bool HasSnake => _actions.Has(DriveUpdates.Snake);
    internal bool HasBlocks => _actions.Has(DriveUpdates.Blocks);
    public LayersView Layers { get; private set; } = null!;
    public CameraView Viewfinder { get; private set; } = null!;
    public UpdateView Update { get; private set; } = null!;

    private IReadOnlyList<PdaOption> Lines => _options.Where(o => !o.IsApart).ToList();

    /// <summary>Other lines for the settings page: the map comes from another mod now.</summary>
    public void SetOptions(IReadOnlyList<PdaOption> options)
    {
        if (_building != null) _late = Finish();
        _options = options;
        Options.Use(Lines);
        Apps.Use(options);
        Layers.Use();
    }

    private static Texture2D? _back, _lines, _scan, _arrow, _slantLeft, _slantRight, _slantLine, _icons, _signs;

    /// <summary>At the start of the game, so that taking the PDA out does not have to wait for it.</summary>
    public static void LoadPictures()
    {
        try
        {
            _back = DeviceModel.ReadTexture("chrome_back.png", true, false);
            _lines = DeviceModel.ReadTexture("chrome_line.png", true, false);
            _scan = DeviceModel.ReadTexture("glass.png", true, false);
            _arrow = DeviceModel.ReadTexture("pointer.png", true, false);
            _slantLeft = DeviceModel.ReadTexture("slant_left.png", true, false);
            _slantRight = DeviceModel.ReadTexture("slant_right.png", true, false);
            Corner = DeviceModel.ReadTexture("corner.png", true, false);
            _slantLine = DeviceModel.ReadTexture("slant_line.png", true, false);
            _icons = DeviceModel.ReadTexture("icons.png", true, false);
            _signs = DeviceModel.ReadTexture("tabs.png", true, false);
            AppsView.Pictures = DeviceModel.ReadTexture("apps.png", true, false);
            if (DriveUpdates.AreIn)
            {
                SnakeView.Spot = DeviceModel.ReadTexture("snake_spot.png", true, false);
                SnakeView.Spot.wrapMode = TextureWrapMode.Repeat;
            }
            // Like all the others without smaller copies of itself: with them these three were not to be seen in the game.
            Battery = DeviceModel.ReadTexture("battery.png", true, false);
            BatteryFull = DeviceModel.ReadTexture("battery_full.png", true, false);
            BatteryLarge = DeviceModel.ReadTexture("battery_large.png", true, false);
            Glass.LoadPictures();
            ScreenCracks.LoadPictures();
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The PDA's frame could not be loaded, the screen works without it: {e.Message}"); }
    }

    /// <param name="options">The lines of the settings page.</param>
    /// <param name="changed">Called when one of them was changed there.</param>
    public PdaScreen(Transform device, PdaActions actions, IReadOnlyList<PdaOption> options, Action changed, DeviceUnit unit)
    {
        Shader? shader = Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default");
        if (shader == null) throw new InvalidOperationException("No shader found for the PDA screen");
        (_actions, _options, _changed) = (actions, options, changed);
        _plain = shader;
        _picture = new RenderTexture(PixelsWide, PixelsHigh, 24, RenderTextureFormat.ARGB32)
        {
            name = "FieldTerminal screen", filterMode = FilterMode.Trilinear, useMipMap = true, autoGenerateMips = true, anisoLevel = 8,
        };
        _picture.Create();
        try { _picture.mipMapBias = -0.5f; }
        catch (Exception e) { Plugin.Logger.LogWarning($"The screen stays a little softer: {e.Message}"); }

        _root = new GameObject("FieldTerminal screen");
        _root.transform.position = new Vector3(0f, -5000f, 0f);
        Camera camera = _camera = _root.AddComponent<Camera>();
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.06f, 0.067f, 0.063f);
        camera.cullingMask = 1 << UiLayer;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 5f;
        camera.allowHDR = camera.allowMSAA = false;
        camera.targetTexture = _picture;
        camera.enabled = false; // it only draws when there is something new, see Draw

        var canvasObject = new GameObject("Canvas", Il2CppType.Of<RectTransform>()) { layer = UiLayer };
        canvasObject.transform.SetParent(_root.transform, false);
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 1f;
        canvas.scaleFactor = UiScale;
        var canvasRect = canvasObject.GetComponent<RectTransform>();
        float width = PixelsWide / UiScale, height = PixelsHigh / UiScale;
        _canvas = canvasRect;
        Palette.Use(Plugin.Settings.Colours, MeasureColours(camera, canvasRect));

        var hostObject = new GameObject("Map", Il2CppType.Of<RectTransform>()) { layer = UiLayer };
        hostObject.transform.SetParent(canvasObject.transform, false);
        Host = hostObject.GetComponent<RectTransform>();
        hostObject.AddComponent<RectMask2D>();
        Build();

        _pointer = Picture(canvasRect, _arrow, 0f, 0f, PagePointer.Usual, PagePointer.Usual, Color.white);
        _pointerPlace = _pointer?.rectTransform;
        if (_pointer != null) _pointer.enabled = false;
        _power = new PowerView(this, canvasRect, width, height);
        _bootView = new BootView(canvasRect);
        _cracks = new ScreenCracks(canvasRect);
        _rows = Picture(canvasRect, _scan, 0f, 0f, width, height, Color.black);
        // Lies over everything, so the map and the trader pictures keep their details. See Palette.Dim.
        _shade = Box(canvasRect, 0f, 0f, width, height, Color.black);
        SetLight(Plugin.Settings.Brightness.Value);

        for (int i = 0; i < 2; i++)
        {
            var glass = new GameObject("Glass");
            glass.transform.SetParent(device, false);
            _shapes[i] = glass.AddComponent<MeshFilter>();
            MeshRenderer renderer = glass.AddComponent<MeshRenderer>();
            _panes[i] = renderer;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            _glass[i] = glass.transform;
        }
        Fit(unit);
        MakeGlass();
    }

    /// <summary>What is cut off at the four corners of something round.</summary>
    internal static Texture2D? Corner { get; private set; }

    /// <summary>The device it is the screen of.</summary>
    public DeviceUnit Unit { get; private set; } = DeviceUnit.Pda;

    /// <summary>Goes into another case, just as it is: the page, what is open on it and the map stay.</summary>
    public void Fit(DeviceUnit unit)
    {
        Unit = unit;
        _inFront = new Vector3(unit.Screen.X, unit.Screen.Y, -unit.Front);
        for (int i = 0; i < 2; i++)
        {
            _shapes[i].sharedMesh = Glass.Pane(unit.Screen.Width, unit.Screen.Height);
            _glass[i].localPosition = _inFront;
        }
        // Nobody sees it now, so the other device's own page is simply there.
        if (Skin.Kind != Plugin.Settings.Style) { EndBoot(); Build(); }
    }

    private readonly Reboot _boot = new();
    private readonly BootView _bootView;

    /// <summary>The PDA restarts: nothing on it can be used.</summary>
    public bool IsBooting => _boot.IsOn;
    public BootStage BootStage => _boot.Stage;

    /// <summary>It was switched on after it had no power: it starts slowly.</summary>
    /// <param name="seconds">How long that takes.</param>
    public void StartUp(float seconds)
    {
        _boot.StartUp(seconds);
        _bootView.Show(_boot, this);
    }

    /// <summary>It restarts by itself, with an update.</summary>
    public void RestartNow()
    {
        _boot.Start();
        _bootView.Show(_boot, this);
    }

    /// <summary>The power is gone in the middle of it.</summary>
    public void EndBoot()
    {
        if (!_boot.IsOn) return;
        if (_building != null) _late = Finish();
        _boot.End();
        _bootView.Show(_boot, this);
    }

    /// <summary>The PDA runs on a battery, so the page has a place for its sign.</summary>
    public static bool NeedsBattery { get; set; }
    private bool _hasSign;
    /// <summary>The battery's sign: its frame, and a solid one for a number.</summary>
    internal static Texture2D? Battery { get; private set; }
    internal static Texture2D? BatteryFull { get; private set; }
    /// <summary>The frame for the dark screen.</summary>
    internal static Texture2D? BatteryLarge { get; private set; }
    private BatterySign? _sign;

    /// <summary>What is wrong with the battery, on the dark screen.</summary>
    public bool SayWhy(string reason, string help, bool inside) => _power.Say(reason, help, inside) | _power.Blink();

    /// <summary>Every frame. Returns true in the one in which the page was made anew.</summary>
    public bool Restart(float dt)
    {
        if (!_boot.IsOn) return false;
        // All of it at once stopped the game for a tenth of a second. It stays dark until the last part is there.
        if (_building == null && _boot.Update(dt)) _building = Parts();
        bool built = _building != null && !_building.MoveNext();
        if (built) _building = null;
        _bootView.Show(_boot, this);
        return built;
    }

    /// <summary>Makes the whole page the way the chosen interface has it. What was open, picked and scrolled stays so.</summary>
    private void Build()
    {
        Finish();
        _building = Parts();
        Finish();
    }

    private IEnumerator<bool>? _building;
    /// <summary>Half of the page is new and half is old, and nothing may be asked of it. A few frames, in the dark.</summary>
    public bool IsBuilding => _building != null;
    private bool _late; // it was finished when nobody asked for it, see Follow

    private bool Finish()
    {
        while (_building?.MoveNext() == true) { }
        _building = null;
        return true;
    }

    /// <summary>The page, a part at a time. The old one stays whole until the last part of the new one is there.</summary>
    private IEnumerator<bool> Parts()
    {
        (RectTransform? under, RectTransform? over, TaskListView? tasks, NoticeListView? notices, StatsView? stats, SettingsView? options) = (_under, _over, Tasks, Notices, Stats, Options);
        (_hasSign, _tabsShown) = (NeedsBattery, Plugin.Settings.ShownPages);
        Skin = Skin.Of(Plugin.Settings.Style, _hasSign);
        _colours = Plugin.Settings.Colours;
        Palette.Use(_colours);
        _camera.backgroundColor = Palette.Ink; // behind the see-through parts of the map
        _font = FindFont(Skin.IsHandheld);
        Buttons.Clear();
        _hovered = null;

        _under = Place(_canvas, 0f, 0f, PageWidth, PageHeight);
        _notice = Note(_under, Skin.Left, Skin.Top + Skin.High / 2f - 10f, Skin.Wide, 20f, 14f, Palette.Ash, TextAlignmentOptions.Center);
        // The host has a fixed size, so Dynamic Maps can use it before the first layout pass.
        Host.sizeDelta = new Vector2(Skin.Wide, Skin.High);
        Host.anchoredPosition = new Vector2((Skin.Left + Skin.Right - PageWidth) / 2f, (PageHeight - Skin.Top - Skin.Bottom) / 2f);
        _over = Place(_canvas, 0f, 0f, PageWidth, PageHeight);
        _under.SetSiblingIndex(0);
        Host.SetSiblingIndex(1);
        _over.SetSiblingIndex(2);

        Pings = new PingView(this, _over); // below all other pages

        // The other pages cover the map instead of replacing it, so Dynamic Maps keeps following the player.
        RectTransform Panel(PdaPage page)
        {
            RectTransform panel = Box(_over, Skin.Left, Skin.Top, Skin.Wide, Skin.High, Palette.Ink).rectTransform;
            _panels[(int)page] = panel.gameObject;
            panel.gameObject.AddComponent<RectMask2D>();
            return panel;
        }
        Tasks = new TaskListView(this, Panel(PdaPage.Tasks), Skin.Wide, Skin.High, tasks);
        yield return true;
        Notices = new NoticeListView(this, Panel(PdaPage.Notices), Skin.Wide, Skin.High, notices);
        yield return true;
        Stats = new StatsView(this, Panel(PdaPage.Stats), Skin.Wide, Skin.High, stats);
        yield return true;
        RectTransform fifth = Panel(PdaPage.Settings), lines = Place(fifth, 0f, 0f, Skin.Wide, Skin.High);
        Options = new SettingsView(this, lines, Skin.Left, Skin.Top, Skin.Wide, Skin.High, Lines, _board, () => _page == PdaPage.Settings && Apps.Place == AppPlace.Section, _changed, options);
        yield return true;
        RectTransform recordings = Place(fifth, 0f, 0f, Skin.Wide, Skin.High);
        var player = new PlayerView(this, recordings, Skin.Left, Skin.Top, Skin.Wide, Skin.High, _actions.Player, () => _page == PdaPage.Settings && Apps.Place == AppPlace.Player);
        yield return true;
        var snake = new SnakeView(this, Place(fifth, 0f, 0f, Skin.Wide, Skin.High), Skin.Left, Skin.Top, Skin.Wide, Skin.High, _actions.Snake, () => _page == PdaPage.Settings && Apps.Place == AppPlace.Snake, _actions.CanPlay, _actions.GameSound);
        yield return true;
        var blocks = new BlocksView(this, Place(fifth, 0f, 0f, Skin.Wide, Skin.High), Skin.Left, Skin.Top, Skin.Wide, Skin.High, _actions.Blocks, () => _page == PdaPage.Settings && Apps.Place == AppPlace.Blocks, _actions.CanPlay, _actions.GameSound);
        yield return true;
        Apps = new AppsView(this, fifth, lines.gameObject, recordings.gameObject, player, snake, blocks, _board, _options, () => _page == PdaPage.Settings, _changed, Apps);
        yield return true;
        MakeFrame(_over);
        yield return true;
        Layers = new LayersView(this, _over, _changed, () => { Apps.Open(Settings.Map); _actions.Open(PdaPage.Settings); }, Layers);
        yield return true;
        MakeTabs(_over);
        // Under the buttons of the map, but over its edge.
        _context = new ContextBar(this, _over, Skin.Context, _actions);
        _sign = _hasSign ? new BatterySign(this, _over, Skin.Battery, Skin.IsHandheld) : null;
        _foot = new FootBar(this, _over, Skin.Foot);
        yield return true;
        // Over all of it.
        Viewfinder = new CameraView(this, _over, _actions.Shoot, _actions.CameraZoom, _actions.CloseCamera, _actions.Flash, _actions.CameraKind, _actions.Steady, _actions.Heat, _actions.Hot, Viewfinder);
        yield return true;
        Update = new UpdateView(this, _over, _actions.AnswerUpdate, _actions.PickUpdate);
        Show(_page);

        stats?.Destroy();
        foreach (RectTransform? old in new[] { under, over })
        {
            if (old == null) continue;
            old.gameObject.SetActive(false); // it is only gone at the end of the frame
            UnityEngine.Object.Destroy(old.gameObject);
        }
    }

    /// <summary>What is around the window: its frame, the bar beside it, the place, the clock and the time that is left.</summary>
    private void MakeFrame(RectTransform on)
    {
        Skin s = Skin;
        if (s.IsZone) Picture(on, _back, 0f, 0f, PageWidth, PageHeight, Palette.Case);
        else
        {
            Box(on, 0f, 0f, PageWidth, s.Top, Palette.Case);
            Box(on, 0f, s.Bottom, PageWidth, PageHeight - s.Bottom, Palette.Case);
            Box(on, 0f, s.Top, s.Left, s.High, Palette.Case);
            Box(on, s.Right, s.Top, PageWidth - s.Right, s.High, Palette.Case);
        }
        const float corner = MapPad.Size + 4f;
        _pad = new MapPad(this, on, s.Right - corner, s.Bottom - corner, _actions, () => Layers.Open("map button"));
        Color title = Palette.Ash, clock = Palette.Text;
        switch (s.Kind)
        {
            case PdaStyle.Zone: Picture(on, _lines, 0f, 0f, PageWidth, PageHeight, Palette.Edge); break;
            case PdaStyle.Handheld:
                Box(on, 0f, 0f, PageWidth, 19f, Palette.Accent);
                Image small = Box(on, 6f, 4f, 12f, 11f, Palette.Raised);
                Box(small.transform, 1.5f, 1.5f, 9f, 8f, Palette.Accent);
                Box(small.transform, 3f, 4f, 6f, 1.3f, Palette.Raised);
                Box(small.transform, 3f, 6.3f, 4f, 1.3f, Palette.Raised);
                title = clock = Palette.Ink;
                Outline(on, s.Left - 1f, s.Top - 1f, s.Wide + 2f, s.High + 2f, Palette.Line, 1f, Palette.Edge);
                Box(on, 0f, 263.5f, PageWidth, 1f, Palette.Edge);
                s.Edge(_raidBox = Box(on, s.Raid.X - 74f, s.Raid.Y, s.Raid.Wide + 78f, s.Raid.High, Palette.Panel), true);
                _raidBox.gameObject.SetActive(false);
                Box(on, s.BarLeft, s.Top, s.BarRight - s.BarLeft, s.High, Palette.Panel);
                break;
            case PdaStyle.Field:
                Box(on, 0f, 0f, 50f, PageHeight, Palette.Panel);
                Box(on, 50f, 0f, 0.8f, PageHeight, Palette.Line);
                // Only the corners of the window are drawn.
                foreach (bool right in new[] { false, true })
                foreach (bool low in new[] { false, true })
                {
                    float x = right ? s.Right + 1f : s.Left - 1f, y = low ? s.Bottom + 1f : s.Top - 1f;
                    Box(on, right ? x - 12f : x, low ? y - 1.4f : y, 12f, 1.4f, Palette.Accent);
                    Box(on, right ? x - 1.4f : x, low ? y - 12f : y, 1.4f, 12f, Palette.Accent);
                }
                break;
            case PdaStyle.Command:
                Box(on, 0f, 20f, PageWidth, 0.8f, Palette.Line);
                Outline(on, s.Left - 0.8f, s.Top - 0.8f, s.Wide + 1.6f, s.High + 1.6f, Palette.Edge, 0.8f);
                // The marks along the edge of a map sheet: every fifth is longer.
                for (int i = 0; i * 10f <= s.Wide; i++) Box(on, s.Left + i * 10f - 0.4f, s.Top - (i % 5 == 0 ? 4.5f : 2.8f), 0.8f, i % 5 == 0 ? 4.5f : 2.8f, Palette.Edge);
                for (int i = 0; i * 10f <= s.High; i++) Box(on, s.Left - (i % 5 == 0 ? 6f : 3.4f), s.Top + i * 10f - 0.4f, i % 5 == 0 ? 6f : 3.4f, 0.8f, Palette.Edge);
                clock = Palette.Accent;
                title = Palette.Text;
                break;
            case PdaStyle.Slate:
                s.Round(Place(on, s.Left, s.Top, s.Wide, s.High), Palette.Case, 8f);
                title = Palette.Text;
                break;
            case PdaStyle.Console:
                Box(on, 0f, 269f, PageWidth, PageHeight - 269f, Palette.Raised);
                Outline(on, s.Left - 0.8f, s.Top - 0.8f, s.Wide + 1.6f, s.High + 1.6f, Palette.Line, 0.8f);
                title = Palette.Accent;
                break;
        }
        _bar = new SideBar(this, on, s.BarLeft, s.Top, s.BarRight - s.BarLeft, s.High, part =>
        {
            switch (_page)
            {
                case PdaPage.Map: _actions.ZoomTo(1f - part); break;
                case PdaPage.Tasks: Tasks.ScrollTo(part); break;
                case PdaPage.Notices: Notices.Scrolling.To(part); break;
                case PdaPage.Stats: Stats.Scrolling.To(part); break;
                case PdaPage.Settings: Apps.ScrollTo(part); break;
            }
        });
        TextMeshProUGUI At(Spot at, float size, Color color, TextAlignmentOptions align, string text = "") => Text(on, at.X, at.Y, at.Wide, at.High, size, color, align, text);
        _placeName = At(s.Place, 12.5f, title, s.PlaceAlign);
        _placeName.overflowMode = TextOverflowModes.Ellipsis;
        _clock = At(s.Clock, s.HasRail ? 14f : 12.5f, clock, s.ClockAlign);
        _raid = At(s.Raid, s.HasRail ? 14f : 12.5f, Palette.Text, s.HasRail ? TextAlignmentOptions.Center : TextAlignmentOptions.Right);
        _raidName = At(s.HasRail ? s.Raid with { Y = s.Raid.Y - 12f, High = 13f } : s.Raid with { X = s.Raid.X - 74f, Wide = 74f }, s.HasRail ? 10f : 11f, Palette.Ash,
            s.HasRail ? TextAlignmentOptions.Center : TextAlignmentOptions.Right, s.HasRail ? "Raid ends" : "Raid ends in");
        _raidName.enabled = false;
    }

    private static void Outline(Transform on, float x, float y, float width, float height, Color first, float thick, Color? second = null) => Skin.Lines(Place(on, x, y, width, height), first, second ?? first, thick);

    /// <summary>The five pages: slanted on top, as cards at the bottom, or as signs on the left. On the TP-9M2 as wide keys, in a dock, or on the status line.</summary>
    private void MakeTabs(RectTransform on)
    {
        const float slant = 8f;
        float[] wide = Skin.Kind switch { PdaStyle.Zone => [50f, 70f, 57f, 54f, 71f], PdaStyle.Console => [46f, 62f, 52f, 52f, 50f], _ => [66f, 76f, 72f, 70f, 82f] };
        float x = Skin.Kind switch { PdaStyle.Zone => Skin.TabStart, PdaStyle.Console => 5f, _ => 6f };
        int place = 0, count = Enumerable.Range(0, _tabs.Length).Count(i => Plugin.Settings.Shows((PdaPage)i));
        const float key = 34f, dockTop = 253f;
        float dock = PageWidth - 6f - count * key;
        if (Skin.IsSlate) Skin.Round(Box(on, dock - 4f, dockTop - 2f, count * key + 8f, 32f, Palette.Panel), Palette.Case, 9f);
        _unread = null;
        for (int i = 0; i < _tabs.Length; i++)
        {
            string name = TabNames[i];
            var page = (PdaPage)i;
            _tabs[i] = null;
            if (!Plugin.Settings.Shows(page)) continue;
            Spot at = Skin.Kind switch
            {
                PdaStyle.Command => new(5f + place++ * (425.3f / count), 22f, 425.3f / count - 2f, 19.5f), PdaStyle.Slate => new(dock + place++ * key + 2f, dockTop, key - 4f, 28f), PdaStyle.Console => new(x, 269f, wide[i], PageHeight - 269f),
                PdaStyle.Zone => new(x, 3f, wide[i], 21f), PdaStyle.Handheld => new(x, Skin.Bottom + 1f, wide[i], 18f), _ => new(0f, 3f + place++ * Skin.TabStep, 50f, Skin.TabStep - 2f),
            };
            Graphic?[] back, edges = [];
            Image top;
            RawImage? sign = null;
            Spot text = at with { X = at.X + 3f, Wide = at.Wide - 6f };
            float size = 13f;
            if (Skin.IsZone)
            {
                back = [Picture(on, _slantLeft, x, at.Y, slant, at.High, Palette.Raised), Box(on, x + slant, at.Y, at.Wide - 2f * slant, at.High, Palette.Raised), Picture(on, _slantRight, x + at.Wide - slant, at.Y, slant, at.High, Palette.Raised)];
                edges = [Picture(on, _slantLine, x, at.Y, slant, at.High, Palette.Edge), Picture(on, _slantLine, x + at.Wide - slant, at.Y, slant, at.High, Palette.Edge)];
                top = Box(on, x + slant, at.Y, at.Wide - slant, 1.6f, Palette.Accent);
                text = text with { Y = at.Y + 0.5f };
                x += at.Wide - slant + 1.5f;
            }
            else
            {
                Image ground = Box(on, at.X, at.Y, at.Wide, at.High, Palette.Raised);
                back = [ground];
                if (Skin.IsHandheld) Skin.Edge(ground);
                Skin.Round(ground, Palette.Panel, 7f);
                top = Skin.IsField ? Box(on, 0f, at.Y, 2.6f, at.High, Palette.Accent) : Skin.IsHandheld ? Box(on, at.X + 1f, at.Y - 1.2f, at.Wide - 2f, 2.4f, Palette.Raised) : Box(on, at.X, at.Y, 0f, 0f, Palette.Raised);
                if (Skin.HasRail)
                {
                    sign = Picture(on, _signs, at.X + 15.5f, at.Y + 4.5f, 20f, 20f, Palette.Ash);
                    if (sign != null) sign.uvRect = new Rect(i / 8f, 0f, 1f / 8f, 1f);
                    text = new Spot(at.X + 2f, at.Y + 25.5f, 48f, 14f);
                    size = 10.5f;
                }
                else if (Skin.IsCommand || Skin.IsSlate)
                {
                    float big = Skin.IsSlate ? 19f : 14f;
                    sign = Picture(on, _signs, Skin.IsSlate ? at.X + (at.Wide - big) / 2f : at.X + 7f, at.Y + (at.High - big) / 2f, big, big, Palette.Ash);
                    if (sign != null) sign.uvRect = new Rect(i / 8f, 0f, 1f / 8f, 1f);
                    text = text with { X = at.X + 20f, Wide = at.Wide - 24f };
                }
                x += at.Wide + 1.5f;
            }
            Tab tab = _tabs[i] = new Tab { Back = back, Edges = edges, Top = top, Sign = sign, Text = Text(on, text.X, text.Y, text.Wide, text.High, size, Palette.Ash, TextAlignmentOptions.Center, name) };
            tab.Text.enabled = !Skin.IsSlate || tab.Sign == null; // the dock has only signs, and the name of the page is on top
            // A little wider than it looks: up to the edge of the screen, and down to it on the handheld.
            Spot hit = Skin.IsZone ? new(at.X + slant / 2f, 0f, at.Wide - slant, at.Y + at.High) : at;
            Buttons.Add(tab.Button = new ScreenButton(() => $"tab {name}", hit.X, hit.Y, hit.Wide, hit.High, () => true, () => _actions.Open(page)) { Does = DeviceUnit.For(page), Hover = over => { tab.Over = over; ColourTabs(); } });
            if (page == PdaPage.Notices) _unread = Skin.IsSlate ? Box(on, at.X + 22f, at.Y + 4f, 5f, 5f, Palette.Rust) : Skin.HasRail ? Box(on, at.X + 38f, at.Y + 5f, 5f, 5f, Palette.Rust) : Box(on, at.X + at.Wide - (Skin.IsZone ? 13f : 8f), at.Y + 4f, 4f, 4f, Palette.Rust);
        }
        if (_unread != null) _unread.enabled = false;
        _tabsFit = ("", 0);
    }

    private (string Tasks, int Clock) _tabsFit;

    /// <summary>
    /// The number of tasks can have three digits, and the game's letters are wider than those of the preview. In the Zone the tabs share the room between
    /// the place and the clock, each with the same space around its name. Elsewhere their size is fixed, and only the letters get a little smaller.
    /// </summary>
    private void FitTabs()
    {
        TextMeshProUGUI? tasks = _tabs[(int)PdaPage.Tasks]?.Text;
        string name = Tasks.Total == 0 ? "Tasks" : $"Tasks {Tasks.Total}";
        var now = (name, _clock.text.Length);
        if (_tabsFit == now) return;
        _tabsFit = now;
        if (!Skin.IsZone)
        {
            if (tasks != null) Fit(tasks, name, Skin.HasRail ? 10.5f : 13f, Skin.HasRail ? 40f : Skin.IsHandheld ? 64f : 56f, false);
            return;
        }
        if (tasks != null) Set(tasks, name);
        const float slant = 8f, overlap = slant - 1.5f, least = 14f, most = 22f, size = 13f;
        float[] wide = new float[_tabs.Length];
        int tabs = 0;
        for (int i = 0; i < _tabs.Length; i++)
        {
            if (_tabs[i]?.Text is not { } text) continue;
            tabs++;
            text.fontSize = size;
            wide[i] = text.GetPreferredValues(text.text).x;
        }
        float x = Skin.TabStart, room = Skin.Clock.X + Skin.Clock.Wide - _clock.GetPreferredValues(_clock.text).x - 4f - overlap - x, names = wide.Sum();
        float small = Mathf.Clamp((room - least * tabs) / names, 0.75f, 1f), space = Mathf.Clamp((room - names * small) / tabs, 0f, most);
        for (int i = 0; i < _tabs.Length; i++)
        {
            if (_tabs[i] is not { } tab) continue;
            float all = wide[i] * small + space + overlap;
            tab.Text.fontSize = size * small;
            Lay(tab.Text, x, all);
            Lay(tab.Back[0], x, slant);
            Lay(tab.Back[1], x + slant, all - 2f * slant);
            Lay(tab.Back[2], x + all - slant, slant);
            Lay(tab.Edges[0], x, slant);
            Lay(tab.Edges[1], x + all - slant, slant);
            Lay(tab.Top, x + slant, all - slant);
            if (tab.Button is { } button) (button.X, button.Width) = (x + slant / 2f, all - slant);
            if (i == (int)PdaPage.Notices) Lay(_unread, x + all - 13f, 4f);
            x += all - overlap;
        }
        Touched = true;
    }

    private static void Lay(Graphic? part, float x, float wide)
    {
        if (part == null) return;
        RectTransform at = part.rectTransform;
        at.anchoredPosition = new Vector2(x, at.anchoredPosition.y);
        at.sizeDelta = new Vector2(wide, at.sizeDelta.y);
    }

    private readonly Image _shade;
    private float _light = -1f, _picked = 1f;

    /// <summary>1 is normal. Returns true when it changed.</summary>
    public bool SetLight(float light)
    {
        _picked = light;
        // The plain glass has no light of its own to change, so there the page itself follows, in steps: it is drawn again for each.
        if (_surface[0] is { Glows: false }) light *= ScreenGlow.Stepped(RoomLight.Now);
        if (Mathf.Approximately(light, _light)) return false;
        _light = light;
        _shade.color = new Color(0f, 0f, 0f, 1f - Mathf.Clamp01(Palette.Light * light));
        return true;
    }

    private readonly MeshRenderer[] _panes = new MeshRenderer[2];
    private bool _mirrors;

    /// <summary>Without reflections the glass is a plain, unlit one, which is another material.</summary>
    private void MakeGlass()
    {
        _mirrors = Plugin.Settings.Reflections.Value > 0f;
        for (int i = 0; i < 2; i++)
        {
            Glass? before = _surface[i];
            _surface[i] = new Glass(_picture, _plain);
            _surface[i].Crack(_cracks.Glass, _cracks.Relief);
            _panes[i].sharedMaterial = _surface[i].Material;
            before?.Destroy();
        }
    }

    private readonly ScreenCracks _cracks;

    /// <summary>Every frame, also while it is put away: how worn this PDA is. Returns true when the page looks different.</summary>
    /// <param name="id">Of the item, each has its own cracks.</param>
    /// <param name="wear">0 is new, 1 as worn as it gets.</param>
    public bool Damage(string id, float wear)
    {
        // Nothing glows behind the cracks while the screen is dark. There only light that falls on them shows them, see Glass.
        bool changed = _cracks.Update(id, wear, _boot.Stage == BootStage.Dark ? 0f : _power.Lit, out bool glass);
        if (glass) foreach (Glass surface in _surface) surface.Crack(_cracks.Glass, _cracks.Relief);
        return changed;
    }

    /// <summary>What the glass mirrors, with the light of this moment.</summary>
    /// <param name="body">The way the player's body faces, upright.</param>
    public void UpdateGlass(Camera camera, Quaternion body, float dt)
    {
        _room.Update(camera, _picked, dt);
        float hidden = _mirrors ? Shadow.Update(_glass[_shownGlass], Unit.Screen.Width, Unit.Screen.Height, camera, body, _room.Sunshine, dt) : 0f;
        foreach (Glass surface in _surface) surface.Update(camera, hidden, dt);
    }

    private readonly RoomLight _room = new();

    /// <summary>The player's own shape on the glass.</summary>
    public GlassShadow Shadow { get; } = new();

    private readonly Transform[] _glass = new Transform[2];
    private readonly Glass[] _surface = new Glass[2];
    private readonly MeshFilter[] _shapes = new MeshFilter[2];
    private Vector3 _inFront;
    private int _shownGlass;

    /// <summary>
    /// Upscaling and anti-aliasing build a picture partly from earlier ones. They follow the PDA, but cannot see
    /// that a text scrolls on it, so old lines stayed visible. There are two identical glasses, one of them far out
    /// of view. Changing them over makes the screen look new to the game, and it forgets the old picture. Not for the sign that
    /// blinks on the dark screen: there every change was a flicker of the whole glass.
    /// </summary>
    private void PlaceGlass(Vector3 right)
    {
        if (_refresh.IsFresh && !_power.IsDark) _shownGlass = 1 - _shownGlass;
        _glass[_shownGlass].localPosition = _inFront;
        Transform hidden = _glass[1 - _shownGlass];
        hidden.position = _glass[_shownGlass].position + right * 3f;
    }

    /// <summary>Every frame, before the game draws: draws the page again when that is needed.</summary>
    /// <param name="changed">Something on it moves.</param>
    public void Draw(bool changed, Vector3 right, float dt)
    {
        bool live = Viewfinder.IsOpen || _page == PdaPage.Map && !_notice.enabled || _page == PdaPage.Stats, due = _refresh.Step(changed, live, dt) | _boot.IsOn; // the start-up in every frame, or its bar would move unevenly
        if (_camera.enabled != due) _camera.enabled = due;
        Stats.Draw(due);
        PlaceGlass(right);
    }

    /// <summary>The page itself, for the drops on the glass.</summary>
    public Texture PageTexture => _picture;

    /// <summary>The middle of the glass on the PDA.</summary>
    public Vector3 Middle => _inFront;

    /// <summary>The PDA is put away: the screen is kept for the next time, and costs nothing until then.</summary>
    public void Rest()
    {
        _camera.enabled = false;
        _room.Rest();
        EndBoot();
        if (Skin.Kind != Plugin.Settings.Style) Build();
        Stats.Pause();
        Layers.Close("PDA away");
        Point(false, 0f, 0f);
        (_parts, _walk) = (0, null);
        _refresh.Reset();
    }

    /// <summary>False after the game has removed it, at the end of a raid.</summary>
    public bool IsAlive => _root != null && _picture != null;

    /// <summary>The size of the page, which is also the area of the pointer.</summary>
    public const float PageWidth = PixelsWide / UiScale, PageHeight = PixelsHigh / UiScale;

    private readonly RawImage? _pointer;
    private readonly RectTransform? _pointerPlace;
    private PagePointer? _pointerLook;
    private Color _pointerPage;
    private float _pointedX = float.NaN, _pointedY; // where it was the last time
    private float _pickedX, _pickedY; // where it was when it last picked something
    private const float Trembles = 3f; // so far a hand on the wheel or the keys moves the mouse without wanting to

    /// <summary>Shows the pointer there, and lights up what is under it. Returns true when something changed.</summary>
    public bool Point(bool visible, float x, float y)
    {
        visible &= !IsBooting;
        bool changed = false;
        if (_pointer != null && _pointer.enabled != visible) { _pointer.enabled = visible; changed = true; }
        PagePointer look = Plugin.Settings.Pointer;
        if (visible && _pointer != null && _pointerPlace != null && (look != _pointerLook || _pointerPage != Palette.Accent))
        {
            (_pointerLook, _pointerPage) = (look, Palette.Accent);
            (float u, float v) = look.Cell;
            _pointer.uvRect = new Rect(u, v, 1f / PagePointer.Columns, 1f / PagePointer.Rows);
            _pointerPlace.sizeDelta = new Vector2(look.Side, look.Side);
            _pointer.color = look.Colour is { } own ? new Color(own.R, own.G, own.B) : Palette.Accent;
            changed = true;
        }
        // What it points with lies on the place, and not its corner.
        var place = new Vector2(x - look.TipX, -(y - look.TipY));
        if (_pointerPlace != null && visible && _pointerPlace.anchoredPosition != place) { _pointerPlace.anchoredPosition = place; changed = true; }
        ScreenButton? under = visible ? ButtonAt(x, y) : null;
        bool other = under != _hovered;
        if (other)
        {
            _hovered?.Hover?.Invoke(false);
            _hovered = under;
            under?.Hover?.Invoke(true);
            changed = true;
        }
        if (visible && (x != _pointedX || y != _pointedY))
        {
            if (!float.IsNaN(_pointedX) && (other || Math.Abs(x - _pickedX) + Math.Abs(y - _pickedY) > Trembles))
            {
                (_pickedX, _pickedY) = (x, y);
                under?.Points?.Invoke();
            }
            if (_page == PdaPage.Settings && !float.IsNaN(_pointedX)) Apps.PointerWent(_pointedX, _pointedY, x, y);
            (_pointedX, _pointedY) = (x, y);
        }
        Tasks.Pointed = visible && under == null && _page == PdaPage.Tasks && InWindow(x, y) ? Tasks.At(WindowY(y)) : -1;
        return changed;
    }

    /// <summary>The page went on under the pointer: what lies there now is picked.</summary>
    public void PointAgain()
    {
        if (_pointer is not { enabled: true } || float.IsNaN(_pointedX)) return;
        (_pickedX, _pickedY) = (_pointedX, _pointedY);
        ButtonAt(_pointedX, _pointedY)?.Points?.Invoke();
    }

    public ScreenButton? ButtonAt(float x, float y)
    {
        if (Viewfinder.IsOpen) return Viewfinder.ButtonAt(x, y);
        if (Update.IsOpen) return Update.ButtonAt(x, y);
        for (int i = Buttons.Count - 1; i >= 0; i--)
            if (Buttons[i].Contains(x, y) && Buttons[i].Shown) return Buttons[i];
        return null;
    }

    public bool InWindow(float x, float y) => !Update.IsOpen && x > Skin.Left && x < Skin.Right && y > Skin.Top && y < Skin.Bottom;

    /// <summary>The place on the page's own window: from its top left corner.</summary>
    public float WindowY(float y) => y - Skin.Top;

    /// <summary>The place on the page's own window: from its middle, up is positive.</summary>
    public float FromMiddleX(float x) => x - (Skin.Left + Skin.Right) / 2f;
    public float FromMiddleY(float y) => (Skin.Top + Skin.Bottom) / 2f - y;

    private void ColourTabs()
    {
        for (int i = 0; i < _tabs.Length; i++)
        {
            if (_tabs[i] is not { } tab) continue;
            bool shown = i == (int)_page;
            (Color ground, Color text) = Skin.Kind switch
            {
                PdaStyle.Command => (shown ? Palette.Accent : tab.Over ? Palette.Raised : Palette.Panel, shown ? Palette.Ink : tab.Over ? Palette.Text : Palette.Soft),
                PdaStyle.Slate => (shown ? Palette.Accent : tab.Over ? Palette.Line : Palette.Panel, shown ? Palette.Ink : tab.Over ? Palette.Text : Palette.Soft),
                PdaStyle.Console => (shown ? Palette.Accent : tab.Over ? Palette.Line : Palette.Raised, shown ? Palette.Ink : tab.Over ? Palette.Text : Palette.Soft),
                PdaStyle.Handheld => (shown || tab.Over ? Palette.Raised : Palette.Panel, shown || tab.Over ? Palette.Text : Palette.Soft),
                PdaStyle.Field => (shown ? Palette.Raised : tab.Over ? Palette.Case : Palette.Panel, shown ? Palette.Accent : tab.Over ? Palette.Text : Palette.Ash),
                _ => (shown ? Palette.Raised : tab.Over ? Palette.Panel : Palette.Case, shown ? Palette.Bright : tab.Over ? Palette.Text : Palette.Ash),
            };
            foreach (Graphic? back in tab.Back) if (back != null) back.color = ground;
            foreach (Graphic? edge in tab.Edges) if (edge != null) edge.color = shown ? Palette.Edge : Palette.Line;
            tab.Top.enabled = shown;
            tab.Text.color = text;
            if (tab.Sign != null) tab.Sign.color = text;
        }
    }

    private PageColours _colours;

    /// <summary>Those the page has now. After a change of theme they stay the old ones until it is dark.</summary>
    public PageColours Colours => _colours;

    /// <summary>Takes over what was changed in the settings, wherever that was. Returns true when the page looks different.</summary>
    /// <param name="lit">The screen is on, so another interface comes with a restart. Else it is there at once.</param>
    /// <param name="built">The page was made anew.</param>
    public bool Follow(Settings settings, bool lit, out bool built)
    {
        bool changed = built = _late;
        _late = false;
        if (_mirrors != settings.Reflections.Value > 0f) { MakeGlass(); changed = true; }
        if (_rows != null && _rows.enabled != settings.Lines.Value) { _rows.enabled = settings.Lines.Value; changed = true; }
        Tasks.Filter(settings.TasksHere.Value, settings.TasksAny.Value, settings.TasksOther.Value);
        if (settings.Style != Skin.Kind && !_boot.IsOn)
        {
            if (lit) _boot.Start();
            else { Build(); built = true; }
            return true;
        }
        if ((_hasSign != NeedsBattery || _tabsShown != settings.ShownPages) && !_boot.IsOn) { Build(); return built = true; }
        // The old page closes in its own colours.
        if (_colours == settings.Colours || settings.Style != Skin.Kind) return changed;
        _colours = settings.Colours;
        Color[] before = Palette.All;
        Palette.Use(_colours);
        _camera.backgroundColor = Palette.Ink; // behind the see-through parts of the map
        Recolour(before, Palette.All);
        ColourTabs();
        Apps.Fill();
        return true;
    }

    /// <summary>Everything has one of the palette's colours, so each is changed for the new one. The map keeps its own.</summary>
    private void Recolour(Color[] before, Color[] after)
    {
        // Asking the game once for all of them is much quicker than going from part to part.
        foreach (RectTransform? page in new[] { _under, _over })
        foreach (Graphic graphic in page!.GetComponentsInChildren<Graphic>(true))
        {
            Color now = graphic.color;
            for (int i = 0; i < before.Length; i++)
            {
                Color c = before[i];
                if (Math.Abs(c.r - now.r) + Math.Abs(c.g - now.g) + Math.Abs(c.b - now.b) >= 0.0005f) continue;
                graphic.color = new Color(after[i].r, after[i].g, after[i].b, now.a);
                break;
            }
        }
    }

    public void Show(PdaPage page)
    {
        _page = page;
        for (int i = 0; i < PdaPages.Count; i++)
        {
            bool shown = i == (int)page;
            _panels[i]?.SetActive(shown);
        }
        if (page != PdaPage.Map) Layers.Close("another page");
        if (page != PdaPage.Settings) Apps.Rest();
        ColourTabs();
    }

    /// <summary>A mark on the tab: something was finished and not looked at yet.</summary>
    public void MarkUnread(bool unread)
    {
        if (_unread == null || _unread.enabled == unread) return;
        _unread.enabled = unread;
        Touched = true;
    }

    /// <summary>Whether the screen's font can show this sign.</summary>
    internal bool Has(char sign)
    {
        try { return _font != null && _font.HasCharacter(sign, true, false); }
        catch (Exception) { return false; }
    }

    /// <summary>What the screen shows while it is switched on or off. Returns true while that moves.</summary>
    public bool SetPower(PowerSwitch power) => _power.Show(power.State, power.Progress);

    /// <summary>The lines around the window, and what lies on the map. Every frame.</summary>
    public void UpdateBars(in PageState now)
    {
        string page = TabNames[(int)_page];
        string place = Skin.Kind switch { PdaStyle.Handheld or PdaStyle.Slate => $"{page}, {now.Place}", PdaStyle.Console => $"{now.Place} / {page}", _ => now.Place };
        if (_placeName.text != place) Fit(_placeName, place, 12.5f, Skin.Place.Wide, false);
        FitTabs();
        _context.Show(this, now);
        _sign?.Show(now.Battery, now.Blinks);
        _foot.Show(this, now);
        if (PdaMap.Now == null) Layers.Close("no map");
        else if (!Plugin.Settings.LayersList.Value) Layers.Close("the list is switched off");
        Layers.Fill();
        _pad.Show(_page == PdaPage.Map && !Layers.IsOpen && now.Zoom != null && Plugin.Settings.MapButtons.Value && Plugin.Settings.UsesPointer.Value, now.Moved);
        switch (_page)
        {
            case PdaPage.Map when now.Zoom is { } zoom: _bar.Show(1f - zoom, 0.12f); break;
            case PdaPage.Tasks: _bar.Show(Tasks.Place, Tasks.Size); break;
            case PdaPage.Notices: _bar.Show(Notices.Scrolling.Place, Notices.Scrolling.Size); break;
            case PdaPage.Stats: _bar.Show(Stats.Scrolling.Place, Stats.Scrolling.Size); break;
            case PdaPage.Settings: _bar.Show(Apps.Scrolled, Apps.Part); break;
            default: _bar.Show(0f, 1f); break;
        }
    }

    internal static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text == text) return;
        label.text = text;
        Touched = true;
    }

    /// <summary>Sets a text and makes its letters just so small that it fits: the game's are wider than those of the preview. What is still too long ends in dots.</summary>
    /// <param name="resize">False: the part keeps its own width, as for a text in the middle of it.</param>
    internal void Fit(TextMeshProUGUI label, string text, float size, float room, bool resize = true)
    {
        Set(label, text);
        label.fontSize = size * Skin.LetterSize;
        float wide = label.GetPreferredValues(text).x;
        if (wide > room) label.fontSize *= Math.Max(0.75f, (room - 0.5f) / wide);
        // Only then: when it just fits, a rounding could already cost it the last letter.
        label.overflowMode = wide * 0.75f > room ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
        if (resize) label.rectTransform.sizeDelta = new Vector2(Math.Max(1f, room + 1f), label.rectTransform.sizeDelta.y);
    }

    /// <summary>Something on the page looks different since this was last set back. See PlaceGlass.</summary>
    internal static bool Touched { get; set; }

    private static bool? _bright;

    /// <summary>
    /// Interface colours can come out of the game much brighter than they were set: dark greys turned light green.
    /// This draws one known grey and looks at what arrives. Returns true when colours have to be converted first.
    /// </summary>
    private bool MeasureColours(Camera camera, RectTransform canvas)
    {
        const float set = 0.2f;
        if (_bright is { } known) return known;
        try
        {
            Image probe = Box(canvas, 0f, 0f, 500f, 400f, new Color(set, set, set));
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = _picture;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try { pixel.ReadPixels(new Rect(PixelsWide / 2, PixelsHigh / 2, 1, 1), 0, 0); }
            finally { RenderTexture.active = before; }
            pixel.Apply();
            float got = pixel.GetPixel(0, 0).g;
            UnityEngine.Object.DestroyImmediate(probe.gameObject);
            UnityEngine.Object.Destroy(pixel);
            bool bright = got is < 0.12f or > 0.33f; // too dark means nothing was drawn: go by what the raid video showed
            Plugin.Logger.LogInfo($"Screen colours: set {set:F2}, got {got:F2}, {(bright ? "correcting them" : "right as they are")}");
            _bright = bright;
            return bright;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Screen colours could not be measured, correcting them: {e.Message}");
            return true;
        }
    }

    /// <summary>Shown where the map belongs while there is no map.</summary>
    public void SetNotice(string text)
    {
        Set(_notice, text);
        bool shown = text.Length > 0;
        if (_notice.enabled != shown) _notice.enabled = shown;
    }

    public void SetTimes(string raidLeft, bool late, string clock)
    {
        // Beside the battery and on the rail there is less room for the half of the day.
        if ((_hasSign || Skin.HasRail) && clock.Length > 3 && clock[^1] == 'M') clock = $"{clock[..^3]}<size=65%> {clock[^2..]}</size>";
        Set(_clock, clock);
        if (_raid.text == raidLeft) return;
        Set(_raid, raidLeft);
        _raid.color = late ? Palette.Rust : Palette.Text;
        _raidName.enabled = raidLeft.Length > 0;
        if (Skin.IsHandheld) Skin.Show(_raidBox!, raidLeft.Length > 0);
        if (!Skin.HasRail) _raidName.rectTransform.anchoredPosition = new Vector2(Skin.Raid.X + Skin.Raid.Wide - 80f - _raid.GetPreferredValues(raidLeft).x, _raidName.rectTransform.anchoredPosition.y);
    }

    /// <summary>The game's own fonts, which also have the letters of the game's other languages.</summary>
    /// <param name="plain">The one without corners, as on an old desktop.</param>
    private static TMP_FontAsset? FindFont(bool plain)
    {
        if (_found == null)
        {
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>(); // looking through everything that is loaded takes long
            string[] unwanted = ["bold", "italic", "light", "don't use"];
            _found = fonts.Where(f => f.name.Contains("bender", StringComparison.OrdinalIgnoreCase)
                    && !unwanted.Any(u => f.name.Contains(u, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(f => f.name.Length).FirstOrDefault() ?? TMP_Settings.defaultFontAsset;
            // The game keeps this one for letters that its own font does not have.
            _plainFont = fonts.FirstOrDefault(f => f.name.Contains("Arial - Normal", StringComparison.OrdinalIgnoreCase)) ?? fonts.FirstOrDefault(f => f.name == "LiberationSans SDF");
            if (_plainFont != null) _ = Latin; // looks through its letters now, during loading, and not at the first restart as a handheld
            Plugin.Logger.LogInfo($"PDA font: {(_found == null ? "none" : _found.name)}, plain: {(_plainFont == null ? "none" : _plainFont.name)}, from: {string.Join(" | ", fonts.Select(f => f.name))}");
        }
        return plain && _plainFont != null && Latin ? _plainFont : _found;
    }

    /// <summary>The plain font cannot be trusted with other letters, so those languages keep the game's own.</summary>
    private static bool Latin
    {
        get
        {
            try { return _plainFont!.HasCharacter('A', true, false) && Traders.Letters.All(c => c < 128 || _plainFont!.HasCharacter(c, true, false)); }
            catch (Exception) { return false; }
        }
    }

    private static TMP_FontAsset? _found, _plainFont;

    /// <summary>Places something by its top left corner, measured from the parent's.</summary>
    internal static RectTransform Place(Transform parent, float x, float y, float width, float height)
    {
        var part = new GameObject("Part", Il2CppType.Of<RectTransform>()) { layer = UiLayer };
        part.transform.SetParent(parent, false);
        var rect = part.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, -y);
        return rect;
    }

    internal static Image Box(Transform parent, float x, float y, float width, float height, Color color)
    {
        var image = Place(parent, x, y, width, height).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    internal static RawImage? Picture(Transform parent, Texture2D? texture, float x, float y, float width, float height, Color color)
    {
        if (texture == null) return null;
        var image = Place(parent, x, y, width, height).gameObject.AddComponent<RawImage>();
        image.texture = texture;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>One of the small pictures. Null when they could not be loaded.</summary>
    internal static RawImage? Sign(Transform parent, Icon icon, float x, float y, float size, Color color)
    {
        RawImage? image = Picture(parent, _icons, x, y, size, size, color);
        if (image != null) SetIcon(image, icon);
        return image;
    }

    internal static void SetIcon(RawImage image, Icon icon) => image.uvRect = new Rect((int)icon % 4 / 4f, 0.75f - (int)icon / 4 / 4f, 0.25f, 0.25f);

    internal TextMeshProUGUI Text(Transform parent, float x, float y, float width, float height, float size, Color color, TextAlignmentOptions align, string text = "")
    {
        var label = Place(parent, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) label.font = _font;
        label.fontSize = size * Skin.LetterSize;
        label.color = color;
        label.alignment = align;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = text;
        return label;
    }

    /// <summary>A sentence in the middle of a page. What is too long for the page goes on in the next line: the game's letters are wider than those of the preview.</summary>
    internal TextMeshProUGUI Note(Transform parent, float x, float y, float width, float height, float size, Color color, TextAlignmentOptions align)
    {
        const float side = 8f;
        TextMeshProUGUI note = Text(parent, x + side, y, width - 2f * side, height, size, color, align);
        note.textWrappingMode = TextWrappingModes.Normal;
        return note;
    }

    /// <summary>The screen camera only sees the UI layer; markers that Dynamic Maps adds later must be on it too.</summary>
    public void ShowNewParts()
    {
        // Going through a whole map takes time, so only when something was added, and now and then for what was swapped.
        if (_walk != null) return;
        int parts = Host.hierarchyCount;
        if (parts == _parts && Time.time < _nextParts) return;
        _hurries = _parts == 0;
        (_parts, _nextParts) = (parts, Time.time + 3f);
        (_walk, _walked) = (Host.GetComponentsInChildren<Transform>(true), 0);
    }

    /// <summary>Every frame: goes on with that, a little at a time. The first time the map waits for it.</summary>
    public void GoOnWithParts()
    {
        if (_walk == null) return;
        long end = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency * (_hurries ? 30 : 4) / 10000;
        while (_walked < _walk.Count)
        {
            Transform part = _walk[_walked++];
            if (part == null) continue; // removed since
            GameObject thing = part.gameObject;
            if (thing.layer != UiLayer) thing.layer = UiLayer;
            if (_walked % 16 == 0 && System.Diagnostics.Stopwatch.GetTimestamp() > end) return;
        }
        _walk = null;
        PdaMap.Dress(Host);
    }

    private IList<Transform>? _walk;
    private int _walked;
    private bool _hurries;

    private int _parts;
    private float _nextParts;

    public void Destroy()
    {
        if (_camera != null) _camera.targetTexture = null;
        if (_picture != null) { _picture.Release(); UnityEngine.Object.Destroy(_picture); }
        foreach (Glass? surface in _surface) surface?.Destroy();
        _cracks.Destroy();
        Shadow.Destroy();
        Stats.Destroy();
        if (_root != null) UnityEngine.Object.Destroy(_root);
    }
}
