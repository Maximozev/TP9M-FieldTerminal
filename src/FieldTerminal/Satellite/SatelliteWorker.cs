using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using FieldTerminal.Core;
using FieldTerminal.Core.Satellite;

namespace FieldTerminal;

// By JoelHauser.

/// <summary>For a floor X is the number of the building, and Y 0 for all of it, roughly, or one more than the number of the tile that lies on it.</summary>
internal enum TileKind : byte { Whole, Small, Large, Floor }

internal readonly record struct TileKey(TileKind Kind, int X, int Y, int Floor);

/// <summary>A picture that only has to be handed to the graphics card.</summary>
internal sealed class ReadyTile
{
    public required SatelliteMapInfo Map;
    public TileKey Key;
    public int Version, Wide, High, Levels, Length;
    public bool IsClear;
    public byte[] Bytes = [];
    public float West, South, East, North;
}

/// <summary>
/// Does everything that takes long, on a thread of its own: fetches the map, opens its pictures, gives them the colours of the page and
/// packs them. Nothing in here touches the game.
/// </summary>
internal sealed class SatelliteWorker
{
    private const int LargestWhole = 2048, MostFile = 16 * 1024 * 1024;
    private const long MostKept = 32L * 1024 * 1024;

    private sealed class Order { public required TileKey[] Tiles; public required PhotoInk Ink; public int Version; }
    private sealed class Whole { public uint[] Pixels = []; public int Next, Version, Wide, High, Shrink, Tile; }

    private readonly SatelliteLink _link;
    private readonly AutoResetEvent _news = new(false);
    private readonly PhotoReader _reader = new();
    private readonly JsonText _json = new();
    private readonly FloorPicture _floors = new();
    private readonly Dictionary<string, (byte[]? File, int Used)> _files = [];
    private readonly ConcurrentBag<byte[]> _spare = [];
    private readonly HashSet<TileKey> _broken = [];
    private uint[] _pixels = [];
    private long _kept;
    private int _uses;
    private Whole? _whole;

    private volatile Order? _order;
    private volatile string _place = ""; // location and season, with a | between
    private volatile SatelliteChoice _choice = new();
    private readonly string _mark;
    private volatile bool _stopped;

    public ConcurrentQueue<ReadyTile> Ready { get; } = new();
    /// <summary>What has been handed out, in which colours. The map takes away what it has thrown out.</summary>
    public ConcurrentDictionary<TileKey, int> Out { get; } = new();
    public volatile SatelliteMapInfo? Map;
    public volatile MapSpot[]? Spots;
    /// <summary>Why there is no map. Empty: there is one, or it is not known yet.</summary>
    public volatile string Why = "";
    public event Action<string>? Failed;
    public double Busy { get; private set; } // milliseconds of work so far, without waiting
    public int Made { get; private set; }

    /// <param name="map">What an earlier one has found out about this place already.</param>
    public SatelliteWorker(SatelliteLink link, string place, SatelliteMapInfo? map, string mapsMark)
    {
        (_link, _place, Map, _mark) = (link, place, map, mapsMark);
        new Thread(Work) { IsBackground = true, Name = "PDA map: pictures", Priority = ThreadPriority.Lowest }.Start();
    }

    /// <summary>Which raid this is about.</summary>
    /// <param name="place">Location and season, with a | between.</param>
    public void Go(string place)
    {
        if (place == _place) return;
        lock (_news)
        {
            (Map, Spots, Why) = (null, null, "");
            _place = place;
        }
        _news.Set();
    }

    public void Choose(SatelliteChoice choice) { _choice = choice; _news.Set(); }

    /// <summary>The pictures that are missing, the most important one first.</summary>
    public void Want(TileKey[] tiles, PhotoInk ink, int version) { _order = new Order { Tiles = tiles, Ink = ink, Version = version }; _news.Set(); }

    public void GiveBack(byte[] bytes) { if (_spare.Count < 6) _spare.Add(bytes); }
    public void Stop() { _stopped = true; _news.Set(); }
    private bool IsStopped => _stopped || _link.IsStopped;

    private byte[] Room(int length)
    {
        if (_spare.TryTake(out byte[]? old) && old.Length >= length && old.Length < length * 4) return old;
        return new byte[length];
    }

    private void Work()
    {
        string at = Map != null ? _place : "", mark = _mark;
        SatellitePlaces? places = null;
        SatelliteThings? things = null;
        SatelliteQuests? quests = null;
        SatelliteChoice? choice = null;
        bool sort = false;
        int nextTry = 0;
        while (!IsStopped)
        {
            bool did = false;
            try
            {
                string place = _place;
                if (place != at)
                {
                    (at, mark, places, sort, nextTry, _whole) = (place, "", null, true, 0, null);
                    (Map, Spots, Why) = (null, null, ""); // one from the place before can have come in at the same moment
                    _broken.Clear();
                    _files.Clear();
                    _kept = 0;
                }
                string[] names = (at + "|").Split('|');
                bool late = nextTry != 0 && unchecked(Environment.TickCount - nextTry) < 0;
                if (names[0].Length > 0 && !late && (Map == null || mark != _link.MapsMark && _link.MapsMark.Length > 0))
                {
                    nextTry = Environment.TickCount + 8000;
                    mark = _link.MapsMark;
                    byte[] text = _link.Get("api/maps", 64 * 1024 * 1024) ?? throw new InvalidDataException("the server has no list of maps");
                    SatelliteMapInfo? found = SatelliteMapInfo.Read(_json, text, names[0], names[1], out string? addon);
                    lock (_news) // or the game goes to another place between the question and the answer
                    {
                        if (place != _place) continue;
                        if (Map is not { } old || found == null || old.Loc != found.Loc || old.Version != found.Version)
                        {
                            Map = found;
                            Why = found != null ? "" : addon != null ? $"Satellite needs its add-on {addon} for this map" : "Satellite has no picture of this map";
                            _whole = null;
                            _broken.Clear();
                        }
                    }
                    did = true;
                }
                if (Map is { } map)
                {
                    if (places == null)
                    {
                        byte[]? text = _link.Get("api/places?loc=" + Uri.EscapeDataString(names[0]), 32 * 1024 * 1024);
                        places = text == null ? new SatellitePlaces() : SatellitePlaces.Read(_json.On(text)) ?? new SatellitePlaces();
                        (sort, did) = (true, true);
                    }
                    SatelliteChoice wanted = _choice;
                    if (!wanted.NeedsThings) (_link.Things, things) = (null, null); // it is not kept up to date then
                    else if (_link.Things == null && things == null)
                    {
                        // Only what changes is sent by itself, so the first time it is asked for.
                        byte[]? text = _link.Get("api/things?session=" + _link.Session, 64 * 1024 * 1024);
                        things = text == null ? new SatelliteThings() : SatelliteThings.Read(_json.On(text));
                        (sort, did) = (true, true);
                    }
                    if (_link.Things is { } news && news != things) { things = news; sort = true; }
                    if (_link.Quests != quests) { quests = _link.Quests; sort = true; }
                    if (choice != wanted) { choice = wanted; sort = true; }
                    if (sort)
                    {
                        sort = false;
                        MapSpot[] spots = SatelliteSpots.Pick(wanted, names[0], places, things, quests);
                        lock (_news) if (place == _place) Spots = spots;
                        did = true;
                    }
                    if (Ready.Count < 3 && place == _place) did |= Picture(map);
                }
            }
            catch (Exception e)
            {
                if (!IsStopped) Failed?.Invoke($"{e.GetType().Name}: {e.Message}");
                _news.WaitOne(1000);
            }
            if (!did) _news.WaitOne(Ready.Count > 0 ? 15 : 250);
        }
    }

    /// <summary>Makes the next picture. False when there is nothing to do.</summary>
    private bool Picture(SatelliteMapInfo map)
    {
        if (_order is not { } order) return false;
        foreach (TileKey key in order.Tiles)
        {
            if (Out.TryGetValue(key, out int has) && has == order.Version || _broken.Contains(key)) continue;
            long from = Stopwatch.GetTimestamp();
            ReadyTile? made = key.Kind switch { TileKind.Whole => Step(map, order), TileKind.Floor => Floor(map, key, order), _ => Tile(map, key, order) };
            Busy += (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
            if (made != null) { Made++; Out[key] = order.Version; Ready.Enqueue(made); }
            else if (key.Kind != TileKind.Whole && order == _order) _broken.Add(key);
            return true;
        }
        return false;
    }

    private Photo? Open(SatelliteMapInfo map, int x, int y, int floor, bool small)
    {
        string path = map.Path(x, y, floor, small);
        if (!_files.TryGetValue(path, out (byte[]? File, int Used) kept))
        {
            try { kept.File = _link.Get(path, MostFile); }
            // The server did answer, so asking again would give the same, and keep all the others waiting.
            catch (Exception e) when (e is InvalidDataException or WebException { Response: not null }) { Failed?.Invoke($"{path}: {e.Message}"); }
            _kept += kept.File?.Length ?? 0;
            if (_kept > MostKept) Clean();
        }
        _files[path] = (kept.File, ++_uses);
        if (kept.File == null) return null;
        try { return _reader.Read(kept.File, kept.File.Length); }
        catch (Exception e) when (e is IndexOutOfRangeException or InvalidDataException)
        {
            Failed?.Invoke($"{path} is damaged ({e.Message})");
            return null;
        }
    }

    private void Clean()
    {
        foreach (KeyValuePair<string, (byte[]? File, int Used)> one in _files.OrderBy(f => f.Value.Used).ToList())
        {
            if (_kept < MostKept * 3 / 4) return;
            _kept -= one.Value.File?.Length ?? 0;
            _files.Remove(one.Key);
        }
    }

    private ReadyTile? Tile(SatelliteMapInfo map, TileKey key, Order order)
    {
        if (Open(map, key.X, key.Y, 0, key.Kind == TileKind.Small && map.HasSmall) is not { } photo) return null;
        // A map without small ones has its large ones made smaller.
        int shrink = key.Kind == TileKind.Small && !map.HasSmall && photo.Width >= 512 ? photo.Width / 256 : 1;
        int wide = photo.Width / shrink & ~3, high = photo.Height / shrink & ~3;
        if (wide < 4 || high < 4) return null;
        if (_pixels.Length < wide * high) _pixels = new uint[wide * high];
        if (wide != photo.Width / shrink) return null; // odd sizes: none are known
        order.Ink.Draw(photo, _pixels, wide, 0, 0, shrink);
        return Pack(map, key, order.Version, _pixels, wide, high, 3, false, map.West + key.X * map.Tile, map.South + key.Y * map.Tile, map.West + (key.X + 1) * map.Tile, map.South + (key.Y + 1) * map.Tile);
    }

    private ReadyTile? Floor(SatelliteMapInfo map, TileKey key, Order order)
    {
        if (key.X >= map.Buildings.Length) return null;
        int tile = key.Y - 1;
        if (!_floors.Draw(map, map.Buildings[key.X], key.Floor, tile < 0 ? null : (tile % map.Columns, tile / map.Columns), (x, y, floor, small) => Open(map, x, y, floor, small), order.Ink, () => IsStopped || !Wanted(key))) return null;
        FloorPicture f = _floors;
        return Pack(map, key, order.Version, f.Pixels, f.Wide, f.High, 2, true, f.West, f.South, f.West + f.Wide / f.Density, f.South + f.High / f.Density);
    }

    private bool Wanted(TileKey key) => _order is { } order && Array.IndexOf(order.Tiles, key) >= 0;

    /// <summary>The whole place in one picture, put together from hundreds. One of them at a time, so that what lies around the player is never kept waiting.</summary>
    private ReadyTile? Step(SatelliteMapInfo map, Order order)
    {
        int tile = map.HasSmall ? 256 : map.Pixels;
        if (_whole == null || _whole.Version != order.Version)
        {
            int shrink = 1;
            while (Math.Max(map.Columns, map.Rows) * tile / shrink > LargestWhole) shrink *= 2;
            int wide = map.Columns * tile / shrink + 7 & ~7, high = map.Rows * tile / shrink + 7 & ~7;
            _whole = new Whole { Pixels = new uint[wide * high], Wide = wide, High = high, Shrink = shrink, Tile = tile / shrink, Version = order.Version };
        }
        Whole w = _whole;
        int x = w.Next % map.Columns, y = w.Next / map.Columns;
        if (Open(map, x, y, 0, map.HasSmall) is { } photo && photo.Width / w.Shrink == w.Tile && photo.Height / w.Shrink == w.Tile) order.Ink.Draw(photo, w.Pixels, w.Wide, x * w.Tile, y * w.Tile, w.Shrink);
        if (++w.Next < map.Columns * map.Rows) return null;
        float density = w.Tile / map.Tile;
        ReadyTile made = Pack(map, new TileKey(TileKind.Whole, 0, 0, 0), order.Version, w.Pixels, w.Wide, w.High, 3, false, map.West, map.South, map.West + w.Wide / density, map.South + w.High / density);
        _whole = null;
        return made;
    }

    private ReadyTile Pack(SatelliteMapInfo map, TileKey key, int version, uint[] pixels, int wide, int high, int levels, bool clear, float west, float south, float east, float north)
    {
        levels = Blocks.Levels(wide, high, levels);
        int length = Blocks.Size(wide, high, levels, clear);
        byte[] bytes = Room(length);
        Blocks.Pack(pixels, wide, high, levels, clear, bytes);
        return new ReadyTile { Map = map, Key = key, Version = version, Wide = wide, High = high, Levels = levels, Length = length, IsClear = clear, Bytes = bytes, West = west, South = south, East = east, North = north };
    }
}
