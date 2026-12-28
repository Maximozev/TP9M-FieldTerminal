using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>One floor of a building, cut out along its walls, in one picture. Where that floor has a hole one looks down to the next one.</summary>
public sealed class FloorPicture
{
    public const int Largest = 1280;
    private const byte Nothing = 0, Under = 255;

    private readonly List<float> _cuts = [];
    private byte[] _seen = [];
    private uint[] _tile = [];

    public uint[] Pixels { get; private set; } = [];
    public int Wide { get; private set; }
    public int High { get; private set; }
    public float West { get; private set; }
    public float South { get; private set; }
    public float Density { get; private set; } // pixels for a metre

    /// <param name="tile">Only what lies on this tile of the map, as sharp as it gets. Null: the whole building, roughly, from the small pictures.</param>
    /// <param name="get">The picture of a tile: across, up, and which floor (0: from above). Null when there is none.</param>
    /// <param name="stop">Asked now and then: nobody wants it any more.</param>
    public bool Draw(SatelliteMapInfo map, SatelliteBuilding building, int floor, (int X, int Y)? only, Func<int, int, int, bool, Photo?> get, PhotoInk ink, Func<bool> stop)
    {
        bool rough = only == null && map.HasSmall;
        (float west, float south, float east, float north) = (building.West, building.South, building.East, building.North);
        if (only is { } one)
        {
            (west, east) = (map.West + one.X * map.Tile, map.West + (one.X + 1) * map.Tile);
            (south, north) = (map.South + one.Y * map.Tile, map.South + (one.Y + 1) * map.Tile);
        }
        int shrink = 1, pixels = rough ? 256 : map.Pixels;
        float density = pixels / map.Tile, span = MathF.Max(east - west, north - south);
        while (span * density / shrink > Largest - 8) shrink *= 2;
        Density = density / shrink;
        int tile = pixels / shrink;
        int left = (int)MathF.Floor((west - map.West) * Density + 0.01f), low = (int)MathF.Floor((south - map.South) * Density + 0.01f);
        Wide = Whole((int)MathF.Ceiling((east - map.West) * Density - 0.01f) - left);
        High = Whole((int)MathF.Ceiling((north - map.South) * Density - 0.01f) - low);
        if (Wide > Largest || High > Largest) return false;
        (West, South) = (map.West + left / Density, map.South + low / Density);
        int all = Wide * High;
        if (Pixels.Length < all) { Pixels = new uint[all]; _seen = new byte[all]; }
        Array.Clear(Pixels, 0, all);
        Array.Clear(_seen, 0, all);

        Fill(building.Loops, Under);
        // The nearest one wins, and one below before one above: people look down into a hall, not up.
        for (int i = building.Floors.Length - 1; i >= 0; i--) if (building.Floors[i] > floor) Fill(building, building.Floors[i]);
        foreach (int below in building.Floors) if (below < floor) Fill(building, below);
        Fill(building, floor);

        if (_tile.Length < tile * tile) _tile = new uint[tile * tile];
        int firstX = left / tile, lastX = Math.Min(map.Columns - 1, (left + Wide - 1) / tile), firstY = low / tile, lastY = Math.Min(map.Rows - 1, (low + High - 1) / tile);
        for (int y = Math.Max(0, firstY); y <= lastY; y++)
            for (int x = Math.Max(0, firstX); x <= lastX; x++)
            {
                int x0 = Math.Max(0, x * tile - left), x1 = Math.Min(Wide, (x + 1) * tile - left), y0 = Math.Max(0, y * tile - low), y1 = Math.Min(High, (y + 1) * tile - low);
                foreach (int m in Seen(building, x0, x1, y0, y1))
                {
                    if (stop()) return false;
                    int shown = m == Under ? floor : m;
                    if (get(x, y, map.HasFloor(x, y, shown) ? shown : 0, rough) is not { } photo || photo.Width / shrink != tile || photo.Height / shrink != tile) continue;
                    ink.Draw(photo, _tile, tile, 0, 0, shrink);
                    bool dim = m != floor;
                    for (int row = y0; row < y1; row++)
                    {
                        int o = row * Wide, from = (row + low - y * tile) * tile + left - x * tile;
                        for (int i = x0; i < x1; i++)
                            if (_seen[o + i] == m) Pixels[o + i] = dim ? _tile[from + i] >> 1 & 0x7F7F7F | 0xFF000000u : _tile[from + i];
                    }
                }
            }
        return true;
    }

    private static int Whole(int size) => size + 7 & ~7;

    private IEnumerable<int> Seen(SatelliteBuilding b, int x0, int x1, int y0, int y1)
    {
        var there = new bool[256];
        for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) there[_seen[y * Wide + x]] = true;
        there[Nothing] = false;
        for (int i = 1; i < 256; i++) if (there[i]) yield return i;
    }

    private void Fill(SatelliteBuilding b, int floor)
    {
        foreach (SatellitePart part in b.Parts) if (part.Floor == floor) Fill(part.Loops, (byte)Math.Min(floor, 254));
    }

    private void Fill(float[][] loops, byte with)
    {
        for (int row = 0; row < High; row++)
        {
            float n = South + (row + 0.5f) / Density;
            _cuts.Clear();
            foreach (float[] l in loops)
                for (int i = 0, last = l.Length - 2; i + 1 < l.Length; last = i, i += 2)
                    if (l[i + 1] > n != l[last + 1] > n) _cuts.Add((((l[last] - l[i]) * (n - l[i + 1]) / (l[last + 1] - l[i + 1])) + l[i] - West) * Density);
            _cuts.Sort();
            for (int i = 0; i + 1 < _cuts.Count; i += 2)
            {
                int from = Math.Clamp((int)MathF.Ceiling(_cuts[i] - 0.5f), 0, Wide), to = Math.Clamp((int)MathF.Ceiling(_cuts[i + 1] - 0.5f), 0, Wide);
                for (int x = from, o = row * Wide + from; x < to; x++, o++) if (_seen[o] != Nothing || with == Under) _seen[o] = with; // never outside of the walls
            }
        }
    }
}
