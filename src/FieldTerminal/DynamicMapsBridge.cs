using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using FieldTerminal.Core;
using TMPro;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The only class that uses Dynamic Maps. It does so by name and is not built against any version of it. The map
/// itself comes from its public functions for other mods. When an update takes something away, only that part of the
/// PDA stops, and the log says which.
/// </summary>
internal sealed class DynamicMapsBridge : IMapSource
{
    private readonly MapMarks? _marks; // what the player wants to see of it

    public DynamicMapsBridge(ConfigFile config)
    {
        IsInstalled = IL2CPPChainloader.Instance.Plugins.ContainsKey(Plugin.DynamicMapsId);
        if (!IsInstalled) return; // no choices for something that is not there
        try { _marks = new MapMarks(config, Mod); }
        catch (Exception e) { Report("choosing what the map shows", e); }
    }

    public string Name => "Dynamic Maps";
    public bool IsInstalled { get; }
    public string Why => "This Dynamic Maps version has no map for the PDA";
    public IReadOnlyList<PdaOption> Options => _marks?.Options ?? [];

    private static Assembly Mod => IL2CPPChainloader.Instance.Plugins[Plugin.DynamicMapsId].Instance.GetType().Assembly;

    private object? _screen;
    private bool _cannotTell;

    /// <summary>This version of Dynamic Maps cannot give the PDA its map. Everything else keeps working.</summary>
    public bool Failed { get; private set; }

    /// <summary>Shows the live map inside host, zoomed in and following the player. Returns false while Dynamic Maps is not ready or refuses.</summary>
    public bool TryShow(RectTransform host)
    {
        if (Failed) return false;
        try
        {
            if (_screen is UnityEngine.Object gone && gone == null) _screen = null; // removed by the game since
            _screen ??= FindScreen();
            if (_rests && _host == host && _screen != null)
            {
                Wake();
                if (IsVisible && host.rect.size == _restSize) return true;
                LooseCall.Invoke(_screen, "UnregisterExternalMap", Plugin.Id); // the page is another one now, see Refit
            }
            _host = host;
            _center = null;
            return _screen != null && Register("Mini");
        }
        catch (Exception e)
        {
            Failed = true;
            Report("the map on the PDA", e);
            return false;
        }
    }

    // "Mini" is always centred on the player. "Main" stays where it is put, so it takes over while the player looks elsewhere.
    private bool Register(string kind) => LooseCall.Invoke(_screen!, "TryRegisterExternalMap", Plugin.Id, _host, kind) is true;

    /// <summary>Null as long as the game has not made the map screen yet.</summary>
    private object? FindScreen()
    {
        _find ??= Finder();
        return _find.Invoke(null, null) is IEnumerable found ? found.Cast<object?>().FirstOrDefault(s => s is UnityEngine.Object there && there != null) : null;
    }

    // Going through all of the mod's classes takes tens of milliseconds, and the search is repeated until the game has made the screen.
    private MethodInfo? _find;

    private static MethodInfo Finder()
    {
        Assembly mod = Mod;
        Type type = mod.GetTypes().FirstOrDefault(t => t.Name == "ModdedMapScreen")
            ?? mod.GetTypes().FirstOrDefault(t => t.GetMethod("TryRegisterExternalMap") is { IsStatic: false }) ?? throw new TypeLoadException("no map screen for other mods");
        MethodInfo find = typeof(Resources).GetMethods().First(m => m.Name == "FindObjectsOfTypeAll" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
        return find.MakeGenericMethod(type);
    }

    public bool IsVisible
    {
        get
        {
            if (_screen == null || Failed) return false;
            if (_cannotTell) return true; // it accepted the PDA, so take it as shown
            try { return LooseCall.Invoke(_screen, "IsExternalMapVisible", Plugin.Id) is true; }
            catch (Exception e)
            {
                _cannotTell = true;
                Report("checking whether the map is shown", e);
                return true;
            }
        }
    }

    // Opening it again takes 50 ms and more: Dynamic Maps then looks through all of its files and makes its markers anew. So while the PDA is away it
    // stays open in there, standing still, until the player wants to see it elsewhere. With their own mini map it is open anyway.
    private bool _rests;
    private Vector2 _restSize;
    private Behaviour? _keys; // what listens to its keys and decides what is shown. It would close it
    private FieldInfo? _miniSwitch;

    private const float SwapTime = 4f; // changing the device takes about two seconds
    private float _staysUntil;

    public void Rest(bool comesBack)
    {
        if (_rests) return;
        _staysUntil = comesBack ? Time.time + SwapTime : 0f;
        try
        {
            if (_screen == null || Failed || !IsVisible || HasOwnSmallMap) { Hide(); return; }
            Follow();
            _keys = LooseCall.Get(Whole, "_peekComponent") as Behaviour;
            if (_keys == null) { Hide(); return; }
            (_rests, _restSize) = (true, _host!.rect.size);
            Still(true);
        }
        catch (Exception e)
        {
            _rests = false;
            Plugin.Logger.LogInfo($"Dynamic Maps closes its map while the PDA is away: {e.Message}");
            Hide();
        }
    }

    /// <summary>The map screen itself.</summary>
    private Behaviour Whole => Compat.LentMap.Whole(_screen!);

    /// <summary>Their small map is shown all the time. Hidden with its key counts as off, and between two devices it stays with the PDA: it only flashed up.</summary>
    private bool HasOwnSmallMap
    {
        get
        {
            _miniSwitch ??= Mod.GetTypes().Where(t => t.Name == "Settings").Select(t => t.GetField("MiniMapEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)).FirstOrDefault(f => f != null) ?? throw new MissingFieldException("Settings", "MiniMapEnabled");
            return _miniSwitch.GetValue(null) is not ConfigEntry<bool> { Value: false } && Time.time >= _staysUntil && !(Keys is { } keys && LooseCall.Find(keys, Hidden) is true);
        }
    }

    private const string Hidden = "_isMiniMapHidden";
    private Behaviour? Keys => LooseCall.Find(Whole, "_peekComponent") as Behaviour is { } keys && keys != null ? keys : null;

    /// <summary>Its keys are off while the PDA has the map, but the one that hides and shows the small map still counts.</summary>
    private void Hear()
    {
        if (Keys is { enabled: false } keys && LooseCall.Find(keys, Hidden) is bool hidden && Compat.LentMap.IsPressed(LooseCall.Find(keys, "HideMinimapShortcut"))) LooseCall.Set(keys, Hidden, !hidden);
    }

    private void Still(bool still)
    {
        if (Whole is { } whole && whole != null && whole.enabled == still) whole.enabled = !still;
        if (!Compat.LentMap.StopsKeys(_screen!) && _keys != null && _keys.enabled == still) _keys.enabled = !still;
    }

    private void Wake()
    {
        if (!_rests) return;
        _rests = false;
        Still(false);
        _keys = null;
    }

    /// <summary>Every frame while it rests: does the player want to see it somewhere else?</summary>
    private void Watch()
    {
        try
        {
            if (_screen is UnityEngine.Object gone && gone == null) { _rests = false; _keys = null; return; }
            if (_host == null || _keys == null) { Hide(); return; }
            Behaviour whole = Whole;
            // Their own map screen takes it by itself, and gives it back. There it has its own colours.
            if (LooseCall.Get(whole, "IsShowingMapScreen") is true)
            {
                if (!whole.enabled) whole.enabled = true;
                _marks?.Update(_screen!, false, null);
                Ink(null);
                GiveEdgesBack();
                return;
            }
            Still(true);
            if (HasOwnSmallMap) { Hide(); return; }
            Hear(); // it goes there in the next frame, or this press would count twice
            if (!Compat.LentMap.IsPressed(LooseCall.Get(_keys, "PeekShortcut"))) return;
            Behaviour keys = _keys;
            Hide();
            // One press opens it and the next one closes it: this one was not seen by Dynamic Maps. While it is held, it sees it in the next frame.
            if (LooseCall.Get(keys, "HoldForPeek") is false) LooseCall.Invoke(keys, "BeginPeek");
        }
        catch (Exception e)
        {
            Report("keeping the map ready", e);
            Hide();
        }
    }

    public void Hide()
    {
        try { Wake(); }
        catch (Exception e) { Report("waking the map", e); }
        FreeLevel();
        _center = null;
        if (_screen == null) return;
        try { LooseCall.Invoke(_screen, "UnregisterExternalMap", Plugin.Id); }
        catch (Exception e) { Report("giving the map back", e); }
        GiveBack(); // at once: the mini map shows the same one
    }

    /// <summary>The map belongs to the player's own map screen again, in its own colours, at once and not a little in every frame.</summary>
    public void Release()
    {
        Hide();
        for (int i = 0; i < 1000 && _paint.IsOn; i++) Paint(null);
    }

    /// <summary>The map is about to be shown somewhere else: everything on it looks and shows as Dynamic Maps wants it.</summary>
    private void GiveBack()
    {
        Ink(null);
        GiveEdgesBack();
        try { _marks?.GiveBack(); }
        catch (Exception e) { Report("giving back what was hidden", e); }
    }

    /// <summary>The place for the map has another size now. Dynamic Maps only looks at that when a map is new to it, and keeps zoom and place meanwhile.</summary>
    public bool Refit()
    {
        if (_screen == null || _host == null) return false;
        try
        {
            LooseCall.Invoke(_screen, "UnregisterExternalMap", Plugin.Id);
            bool fits = Register(_center == null ? "Mini" : "Main");
            if (fits) KeepLevel();
            return fits;
        }
        catch (Exception e)
        {
            Report("fitting the map to another page", e);
            return false;
        }
    }

    private readonly MapPaint _paint = new();
    private bool _paintFailed;

    /// <summary>The map has the colours of the page, or gets them in a moment. MapPaint also gives the names their edges then.</summary>
    private bool IsPainted => _paint.IsOn || !_paintFailed && Plugin.Settings.MapColours.Value;

    // The names with our edge, and the one they had. The player's own map shows the same ones.
    private readonly Dictionary<IntPtr, (TMP_Text Text, (Color32 Color, float Width, float Grow) Own)> _edged = [];
    private bool _edgeReported;

    /// <summary>Most labels are white on a nearly white map: a thin dark edge keeps them readable at arm's length.</summary>
    public void Dress(RectTransform host)
    {
        if (IsPainted) return; // then the names get the edge of the theme, see MapPaint
        foreach (TMP_Text text in host.GetComponentsInChildren<TMP_Text>(false)) Edge(text);
    }

    private void Edge(TMP_Text text)
    {
        // Labels that are not active yet have no material and would throw, so they wait for a later pass.
        if (_edged.ContainsKey(text.Pointer) || text.fontSharedMaterial == null) return;
        try
        {
            _edged[text.Pointer] = (text, MapPaint.EdgeOf(text));
            MapPaint.Outline(text, new Color32(0, 0, 0, 255), Palette.NameEdge, Palette.NameGrow);
        }
        catch (Exception e)
        {
            if (_edgeReported) return;
            _edgeReported = true;
            Plugin.Logger.LogWarning($"A map label kept its own edge: {e.Message}");
        }
    }

    private void GiveEdgesBack()
    {
        foreach ((TMP_Text text, (Color32 color, float width, float grow)) in _edged.Values)
            try { if (text != null && text.fontSharedMaterial != null) MapPaint.Outline(text, color, width, grow); }
            catch (Exception) { /* That one keeps ours. */ }
        _edged.Clear();
    }

    /// <summary>Every frame, also while the PDA is away: draws the map in the colours of the page, and in its own again when it is shown elsewhere. Returns true when it looks different now.</summary>
    /// <param name="page">Null: its own colours.</param>
    public bool Paint(PageColours? page)
    {
        if (_rests) { Watch(); if (_rests) return false; } // nobody sees it, and it stays as it is for the next time
        if (_screen is UnityEngine.Object there && there != null && !Failed && IsVisible) try { Hear(); } catch (Exception e) { Report("the key of the small map", e); }
        bool chosen = _screen != null && !Failed && (_marks?.Update(_screen, IsVisible, ZoomLevel) ?? false);
        return Ink(page) || chosen;
    }

    private bool Ink(PageColours? page)
    {
        if (_screen == null || _paintFailed || page == null && !_paint.IsOn) return false;
        if (page != null && _edged.Count > 0) GiveEdgesBack(); // before it looks what their own edges are
        try { return _paint.Update(_screen, page != null && IsVisible ? page : null); }
        catch (Exception e)
        {
            _paintFailed = true;
            _paint.Undo();
            Report("the map in the theme's colours", e);
            return true;
        }
    }

    private static void Report(string what, Exception e)
    {
        string version = "?";
        try { version = Mod.GetName().Version?.ToString() ?? version; }
        catch (Exception) { /* Only for the text. */ }
        Exception cause = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
        Plugin.Logger.LogWarning($"Dynamic Maps {version} does not work with this PDA version for: {what}. The rest of the PDA is not affected. ({cause.GetType().Name}: {cause.Message})");
    }

    // Dynamic Maps gives every screen of another mod its own view, but offers no function to zoom or move it. Changing
    // that view leaves the player's own map and its settings alone.
    private float _wanted, _zoom;
    private bool _zoomFailed, _moveFailed, _renamed;
    private object? _shownMap, _viewport;
    private RectTransform? _host;
    private Vector2? _center; // where the player has moved the map to; null: it follows the player
    private Vector2 _focus; // stays where it is on the screen while zooming

    /// <summary>The map has been moved away from the player.</summary>
    public bool IsMoved => _center != null || _level != null;

    /// <summary>Zooms in (positive) or out by notches of the mouse wheel. Returns false at the end of the range.</summary>
    /// <param name="right">What to zoom at, from the middle of the map. Only when it has been moved: otherwise the player stays in the middle.</param>
    public bool Zoom(float notches, float right = 0f, float up = 0f) => Zoom((now, _) => now * Mathf.Pow(1.22f, notches), right, up);

    /// <summary>0 is all the way out, 1 all the way in.</summary>
    public bool ZoomTo(float level) => Zoom((_, view) => view.Least * Mathf.Pow(view.Most / view.Least, level), 0f, 0f);

    private bool Zoom(Func<float, ZoomView, float> to, float right, float up)
    {
        if (View() is not { } view) return false;
        float before = _wanted > 0f ? _wanted : view.Now;
        if (_wanted <= 0f) _zoom = before;
        _wanted = Mathf.Clamp(to(before, view), view.Least, view.Most);
        if (_center is { } center)
        {
            try { _focus = center + Turned(view.Port, right / view.Now, up / view.Now); }
            catch (Exception e) { FailMove(e); }
        }
        return !Mathf.Approximately(before, _wanted);
    }

    /// <summary>Moves the map under the pointer, in units of the page. From then on it stays where it is.</summary>
    public bool Pan(float right, float up)
    {
        if (_moveFailed || View() is not { } view) return false;
        try
        {
            bool started = _center == null;
            if (_center == null)
            {
                object state = LooseCall.Get(view.Port, "State")!;
                var from = (Vector2)LooseCall.Get(state, "Center")!;
                int level = (int)LooseCall.Get(state, "Level")!;
                if (!Register("Main")) return false;
                _center = _focus = from;
                if (_wanted <= 0f) _wanted = _zoom = view.Now;
                if (Viewport() is not { } port) { Follow(); return false; }
                LooseCall.Invoke(port, "SetZoom", _zoom);
                Write(port, from, level);
                view = view with { Port = port, Now = _zoom };
            }
            Vector2 before = _center.Value, after = (Vector2)LooseCall.Invoke(view.Port, "ClampCenter", before - Turned(view.Port, right / view.Now, up / view.Now))!;
            _center = after;
            _focus += after - before; // a zoom that still glides goes on at the same place on the screen
            Write(view.Port, after, null);
            if (started) { KeepLevel(); Apply(view.Port); }
            return true;
        }
        catch (Exception e)
        {
            FailMove(e);
            return false;
        }
    }

    // ---- Places. The map lies as the game's world does: its x is x, and its y is z.
    private bool _placeFailed;

    public Vector2? OnPage(Vector3 place)
    {
        if (_placeFailed || View() is not { } view) return null;
        try
        {
            Vector2 center = _center ?? (Vector2)LooseCall.Get(LooseCall.Get(view.Port, "State")!, "Center")!, x = Turned(view.Port, 1f, 0f), y = Turned(view.Port, 0f, 1f);
            float east = place.x - center.x, north = place.z - center.y;
            return new Vector2((east * x.x + north * x.y) * view.Now, (east * y.x + north * y.y) * view.Now);
        }
        catch (Exception e) { FailPlace(e); return null; }
    }

    public Vector2? Under(float right, float up)
    {
        if (_placeFailed || View() is not { } view) return null;
        try { return (_center ?? (Vector2)LooseCall.Get(LooseCall.Get(view.Port, "State")!, "Center")!) + Turned(view.Port, right / view.Now, up / view.Now); }
        catch (Exception e) { FailPlace(e); return null; }
    }

    private void FailPlace(Exception e)
    {
        _placeFailed = true;
        Report("marking places", e);
    }

    /// <summary>Back to the player. Returns false when it is there already.</summary>
    public bool Follow()
    {
        if (_center == null && _level == null || _screen == null) return false;
        bool moved = _center != null;
        FreeLevel();
        _center = null;
        if (!moved) return true;
        try
        {
            Register("Mini");
            if (_wanted <= 0f || Viewport() is not { } port) return true;
            LooseCall.Invoke(port, "SetZoom", _zoom);
            Apply(port);
        }
        catch (Exception e) { FailZoom(e); }
        return true;
    }

    /// <summary>Glides to the wanted zoom, and keeps it and the place when the PDA is taken out again.</summary>
    public void Update(float deltaTime)
    {
        KeepLevel();
        if (_wanted <= 0f || View() is not { } view) return;
        _wanted = Mathf.Clamp(_wanted, view.Least, view.Most); // another map has another range
        float before = _zoom;
        _zoom = Mathf.Lerp(_zoom, _wanted, 1f - Mathf.Exp(-14f * deltaTime));
        try { if (!Mathf.Approximately(view.Now, _zoom)) LooseCall.Invoke(view.Port, "SetZoom", _zoom); }
        catch (Exception e) { FailZoom(e); }
        if (_center is not { } center) return;
        try
        {
            if (before > 0f && before != _zoom) _center = center = (Vector2)LooseCall.Invoke(view.Port, "ClampCenter", _focus + (center - _focus) * (before / _zoom))!;
            Write(view.Port, center, null); // also after the player has looked at the game's own map
        }
        catch (Exception e) { FailMove(e); }
    }

    // ---- Floors. Both views, the one that follows the player and the one that has been moved, look thirty times a second which floor the player is on.
    // While they have picked another one the view is told that this is not due yet.
    private const float NotDue = 1e6f;
    private int? _level;
    private object? _levelOf; // the map that floor belongs to
    private bool _levelFailed;

    public MapLevel? ChangeLevel(int by)
    {
        if (_levelFailed || View() is not { } view) return null;
        try
        {
            object map = LooseCall.Get(_screen!, "_mapView")!;
            var levels = new SortedDictionary<int, string>();
            foreach (object? layer in (IEnumerable)LooseCall.Get(map, "_layers")!)
                if (layer is Component alive && alive != null) levels[(int)LooseCall.Get(layer, "Level")!] = LooseCall.Get(layer, "Name") as string ?? "";
            if (levels.Count < 2) return null;
            int now = (int)LooseCall.Get(LooseCall.Get(view.Port, "State")!, "Level")!, at = Math.Max(0, levels.Keys.ToList().IndexOf(now)), to = Math.Clamp(at + by, 0, levels.Count - 1);
            int level = levels.Keys.ElementAt(to);
            string name = levels[level];
            var shown = new MapLevel(name.Length > 0 ? name : $"{level}", to != at);
            if (!shown.Changed) return shown;
            (_level, _levelOf) = (level, LooseCall.Get(map, "CurrentMapDef"));
            // Version 1.3.0 looks for the place and the floor together, so there the map stays where it is.
            if (_center == null && !LooksForFloorsAlone && !Pan(0f, 0f)) { FreeLevel(); return null; }
            KeepLevel();
            return _level == null ? null : shown;
        }
        catch (Exception e)
        {
            FailLevel(e);
            return null;
        }
    }

    private void KeepLevel()
    {
        if (_level is not { } level) return;
        try
        {
            if (LooseCall.Get(_screen!, "_displayedExternalMap") == null) return; // on the player's own map screen meanwhile
            if (!ReferenceEquals(LooseCall.Get(LooseCall.Get(_screen!, "_mapView")!, "CurrentMapDef"), _levelOf)) { FreeLevel(); return; }
            object shows = Controller();
            if (LooksForFloorsAlone) LooseCall.Set(shows, "_levelTimer", NotDue);
            object port = LooseCall.Get(shows, "_viewport")!, state = LooseCall.Get(port, "State")!;
            if (LooseCall.Get(state, "Level") is int shown && shown == level) return;
            LooseCall.Set(state, "Level", level);
            LooseCall.Set(port, "State", state);
        }
        catch (Exception e) { FailLevel(e); }
    }

    /// <summary>The floor the player is on again, from the next frame on.</summary>
    private void FreeLevel()
    {
        if (_level == null) return;
        (_level, _levelOf) = (null, null);
        try { if (_screen != null && LooseCall.Get(_screen, "_displayedExternalMap") != null && LooksForFloorsAlone) LooseCall.Set(Controller(), "_levelTimer", 0f); }
        catch (Exception e) { FailLevel(e); }
    }

    /// <summary>What moves the view that is shown now.</summary>
    private object Controller() => LooseCall.Get(LooseCall.Get(_screen!, "_displayedExternalMap")!, _center == null ? "MiniController" : "MainController")!;

    private bool LooksForFloorsAlone => Controller().GetType().GetField("_levelTimer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null;

    private void FailLevel(Exception e)
    {
        (_level, _levelOf) = (null, null);
        if (_levelFailed) return;
        _levelFailed = true;
        Report("changing the floor", e);
    }

    public bool IsMoving => !_zoomFailed && _wanted > 0f && Mathf.Abs(_zoom / _wanted - 1f) > 0.002f;

    /// <summary>0 is all the way out, 1 all the way in. Null when it cannot be known.</summary>
    public float? ZoomLevel => View() is { } view ? Mathf.Clamp01(Mathf.Log(view.Now / view.Least) / Mathf.Log(view.Most / view.Least)) : null;

    private readonly record struct ZoomView(float Now, float Least, float Most, object Port);

    private ZoomView? View()
    {
        if (_zoomFailed || !IsVisible) return null;
        try
        {
            if (Viewport() is not { } port || LooseCall.Get(port, "Initialized") is not true) return null;
            float least = (float)LooseCall.Get(port, "ZoomMin")!, most = (float)LooseCall.Get(port, "ZoomMax")!;
            if (least <= 0f || most <= least) return null;
            return new ZoomView((float)LooseCall.Get(LooseCall.Get(port, "State")!, "Zoom")!, least, most, port);
        }
        catch (Exception e)
        {
            FailZoom(e);
            return null;
        }
    }

    private void FailZoom(Exception e)
    {
        _zoomFailed = true;
        Report("zooming the map", e);
    }

    private void FailMove(Exception e)
    {
        _moveFailed = true;
        Report("moving the map", e);
        Follow();
    }

    /// <summary>Changing over draws the map with the other view's own zoom at once. This puts it right before anybody sees it.</summary>
    private void Apply(object port)
    {
        try { LooseCall.Invoke(_screen!, "ApplyDisplayedViewportState", LooseCall.Get(port, "State")); }
        catch (MissingMethodException) { /* Then it is right in the next picture. */ }
    }

    /// <summary>A way on the screen as a way on the map, which can lie turned.</summary>
    private static Vector2 Turned(object port, float right, float up)
    {
        float turn = -(float)LooseCall.Get(LooseCall.Get(port, "Definition")!, "CoordinateRotation")! * Mathf.Deg2Rad, sin = Mathf.Sin(turn), cos = Mathf.Cos(turn);
        return new Vector2(right * cos - up * sin, right * sin + up * cos);
    }

    /// <summary>The place of a view is a value inside a value: change a copy and put it back.</summary>
    private static void Write(object port, Vector2 center, int? level)
    {
        object state = LooseCall.Get(port, "State")!;
        LooseCall.Set(state, "Center", center);
        if (level is { } shown) LooseCall.Set(state, "Level", shown);
        LooseCall.Set(port, "State", state);
    }

    /// <summary>The view of the map on the PDA, never the one of the player's own map screen.</summary>
    private object? Viewport()
    {
        string kind = _center == null ? "Mini" : "Main";
        if (!_renamed || _center != null) try
        {
            object? map = LooseCall.Get(_screen!, "_displayedExternalMap"), controller = map == null ? null : LooseCall.Get(map, kind + "Controller");
            return controller == null ? null : LooseCall.Get(controller, "_viewport");
        }
        catch (MissingMemberException) when (_center == null) { _renamed = true; /* These are private names, and may change: look for what they stand for. */ }

        Assembly mod = _screen!.GetType().Assembly;
        bool Ours(Type t) => t.Assembly == mod;
        object? shown = LooseCall.FindPart(_screen, p => p.GetType().Name.EndsWith("Registration", StringComparison.Ordinal), Ours, 2);
        if (shown == null) throw new MissingMemberException("no map for other mods found");
        if (ReferenceEquals(shown, _shownMap)) return _viewport;
        _viewport = LooseCall.FindPart(shown, p => LooseCall.Has(p, "SetZoom") && p.GetType().Name.Contains(kind, StringComparison.Ordinal), Ours)
            ?? LooseCall.FindPart(shown, p => LooseCall.Has(p, "SetZoom"), Ours) ?? throw new MissingMemberException("no view to zoom found");
        _shownMap = shown;
        return _viewport;
    }
}
