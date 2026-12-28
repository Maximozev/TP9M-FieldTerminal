using FieldTerminal.Core.Satellite;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The photographs on the page: which ones are needed for what is seen, and the pictures that show them.</summary>
internal sealed class SatelliteTiles
{
    // Small ones take about 60 kB, large ones 400, a tile of a floor 700, the whole place 2 to 3 MB.
    private const float PixelsPerUnit = 3.4f; // as in PdaScreen
    private const int MostSmall = 160, MostLarge = 40, MostFloors = 14, MostWantedSmall = 90, MostWantedLarge = 24;

    private static readonly (TileKind, int)[] Limits = [(TileKind.Small, MostSmall), (TileKind.Large, MostLarge), (TileKind.Floor, MostFloors)];

    private sealed class Tile
    {
        public Texture2D? Texture;
        public required RawImage Image;
        public int Version, Used;
        public bool IsShown = true;
    }

    private readonly Dictionary<TileKey, Tile> _tiles = [];
    private readonly List<(float Far, TileKey Key)> _near = [];
    private readonly List<TileKey> _wanted = [];
    private readonly HashSet<TileKey> _seen = [];
    private readonly Stack<RawImage>[] _spare = [new(), new(), new(), new()];
    private readonly RectTransform[] _layers = new RectTransform[4];
    private readonly RectTransform _ground, _inside;
    private readonly RawImage _dim;
    private float _middleE, _middleN;
    private int _round;
    private float _light = -1f;

    public SatelliteTiles(RectTransform root)
    {
        _ground = SatelliteMap.Part("Ground", root);
        foreach (TileKind kind in (TileKind[])[TileKind.Whole, TileKind.Small, TileKind.Large]) _layers[(int)kind] = SatelliteMap.Part(kind.ToString(), _ground);
        RectTransform dim = SatelliteMap.Part("Dim", root);
        SatelliteMap.Fill(dim);
        _dim = dim.gameObject.AddComponent<RawImage>();
        _dim.raycastTarget = false;
        _dim.enabled = false;
        _inside = _layers[(int)TileKind.Floor] = SatelliteMap.Part("Floor", root);
    }


    /// <summary>Hands a finished picture to the graphics card.</summary>
    public void Take(ReadyTile ready, SatelliteMapInfo map)
    {
        (_middleE, _middleN) = ((map.West + map.East) / 2f, (map.South + map.North) / 2f);
        var texture = new Texture2D(ready.Wide, ready.High, ready.IsClear ? TextureFormat.DXT5 : TextureFormat.DXT1, ready.Levels, false)
        {
            wrapMode = TextureWrapMode.Clamp, filterMode = ready.Levels > 1 ? FilterMode.Trilinear : FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, name = "PDA map",
        };
        if (ready.Levels > 1) Compat.FullSize.Keep(texture);
        unsafe { fixed (byte* from = ready.Bytes) texture.LoadRawTextureData((nint)from, ready.Length); }
        texture.Apply(false, true);
        if (_tiles.TryGetValue(ready.Key, out Tile? tile)) { if (tile.Texture != null) UnityEngine.Object.Destroy(tile.Texture); }
        else _tiles[ready.Key] = tile = new Tile { Image = Picture(ready.Key.Kind) };
        (tile.Texture, tile.Version, tile.Used) = (texture, ready.Version, _round);
        tile.Image.texture = texture;
        RectTransform place = tile.Image.rectTransform;
        place.sizeDelta = new Vector2(ready.East - ready.West, ready.North - ready.South);
        // The rough one of a floor lies under the sharp ones, whichever came first.
        if (ready.Key.Kind == TileKind.Floor) { if (ready.Key.Y == 0) place.SetAsFirstSibling(); else place.SetAsLastSibling(); }
        place.anchoredPosition = new Vector2((ready.West + ready.East) / 2f - _middleE, (ready.South + ready.North) / 2f - _middleN);
        // Not before it is known whether it is still wanted, see Look.
        tile.IsShown = tile.Image.enabled = _seen.Contains(ready.Key);
    }

    private RawImage Picture(TileKind kind)
    {
        if (_spare[(int)kind].Count > 0) return _spare[(int)kind].Pop();
        var image = SatelliteMap.Part("Tile", _layers[(int)kind]).gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        return image;
    }

    /// <summary>Lays the photographs where the view has them, and says which ones are missing.</summary>
    /// <param name="building">The number of the one that is looked into, less than zero for none.</param>
    public TileKey[] Look(SatelliteMapInfo map, SatelliteView view, int building, int floor, float around, int version, SatelliteWorker worker)
    {
        _round++;
        (_middleE, _middleN) = ((map.West + map.East) / 2f, (map.South + map.North) / 2f);
        (float x, float y) = view.At(_middleE, _middleN);
        Lay(_ground);
        Lay(_inside);
        void Lay(RectTransform ground)
        {
            ground.anchoredPosition = new Vector2(x, y);
            ground.localScale = new Vector3(view.Scale, view.Scale, 1f);
            ground.localRotation = Quaternion.Euler(0f, 0f, view.Turn);
        }

        _wanted.Clear();
        _seen.Clear();
        float pixels = view.Scale * PixelsPerUnit; // on the screen, for a metre
        var whole = new TileKey(TileKind.Whole, 0, 0, 0);
        bool hasWhole = _tiles.TryGetValue(whole, out Tile? all);
        float wholeDensity = hasWhole ? all!.Texture!.width / (map.Columns * map.Tile) : 0f;
        _seen.Add(whole);
        if (pixels > wholeDensity * 1.5f) Near(map, view, TileKind.Small, MostWantedSmall);
        if (building >= 0 && floor > 0)
        {
            // All of it at once, roughly, and then sharply what is on the page.
            TileKey rough = new(TileKind.Floor, building, 0, floor);
            Want(rough);
            if (_tiles.TryGetValue(rough, out Tile? laid) && pixels > laid.Texture!.width / laid.Image.rectTransform.sizeDelta.x * 1.3f)
            {
                SatelliteBuilding b = map.Buildings[building];
                Near(map, view, TileKind.Large, MostWantedLarge, false);
                foreach ((_, TileKey key) in _near)
                {
                    float west = map.West + key.X * map.Tile, south = map.South + key.Y * map.Tile;
                    if (west < b.East && west + map.Tile > b.West && south < b.North && south + map.Tile > b.South) Want(new TileKey(TileKind.Floor, building, 1 + key.Y * map.Columns + key.X, floor));
                }
            }
        }
        if (pixels > 256f / map.Tile * 1.4f || !map.HasSmall && pixels > 256f / map.Tile) Near(map, view, TileKind.Large, MostWantedLarge);
        _wanted.Add(whole);

        foreach (KeyValuePair<TileKey, Tile> one in _tiles)
        {
            bool shown = _seen.Contains(one.Key);
            if (shown) one.Value.Used = _round;
            if (one.Value.IsShown != shown) one.Value.Image.enabled = one.Value.IsShown = shown;
        }
        float dark = building >= 0 && floor > 0 && _tiles.ContainsKey(new TileKey(TileKind.Floor, building, 0, floor)) ? 1f - around : 0f;
        if (dark != _light)
        {
            _light = dark;
            _dim.enabled = dark > 0f;
            _dim.color = new Color(0f, 0f, 0f, dark);
        }
        Forget(worker);
        _wanted.RemoveAll(key => _tiles.TryGetValue(key, out Tile? there) && there.Version == version);
        return _wanted.ToArray();
    }

    private void Want(TileKey key) { _wanted.Add(key); _seen.Add(key); }

    private void Near(SatelliteMapInfo map, SatelliteView view, TileKind kind, int most, bool wants = true)
    {
        _near.Clear();
        float w = view.Wide / 2f, h = view.High / 2f, least = float.MaxValue, right = float.MinValue, low = float.MaxValue, high = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            (float e, float n) = view.Under((i & 1) == 0 ? -w : w, i < 2 ? -h : h);
            (least, right, low, high) = (Math.Min(least, e), Math.Max(right, e), Math.Min(low, n), Math.Max(high, n));
        }
        int x0 = Math.Max(0, (int)MathF.Floor((least - map.West) / map.Tile)), x1 = Math.Min(map.Columns - 1, (int)MathF.Floor((right - map.West) / map.Tile));
        int y0 = Math.Max(0, (int)MathF.Floor((low - map.South) / map.Tile)), y1 = Math.Min(map.Rows - 1, (int)MathF.Floor((high - map.South) / map.Tile));
        float reach = map.Tile * 0.71f * view.Scale;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                (float atX, float atY) = view.At(map.West + (x + 0.5f) * map.Tile, map.South + (y + 0.5f) * map.Tile);
                // While the map lies turned, the corners of that rectangle are not on the page.
                if (MathF.Abs(atX) < w + reach && MathF.Abs(atY) < h + reach) _near.Add((atX * atX + atY * atY, new TileKey(kind, x, y, 0)));
            }
        _near.Sort((a, b) => a.Far.CompareTo(b.Far));
        for (int i = 0; wants && i < _near.Count && i < most; i++) Want(_near[i].Key);
    }

    // What was not looked at for the longest time goes first.
    private void Forget(SatelliteWorker worker)
    {
        foreach ((TileKind kind, int most) in Limits)
        {
            int count = 0;
            foreach (TileKey key in _tiles.Keys) if (key.Kind == kind) count++;
            for (; count > most; count--)
            {
                TileKey oldest = default;
                int used = _round;
                foreach (KeyValuePair<TileKey, Tile> one in _tiles) if (one.Key.Kind == kind && one.Value.Used < used) (oldest, used) = (one.Key, one.Value.Used);
                if (used == _round) break;
                Drop(oldest);
                worker.Out.TryRemove(oldest, out _);
            }
        }
    }

    private void Drop(TileKey key)
    {
        Tile tile = _tiles[key];
        _tiles.Remove(key);
        if (tile.Texture != null) UnityEngine.Object.Destroy(tile.Texture);
        if (tile.Image == null) return;
        tile.Image.texture = null;
        tile.Image.enabled = false;
        _spare[(int)key.Kind].Push(tile.Image);
    }

    /// <summary>Another map, or nobody has looked for a while.</summary>
    /// <param name="keepWhole">The picture of the whole place stays: it takes the longest to make.</param>
    public void Clear(bool keepWhole = false)
    {
        foreach (TileKey key in _tiles.Keys.ToList()) if (!keepWhole || key.Kind != TileKind.Whole) Drop(key);
    }

    /// <summary>What there is, in which colours, for a new worker.</summary>
    public IEnumerable<(TileKey Key, int Version)> Have => _tiles.Select(t => (t.Key, t.Value.Version));
}
