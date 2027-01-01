using System.Diagnostics;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using FieldTerminal.Core;
using FieldTerminal.Core.Satellite;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The map of the mod Satellite, by Fums, on the PDA: photographs of the place from above, and what goes on there. Satellite has a page for
/// the browser. This asks the player's own server for the same things that page does, and draws them itself. Nothing of Satellite is in here.
/// </summary>
internal sealed class SatelliteMap : IMapSource, IDisposable
{
    public const string SatelliteId = "com.fums.satellite";
    /// <summary>Its licence asks for this wherever its pictures are shown.</summary>
    public const string Credit = "Map scans by Fums (Satellite), CC BY-NC 4.0";
    private const int UiLayer = 5;
    private const float CloseAfter = 20f, ForgetAfter = 90f; // seconds without anybody looking

    private readonly SatelliteOptions _options;
    private readonly SatelliteView _view = new();
    private readonly SatelliteScene _scene = new();
    private readonly SatellitePlan _plan = new();
    private readonly Sketch _sketch = new();
    private readonly HashSet<string> _reported = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _troubles = new();
    private readonly Stopwatch _watch = new();

    private RectTransform? _host, _root;
    private SatelliteTiles? _tiles;
    private SatelliteMarks? _marks;
    private TextMeshProUGUI? _credit, _status;
    private RawImage? _ground;
    private SatelliteLink? _link;
    private SatelliteWorker? _worker;
    private Task<byte[]>? _signs;
    private SatelliteChoice? _choice;
    private PhotoInk? _ink;
    private PageColours? _page;
    private float _brightness = -1f;
    private int _colours; // counts up with each change of them
    private bool _paintedOnce, _isVisible, _isMoving, _again = true, _isDirty, _byHand;
    private float _clock, _lastUpdate, _floorFor;
    private int _building = -1, _floor, _nextBuilding = -1, _nextFloor;
    private (int Building, int Floor)? _picked; // with the keys. Until the player or the view has left that building
    private string _mapsMark = "", _place = "", _said = "";
    private string _broken = "", _lacking = "";
    private int _lackingIn, _raidOf; // the raid in which that was found, and the one the scene tells of
    private double _worst, _spent;
    private int _frames;

    public SatelliteMap(ConfigFile config) => _options = new SatelliteOptions(config);

    public string Name => "Satellite";
    public bool IsInstalled { get; } = IL2CPPChainloader.Instance.Plugins.ContainsKey(SatelliteId);
    public IReadOnlyList<PdaOption> Options => _options.All;
    public bool IsVisible => _isVisible && _root != null;
    public bool IsMoved => _view.IsMoved || _picked != null;
    public float? ZoomLevel => IsVisible && _scene.Map != null ? _view.Level : null;

    /// <summary>For good only when this version cannot do it. A map or server part that is missing can be there in the next raid, but not
    /// before: otherwise the page would go back and forth between two maps.</summary>
    public bool Failed => _broken.Length > 0 || _lacking.Length > 0 && _lackingIn == Raid;
    private static int Raid => Singleton<GameWorld>.Instance is { } world && world != null ? world.GetInstanceID() : 0;
    public string Why => _broken.Length > 0 ? _broken : _lacking;

    public bool IsMoving
    {
        get
        {
            bool now = _isMoving;
            _isMoving = false;
            return now;
        }
    }

    // ---- Shown and hidden ------------------------------------------------------------------------------------------------------------

    public bool TryShow(RectTransform host)
    {
        if (!IsInstalled || _broken.Length > 0) return false;
        try
        {
            _signs ??= Task.Run(MarkShapes.Draw); // takes a moment, and is only needed once
            if (_signs.IsFaulted) throw _signs.Exception!.InnerException!;
            if (!_signs.IsCompleted) return false;
            if (!Connect()) return false;
            if (_root == null || _host != host) Build(host);
            _root!.gameObject.SetActive(true);
            _isVisible = true;
            _lastUpdate = Time.unscaledTime;
            _again = true;
            return Refit();
        }
        catch (Exception e)
        {
            Break(e);
            return false;
        }
    }

    public void Hide()
    {
        _isVisible = false;
        try { if (_root != null) _root.gameObject.SetActive(false); }
        catch (Exception e) { Report("hiding the map", e); }
    }

    public void Rest(bool comesBack) => Hide(); // showing it again is quick

    public bool Refit()
    {
        if (_root == null || _host == null) return false;
        try
        {
            Rect page = _host.rect;
            _view.Resize(page.width, page.height);
            // The signs are one mesh, which the mask of the page does not know about.
            Canvas canvas = _host.GetComponentInParent<Canvas>().rootCanvas;
            if (Letters(canvas) is { } like && _marks!.IsOther(like.font)) Build(_host);
            Vector3 low = canvas.transform.InverseTransformPoint(_host.TransformPoint(page.min)), high = canvas.transform.InverseTransformPoint(_host.TransformPoint(page.max));
            _marks!.Clip(new Rect(low.x, low.y, high.x - low.x, high.y - low.y));
            Put(_credit!, -page.width / 2f + 4f, 6f - page.height / 2f);
            Put(_status!, -page.width / 2f + 6f, page.height / 2f - 9f);
            _again = true;
            return true;
        }
        catch (Exception e)
        {
            Report("fitting the map to the page", e);
            return false;
        }

        static void Put(TextMeshProUGUI text, float left, float up)
        {
            RectTransform place = text.rectTransform;
            place.pivot = new Vector2(0f, 0.5f);
            place.anchoredPosition = new Vector2(left, up);
        }
    }

    /// <summary>Any text of the page that is not one of these here: all of its letters are the same kind.</summary>
    private TMP_Text? Letters(Canvas page)
    {
        foreach (TextMeshProUGUI text in page.GetComponentsInChildren<TextMeshProUGUI>(true)) if (text.font != null && (_root == null || !text.transform.IsChildOf(_root))) return text;
        return null;
    }

    internal static RectTransform Part(string name, RectTransform on)
    {
        var part = new GameObject(name, Il2CppType.Of<RectTransform>()) { layer = UiLayer };
        part.transform.SetParent(on, false);
        return part.GetComponent<RectTransform>();
    }

    internal static void Fill(RectTransform part)
    {
        (part.anchorMin, part.anchorMax) = (Vector2.zero, Vector2.one);
        part.sizeDelta = Vector2.zero;
        part.anchoredPosition = Vector2.zero;
    }

    private void Build(RectTransform host)
    {
        TakeDown();
        _host = host;
        TMP_Text like = Letters(host.GetComponentInParent<Canvas>().rootCanvas) ?? throw new InvalidOperationException("the page has no letters to take");
        _root = Part("Satellite", host);
        Fill(_root);
        RectTransform ground = Part("Ink", _root);
        Fill(ground);
        _ground = ground.gameObject.AddComponent<RawImage>();
        _ground.raycastTarget = false;
        _tiles = new SatelliteTiles(_root);
        _marks = new SatelliteMarks(_root, like, _signs!.Result);
        (_credit, _status) = (_marks.Write(_root), _marks.Write(_root));
        _credit.alignment = _status.alignment = TextAlignmentOptions.Left;
        _credit.fontSize = 6.2f;
        _credit.text = Credit;
        _status.fontSize = 9f;
        _said = "";
        _worker?.Out.Clear(); // whatever it made was on the old page
        Colour();
    }

    /// <summary>The page is gone or made anew, together with everything on it. Pictures and meshes have to be taken away by hand.</summary>
    private void TakeDown()
    {
        try
        {
            _tiles?.Clear();
            _marks?.Destroy();
            if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
        }
        catch (Exception e) { Report("taking the map down", e); }
        (_root, _tiles, _marks, _credit, _status, _ground) = (null, null, null, null, null, null);
    }

    /// <summary>The PDA is unloaded, or another map is used from now on.</summary>
    public void Dispose()
    {
        _isVisible = false;
        Close();
        TakeDown();
        _scene.Forget();
        _place = "";
    }

    // ---- The line to the server --------------------------------------------------------------------------------------------------------

    private static Type? _requests;

    /// <summary>Where the game's own server is, and who the player is: SPT knows, also in a raid with others.</summary>
    private static (string Host, string Session) Server()
    {
        // The first name is that of SPT 4.1, the second that of 5.0.
        _requests ??= AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name switch
        {
            "spt-common" => a.GetType("SPT.Common.Http.RequestHandler"), "SPTushonka.Common" => a.GetType("SPTushonka.Common.Http.RequestHandler"), _ => null,
        }).FirstOrDefault(t => t != null) ?? throw new TypeLoadException("SPT's request handler was not found");
        string Read(string name) => _requests!.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string ?? _requests!.GetField(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string ?? "";
        return (Read("Host"), Read("SessionId"));
    }

    private bool Connect()
    {
        int raid = Raid;
        if (raid != _raidOf)
        {
            // Nothing of the last raid may decide about this one, which can be somewhere else.
            _raidOf = raid;
            Close();
            _scene.Forget();
            _tiles?.Clear();
            (_place, _building, _floor, _picked) = ("", -1, 0, null);
        }
        if (_link is { IsStopped: false }) return true;
        (string host, string session) = Server();
        if (host.Length == 0 || session.Length == 0) return false; // the game has not started that far
        _worker?.Stop();
        _link = new SatelliteLink(host, session);
        _worker = new SatelliteWorker(_link, _place, _scene.Map, _mapsMark);
        _link.Failed += _troubles.Enqueue;
        _worker.Failed += _troubles.Enqueue;
        if (_tiles != null) foreach ((TileKey key, int version) in _tiles.Have) _worker.Out[key] = version;
        _choice = null;
        _again = true;
        return true;
    }

    private void Close()
    {
        if (_link == null) return;
        if (_link.MapsMark.Length > 0) _mapsMark = _link.MapsMark;
        if (_worker is { Made: > 0 } worker) Plugin.Logger.LogInfo($"Satellite: line closed. {worker.Made} pictures in {worker.Busy:F0} ms on a thread of their own; on the game's own {_spent / Math.Max(1, _frames):F2} ms a frame, at most {_worst:F1}");
        (_spent, _worst, _frames) = (0, 0, 0);
        _worker?.Stop();
        _link.Stop();
        (_link, _worker) = (null, null);
    }

    // ---- Every frame -------------------------------------------------------------------------------------------------------------------

    public void Update(float deltaTime)
    {
        if (!IsVisible) return;
        _watch.Restart();
        try
        {
            _lastUpdate = Time.unscaledTime;
            if (!Connect()) return;
            _link!.Keep();
            while (_troubles.TryDequeue(out string? trouble)) Report(trouble, null);
            for (int i = 0; i < 6 && _link.Reports.TryDequeue(out SatelliteReport? report); i++)
            {
                report.SayWhereTo(Traders.PlaceTo);
                if (_scene.Take(report)) Leave();
            }
            if (_scene.InRaid)
            {
                string place = _scene.Loc + "|" + _scene.Season;
                if (place != _place) { _place = place; _worker!.Go(place); }
            }
            string lacking = _link.IsMissing ? _link.Trouble : _worker!.Map == null ? _worker.Why : "";
            if (lacking.Length > 0) { (_lacking, _lackingIn) = (lacking, Raid); Hide(); return; }
            Settle();

            if (_scene.Map != _worker!.Map)
            {
                _scene.Map = _worker.Map;
                _tiles!.Clear();
                _worker.Out.Clear();
                (_building, _floor, _again, _picked) = (-1, 0, true, null);
                if (_scene.Map is { } map) _view.Open(map.West, map.South, map.East, map.North);
            }
            if (_worker.Spots is { } spots && spots != _scene.Spots) (_scene.Spots, _isDirty) = (spots, true);
            // One a frame: handing over a large one takes a good part of a millisecond.
            if (_scene.Map is { } shown && _worker.Ready.TryDequeue(out ReadyTile? ready))
            {
                if (ready.Map != shown) _worker.Out.TryRemove(ready.Key, out _); // of the place before
                else if (ready.Version == _colours) { _tiles!.Take(ready, shown); _isDirty = true; }
                _worker.GiveBack(ready.Bytes);
            }

            _isDirty |= _scene.Step(deltaTime);
            _isDirty |= _scene.HasNews;
            _scene.HasNews = false;
            Floor(deltaTime);
            bool seen = _view.Step(deltaTime, _scene.Me, _options.Turn.Value == SatelliteTurn.WithPlayer && _scene.Me is { } me ? me.Facing : 0f);
            _clock += deltaTime;
            float pace = _options.Pace.Value switch { SatellitePace.Calm => 1f / 8f, SatellitePace.Smooth => 1f / 30f, _ => 1f / 15f };
            // What the player does by hand answers at once, the rest at its own pace.
            if (_again || (_byHand || _view.IsZooming) && seen || _clock >= pace && (seen || _isDirty)) Draw();
        }
        catch (Exception e) { Break(e); }
        double took = _watch.Elapsed.TotalMilliseconds;
        (_spent, _worst, _frames) = (_spent + took, Math.Max(_worst, took), _frames + 1);
    }

    /// <summary>Another raid, or none.</summary>
    private void Leave()
    {
        _place = "";
        _tiles?.Clear();
        _worker?.Out.Clear();
        _view.Follow();
        (_building, _floor, _again, _picked) = (-1, 0, true, null);
    }

    /// <summary>Passes on what the player has changed in the settings.</summary>
    private void Settle()
    {
        if (_choice != _options.Choice)
        {
            _choice = _options.Choice;
            _link!.WantsThings = _choice.NeedsThings;
            _worker!.Choose(_choice);
            _isDirty = true;
        }
        if (_ink == null || _brightness != _options.Brightness.Value) Colour();
    }

    /// <summary>Which building is looked into, and where in it.</summary>
    private void Floor(float deltaTime)
    {
        (int building, int floor) = (-1, 0);
        SatelliteFloor chosen = _options.Floor.Value;
        if (_scene.Map is { } map && chosen != SatelliteFloor.FromAbove)
        {
            SatelliteBuilding? inside = _scene.Me is { } me ? map.BuildingAt(me.East, me.North) : null;
            if (inside != null)
            {
                floor = inside.FloorAt(_scene.Me!.Value.East, _scene.Me.Value.North, _scene.Me.Value.High);
                // Under an awning or beside a shed the game does not say one is indoors, and there is nothing to look into.
                if (inside.Floors.Length < 2 && !_scene.Me.Value.Indoors) floor = 0;
            }
            if (chosen != SatelliteFloor.MyFloor)
            {
                if (floor == 0) inside = map.BuildingAt(_view.East, _view.North);
                if (inside != null) floor = inside.Floors[Math.Min(inside.Floors.Length - 1, (int)chosen - (int)SatelliteFloor.Floor1)];
            }
            if (floor > 0) building = Array.IndexOf(map.Buildings, inside);
        }
        if (_picked is { } hand)
        {
            if (_scene.Map is { } here && (IsIn(here, hand.Building, _view.East, _view.North) || _scene.Me is { } own && IsIn(here, hand.Building, own.East, own.North)))
                (building, floor) = hand.Floor > 0 ? hand : (-1, 0);
            else _picked = null;
        }
        if ((building, floor) != (_nextBuilding, _nextFloor)) (_nextBuilding, _nextFloor, _floorFor) = (building, floor, 0f);
        _floorFor += deltaTime;
        // Not for every step over a threshold.
        if ((building, floor) == (_building, _floor) || _floorFor < 0.35f && _picked == null) return;
        (_building, _floor, _again) = (building, floor, true);
        if (_picked != null) return; // looking through the floors does not zoom
        _view.Enter(building >= 0 && chosen == SatelliteFloor.MyFloor, _options.ZoomIndoors.Value);
    }

    private static bool IsIn(SatelliteMapInfo map, int building, float east, float north) => map.BuildingAt(east, north) is { } there && Array.IndexOf(map.Buildings, there) == building;

    public MapLevel? ChangeLevel(int by)
    {
        if (!IsVisible || _scene.Map is not { } map) return null;
        SatelliteBuilding? there = map.BuildingAt(_view.East, _view.North) ?? (_scene.Me is { } me ? map.BuildingAt(me.East, me.North) : null);
        if (there == null || there.Floors.Length == 0) return null;
        int building = Array.IndexOf(map.Buildings, there), now = _picked is { } hand && hand.Building == building ? hand.Floor : _building == building ? _floor : 0, floor = FloorSteps.Step(there.Floors, now, by);
        if (floor != now) (_picked, _byHand) = ((building, floor), true);
        return new(FloorSteps.Name(there.Floors, there.Ground, floor), floor != now);
    }

    private void Draw()
    {
        (_clock, _again, _isDirty, _byHand, _isMoving) = (0f, false, false, false, true);
        _view.Drawn();
        SatelliteBuilding? inside = null;
        if (_scene.Map is { } map)
        {
            if (_building >= 0) inside = map.Buildings[_building];
            TileKey[] missing = _tiles!.Look(map, _view, _building, _floor, _options.Around.Value, _colours, _worker!);
            _worker!.Want(missing, _ink!, _colours);
        }
        _plan.Draw(_scene, _view, _choice!, inside, _floor, _sketch);
        if (!_marks!.Draw(_sketch)) _isDirty = true;
        Say(Status(inside));
    }

    private string Status(SatelliteBuilding? inside)
    {
        if (!_scene.InRaid) return _link!.Trouble.Length > 0 ? _link.Trouble : _link.IsConnected ? "Waiting for the raid" : "Connecting to Satellite";
        if (_scene.Map == null) return _worker!.Why.Length > 0 ? _worker.Why : "Fetching the map";
        if (_link!.Trouble.Length > 0) return _link.Trouble;
        if (inside == null || inside.Floors.Length < 2) return "";
        return FloorSteps.Name(inside.Floors, inside.Ground, _floor);
    }

    private void Say(string text)
    {
        if (text == _said) return;
        _said = text;
        _plan.HasStatus = text.Length > 0;
        _status!.text = text;
        _again = true;
    }

    // ---- What the player does ------------------------------------------------------------------------------------------------------------

    public bool Follow()
    {
        bool picked = _picked != null;
        _picked = null;
        if (!_view.Follow() && !picked) return false;
        _byHand = true;
        return true;
    }

    public bool Pan(float right, float up)
    {
        if (!IsVisible || _scene.Map == null) return false;
        _view.Pan(right, up);
        return _byHand = true;
    }

    // It measures in the game's own metres: east is x and north is z.
    public Vector2? OnPage(Vector3 place)
    {
        if (!IsVisible || _scene.Map == null || _view.Scale <= 0f) return null;
        (float right, float up) = _view.At(place.x, place.z);
        return new Vector2(right, up);
    }

    public Vector2? Under(float right, float up)
    {
        if (!IsVisible || _scene.Map == null || _view.Scale <= 0f) return null;
        (float east, float north) = _view.Under(right, up);
        return new Vector2(east, north);
    }

    public bool Zoom(float notches, float right = 0f, float up = 0f) => IsVisible && _scene.Map != null && _view.Zoom(notches, right, up);
    public bool ZoomTo(float level) => IsVisible && _scene.Map != null && _view.ZoomTo(level);

    // ---- Colours ---------------------------------------------------------------------------------------------------------------------------

    public bool Paint(PageColours? page)
    {
        try
        {
            if (!_isVisible && _lastUpdate > 0f)
            {
                // Called every frame, also while the PDA is away: the place to tidy up after a while.
                float gone = Time.unscaledTime - _lastUpdate;
                if (_link != null && gone > CloseAfter) Close();
                if (gone > ForgetAfter) { _lastUpdate = 0f; _tiles?.Clear(keepWhole: true); }
            }
            // While another page is open there is nothing to paint, and painting it back and forth would make every picture again.
            if (_paintedOnce && (page == _page || !_isVisible)) return false;
            (_page, _paintedOnce) = (page, true);
            if (_marks != null) Colour();
            return true;
        }
        catch (Exception e)
        {
            Report("the map in the theme's colours", e);
            return false;
        }
    }

    private void Colour()
    {
        _brightness = _options.Brightness.Value;
        int[] ramp = PhotoInk.Ramp(_page, _brightness);
        if (_page != null) for (int i = 0; i < ramp.Length; i++) { Color32 c = Picture(ramp[i]); ramp[i] = c.r << 16 | c.g << 8 | c.b; }
        _ink = new PhotoInk(ramp, _page);
        _colours++;
        if (_marks == null) return;
        _marks.Colour(_page);
        int ground = _page?.Ink ?? 0x14181A;
        _ground!.color = Palette.Seen(ground);
        _credit!.color = Palette.Seen(MarkInks.Of(MarkInk.Letters, _page));
        _status!.color = Palette.Seen(MarkInks.Of(MarkInk.Letters, _page));
        _again = true;
    }

    /// <summary>What a colour has to be in a picture or a material, to be seen as 0xRRGGBB. Those of the page's own parts are converted once more by the game on some systems.</summary>
    internal static Color Picture(int rgb)
    {
        Color seen = Palette.Seen(rgb), ink = Palette.Seen(Plugin.Settings.Colours.Ink);
        return Mathf.Abs(ink.g - Palette.Outline.g) > 0.002f ? seen.gamma : seen;
    }

    // ---- What goes wrong --------------------------------------------------------------------------------------------------------------------

    private void Break(Exception e)
    {
        _broken = "The Satellite map does not work with this version";
        Report("showing the map", e, true);
        try { Dispose(); } catch (Exception) { /* It is off in any case. */ }
    }

    /// <summary>Each thing once.</summary>
    private void Report(string what, Exception? e, bool whole = false)
    {
        string text = e == null ? what : $"{what}: {(whole ? e.ToString() : $"{e.GetType().Name}: {e.Message}")}";
        if (_reported.Count < 20 && _reported.Add(text)) Plugin.Logger.LogWarning($"Satellite map: {text}. The rest of the PDA is not affected.");
    }
}
