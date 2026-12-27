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
    public const float Width = 0.185f, Height = 0.122f;
    private const int PixelsWide = 1480, PixelsHigh = 976, UiLayer = 5;
    private const float UiScale = 3.4f, BarHeight = 26f, FootHeight = 21f; // UiScale sets how large all texts are

    private readonly GameObject _root;
    private readonly Camera _camera;
    private readonly RenderTexture _picture;
    private readonly HashSet<IntPtr> _outlined = [];
    private bool _reported;

    private readonly TMP_FontAsset? _font;
    private readonly GameObject?[] _panels = new GameObject?[PdaPages.Count]; // the map has none
    private readonly TextMeshProUGUI[] _tabs = new TextMeshProUGUI[PdaPages.Count];
    private readonly Image[] _fills = new Image[PdaPages.Count];
    private readonly Image _unread;
    private readonly TextMeshProUGUI _raid, _clock, _raidName, _notice;
    private readonly ScreenFoot _foot;
    private PdaPage _page;

    private static readonly (string Name, float Width)[] Tabs = [("Map", 42f), ("Tasks", 68f), ("Notifications", 106f), ("Stats", 48f)];

    public RectTransform Host { get; }

    public TaskListView Tasks { get; }
    public NoticeListView Notices { get; }
    public StatsView Stats { get; }

    /// <param name="front">How far the glass is in front of the tablet's middle.</param>
    public PdaScreen(Transform device, float front)
    {
        _picture = new RenderTexture(PixelsWide, PixelsHigh, 24, RenderTextureFormat.ARGB32)
        {
            name = "FieldTerminal screen", filterMode = FilterMode.Trilinear, useMipMap = true, autoGenerateMips = true, anisoLevel = 8,
        };
        _picture.Create();
        try { _picture.mipMapBias = -0.5f; }
        catch (Exception e) { Plugin.Logger.LogWarning($"The screen stays a little softer: {e.Message}"); }

        _root = new GameObject("FieldTerminal screen");
        UnityEngine.Object.DontDestroyOnLoad(_root);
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

        var canvasObject = new GameObject("Canvas", Il2CppType.Of<RectTransform>()) { layer = UiLayer };
        canvasObject.transform.SetParent(_root.transform, false);
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 1f;
        canvas.scaleFactor = UiScale;
        var canvasRect = canvasObject.GetComponent<RectTransform>();
        float width = PixelsWide / UiScale, height = PixelsHigh / UiScale;
        float viewHeight = height - BarHeight - FootHeight;
        _font = FindFont();
        Palette.Use(MeasureColours(camera, canvasRect));

        _notice = Text(canvasRect, 0f, BarHeight + viewHeight / 2f - 10f, width, 20f, 14f, Palette.Ash, TextAlignmentOptions.Center);

        // The host has a fixed size, so Dynamic Maps can use it before the first layout pass.
        var hostObject = new GameObject("Map", Il2CppType.Of<RectTransform>()) { layer = UiLayer };
        hostObject.transform.SetParent(canvasObject.transform, false);
        Host = hostObject.GetComponent<RectTransform>();
        Host.sizeDelta = new Vector2(width, viewHeight);
        Host.anchoredPosition = new Vector2(0f, (FootHeight - BarHeight) / 2f);
        hostObject.AddComponent<RectMask2D>();

        // The other pages cover the map instead of replacing it, so Dynamic Maps keeps following the player.
        RectTransform Panel(PdaPage page)
        {
            RectTransform panel = Box(canvasRect, 0f, BarHeight, width, viewHeight, Palette.Ink).rectTransform;
            _panels[(int)page] = panel.gameObject;
            panel.gameObject.AddComponent<RectMask2D>();
            return panel;
        }
        Tasks = new TaskListView(this, Panel(PdaPage.Tasks), width, viewHeight);
        Notices = new NoticeListView(this, Panel(PdaPage.Notices), width, viewHeight);
        Stats = new StatsView(this, Panel(PdaPage.Stats), width, viewHeight);

        Box(canvasRect, 0f, 0f, width, BarHeight, Palette.Panel);
        Box(canvasRect, 0f, BarHeight - 0.8f, width, 0.8f, Palette.Line);
        float x = 0f;
        for (int i = 0; i < Tabs.Length; i++)
        {
            (string name, float wide) = Tabs[i];
            _fills[i] = Box(canvasRect, x, 0f, wide, BarHeight, Palette.Bone);
            _tabs[i] = Text(canvasRect, x, 0f, wide, BarHeight, 13.5f, Palette.Ash, TextAlignmentOptions.Center, name);
            x += wide;
        }
        _unread = Box(canvasRect, Tabs[0].Width + Tabs[1].Width + Tabs[2].Width - 7f, 5f, 4.5f, 4.5f, Palette.Brass);
        _unread.enabled = false;
        _raidName = Text(canvasRect, width - 175f, 0f, 45f, BarHeight, 13f, Palette.Ash, TextAlignmentOptions.Right, "Raid");
        _raid = Text(canvasRect, width - 126f, 0f, 50f, BarHeight, 13.5f, Palette.Text, TextAlignmentOptions.Left);
        Text(canvasRect, width - 84f, 0f, 36f, BarHeight, 13f, Palette.Ash, TextAlignmentOptions.Right, "Time");
        _clock = Text(canvasRect, width - 44f, 0f, 40f, BarHeight, 13.5f, Palette.Text, TextAlignmentOptions.Left);
        _foot = new ScreenFoot(this, canvasRect, height - FootHeight, width, FootHeight);
        camera.backgroundColor = Palette.Ink;
        // Lies over everything, so the map and the trader pictures keep their details. See Palette.Dim.
        _shade = Box(canvasRect, 0f, 0f, width, height, Color.black);
        SetLight(Plugin.Settings.Brightness.Value);
        LayTabs();
        Show(PdaPage.Map);

        Shader? shader = Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default");
        if (shader == null) throw new InvalidOperationException("No shader found for the PDA screen");
        Plugin.Logger.LogInfo($"Screen shader: {shader.name}");
        _inFront = new Vector3(0f, 0f, -front);
        for (int i = 0; i < 2; i++)
        {
            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(glass.GetComponent<Collider>());
            glass.transform.SetParent(device, false);
            glass.transform.localPosition = _inFront;
            glass.transform.localScale = new Vector3(Width, Height, 1f);
            var renderer = glass.GetComponent<Renderer>();
            renderer.material = new Material(shader) { mainTexture = _picture };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            _glass[i] = glass.transform;
        }
    }

    private readonly Image _shade;
    private float _light = -1f;

    /// <summary>1 is normal. Returns true when it changed.</summary>
    public bool SetLight(float light)
    {
        if (Mathf.Approximately(light, _light)) return false;
        _light = light;
        _shade.color = new Color(0f, 0f, 0f, 1f - Mathf.Clamp01(Palette.Light * light));
        return true;
    }

    private readonly Transform[] _glass = new Transform[2];
    private readonly Vector3 _inFront;
    private int _shownGlass;

    /// <summary>
    /// Upscaling and anti-aliasing build a picture partly from earlier ones. They follow the tablet, but cannot see
    /// that a text scrolls on it, so old lines stayed visible. There are two identical glasses, one of them far out
    /// of view. Changing them over makes the screen look new to the game, and it forgets the old picture.
    /// </summary>
    public void PlaceGlass(Vector3 right, bool contentMoves)
    {
        if (contentMoves) _shownGlass = 1 - _shownGlass;
        _glass[_shownGlass].localPosition = _inFront;
        Transform hidden = _glass[1 - _shownGlass];
        hidden.position = _glass[_shownGlass].position + right * 3f;
    }

    private int _laid = -1;

    /// <summary>Puts the tabs that are switched on next to each other. The settings can change during a raid.</summary>
    public void LayTabs()
    {
        int wanted = 0;
        for (int i = 0; i < PdaPages.Count; i++) if (Plugin.Settings.Shows((PdaPage)i)) wanted |= 1 << i;
        if (wanted == _laid) return;
        _laid = wanted;
        float x = 0f;
        for (int i = 0; i < PdaPages.Count; i++)
        {
            bool on = (wanted & 1 << i) != 0;
            _tabs[i].gameObject.SetActive(on);
            _fills[i].gameObject.SetActive(on);
            if (!on) continue;
            _tabs[i].rectTransform.anchoredPosition = _fills[i].rectTransform.anchoredPosition = new Vector2(x, 0f);
            x += Tabs[i].Width;
            if ((PdaPage)i == PdaPage.Notices) _unread.rectTransform.anchoredPosition = new Vector2(x - 7f, _unread.rectTransform.anchoredPosition.y);
        }
    }

    public void Show(PdaPage page)
    {
        _page = page;
        for (int i = 0; i < PdaPages.Count; i++)
        {
            bool shown = i == (int)page;
            _panels[i]?.SetActive(shown);
            _tabs[i].color = shown ? Palette.Ink : Palette.Ash;
            _fills[i].enabled = shown;
        }
    }

    /// <summary>A mark on the tab: something was finished and not looked at yet.</summary>
    public void MarkUnread(bool unread) => _unread.enabled = unread;

    /// <summary>Whether the screen's font can show this sign.</summary>
    internal bool Has(char sign)
    {
        try { return _font != null && _font.HasCharacter(sign, true, false); }
        catch (Exception) { return false; }
    }

    /// <summary>The bottom line: what is shown, and which keys work right now.</summary>
    public void UpdateFoot(string message, string note, bool twoHands, string place, float? zoom)
    {
        Set(_tabs[(int)PdaPage.Tasks], Tasks.Count == 0 ? "Tasks" : $"Tasks {Tasks.Count}");
        _foot.Show(message, note, twoHands, _page, place, Tasks, _page == PdaPage.Notices ? Notices.CanScroll : Stats.CanScroll, zoom);
    }

    internal static void Set(TextMeshProUGUI label, string text) { if (label.text != text) label.text = text; }

    /// <summary>
    /// Interface colours can come out of the game much brighter than they were set: dark greys turned light green.
    /// This draws one known grey and looks at what arrives. Returns true when colours have to be converted first.
    /// </summary>
    private bool MeasureColours(Camera camera, RectTransform canvas)
    {
        const float set = 0.2f;
        try
        {
            Image probe = Box(canvas, 0f, 0f, 500f, 400f, new Color(set, set, set));
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = _picture;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            pixel.ReadPixels(new Rect(PixelsWide / 2, PixelsHigh / 2, 1, 1), 0, 0);
            pixel.Apply();
            RenderTexture.active = before;
            float got = pixel.GetPixel(0, 0).g;
            UnityEngine.Object.DestroyImmediate(probe.gameObject);
            UnityEngine.Object.Destroy(pixel);
            bool bright = got is < 0.12f or > 0.33f; // too dark means nothing was drawn: go by what the raid video showed
            Plugin.Logger.LogInfo($"Screen colours: set {set:F2}, got {got:F2}, {(bright ? "correcting them" : "right as they are")}");
            return bright;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Screen colours could not be measured, correcting them: {e.Message}");
            return true;
        }
    }

    /// <summary>Shown where the map belongs while there is no map.</summary>
    public void SetNotice(string text) { Set(_notice, text); }

    public void SetTimes(string raidLeft, bool late, string clock)
    {
        Set(_raid, raidLeft);
        _raid.color = late ? Palette.Rust : Palette.Text;
        _raidName.enabled = raidLeft.Length > 0;
        Set(_clock, clock);
    }

    /// <summary>The game's own font, which also has the letters of the game's other languages.</summary>
    private static TMP_FontAsset? FindFont()
    {
        TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        string[] unwanted = ["bold", "italic", "light", "don't use"];
        TMP_FontAsset? font = fonts.Where(f => f.name.Contains("bender", StringComparison.OrdinalIgnoreCase)
                && !unwanted.Any(u => f.name.Contains(u, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(f => f.name.Length).FirstOrDefault() ?? TMP_Settings.defaultFontAsset;
        Plugin.Logger.LogInfo($"PDA font: {(font == null ? "none" : font.name)}, from: {string.Join(" | ", fonts.Select(f => f.name))}");
        return font;
    }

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

    internal TextMeshProUGUI Text(Transform parent, float x, float y, float width, float height, float size, Color color, TextAlignmentOptions align, string text = "")
    {
        var label = Place(parent, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) label.font = _font;
        label.fontSize = size;
        label.color = color;
        label.alignment = align;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = text;
        return label;
    }

    /// <summary>The screen camera only sees the UI layer; markers that Dynamic Maps adds later must be on it too.</summary>
    public void ShowNewParts()
    {
        SetLayer(Host);
        // Most labels are white on a nearly white map: a thick dark edge keeps them readable at arm's length.
        // Labels that are not active yet have no material and would throw, so they wait for a later pass.
        foreach (TMP_Text text in Host.GetComponentsInChildren<TMP_Text>(false))
        {
            if (_outlined.Contains(text.Pointer) || text.fontSharedMaterial == null) continue;
            _outlined.Add(text.Pointer);
            try
            {
                text.outlineColor = new Color32(0, 0, 0, 255);
                text.outlineWidth = 0.28f;
            }
            catch (Exception e)
            {
                if (_reported) continue;
                _reported = true;
                Plugin.Logger.LogWarning($"A map label kept its thin outline: {e.Message}");
            }
        }
    }

    private static void SetLayer(Transform t)
    {
        t.gameObject.layer = UiLayer;
        for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i));
    }

    /// <summary>False after the game has cleared the map with everything on it.</summary>
    public bool Exists => _root != null && _picture != null && _glass[0] != null;

    /// <summary>Between two uses the screen is kept, but nothing is drawn.</summary>
    public void Run(bool on)
    {
        if (!on) Stats.Pause();
        if (_camera != null) _camera.enabled = on;
    }

    public void Destroy()
    {
        Stats.Destroy();
        if (_root != null) UnityEngine.Object.Destroy(_root);
        if (_picture != null) { _picture.Release(); UnityEngine.Object.Destroy(_picture); }
    }
}
