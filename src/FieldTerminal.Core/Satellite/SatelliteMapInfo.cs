using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

public enum ZoneKind { Mine, Claymore, Sniper }

/// <summary>A field one should stay out of.</summary>
public sealed class SatelliteZone
{
    public ZoneKind Kind;
    public float[] Line = [];
    public float East, North, Reach;
    public bool IsOff;
}

/// <summary>One floor, or a part of one, of a building.</summary>
public sealed class SatellitePart
{
    public int Floor;
    public float High, Ceiling;
    public float[][] Loops = [];
}

public sealed class SatelliteBuilding
{
    public float[][] Loops = [];
    public SatellitePart[] Parts = [];
    /// <summary>Which floor one walks into from outside. 0: not known.</summary>
    public int Ground;
    public float West, South, East, North;
    /// <summary>Its floors, lowest first.</summary>
    public int[] Floors = [];

    public bool Has(float e, float n, float beyond = 0f) => e >= West - beyond && e <= East + beyond && n >= South - beyond && n <= North + beyond && (beyond > 0f || Shapes.Inside(Loops, e, n));

    /// <summary>The floor somebody at this place is on. 0: on none of them.</summary>
    public int FloorAt(float e, float n, float high)
    {
        // On the stairs the next floor counts from a metre below it. On a landing nothing is right below: then the floor last left.
        const float step = 1f;
        SatellitePart? under = null, lower = null, above = null;
        foreach (SatellitePart part in Parts)
        {
            if (part.High <= high + step)
            {
                if (lower == null || part.High > lower.High) lower = part;
                if ((under == null || part.High > under.High) && Shapes.Inside(part.Loops, e, n)) under = part;
            }
            else if (above == null || part.High < above.High) above = part;
        }
        under ??= lower;
        if (under == null) return 0; // below all of it
        // Over the ceiling of the highest one is the roof.
        if (above == null && high > MathF.Max(under.Ceiling, under.High + 2.2f) + 0.3f) return 0;
        return under.Floor;
    }
}

public static class Shapes
{
    /// <summary>Whether a point is inside. A line within another one is a hole.</summary>
    public static bool Inside(float[][] loops, float e, float n)
    {
        bool inside = false;
        foreach (float[] l in loops)
            for (int i = 0, last = l.Length - 2; i + 1 < l.Length; last = i, i += 2)
                if (l[i + 1] > n != l[last + 1] > n && e < (l[last] - l[i]) * (n - l[i + 1]) / (l[last + 1] - l[i + 1]) + l[i]) inside = !inside;
        return inside;
    }
}

/// <summary>What Satellite knows about the picture of a place: where it lies, its tiles, buildings and minefields.</summary>
public sealed class SatelliteMapInfo
{
    public string Loc = "", Version = "";
    public float West, South, Tile = 64f;
    public int Pixels = 768, Columns, Rows;
    public bool HasSmall;
    public SatelliteZone[] Zones = [];
    public SatelliteBuilding[] Buildings = [];
    /// <summary>For each floor, the tiles that have a picture of it: row * columns + column.</summary>
    public HashSet<int>[] FloorTiles = [];

    public float East => West + Columns * Tile;
    public float North => South + Rows * Tile;
    public float Density => Pixels / Tile;

    /// <param name="floor">0: from above.</param>
    public string Path(int x, int y, int floor, bool small) => $"map/{Uri.EscapeDataString(Loc)}/{Version}/{x}_{y}{(floor > 0 ? "_f" + floor : "")}{(small ? "_s" : "")}.jpg";
    public bool HasFloor(int x, int y, int floor) => floor > 0 && floor <= FloorTiles.Length && FloorTiles[floor - 1].Contains(y * Columns + x);

    public SatelliteBuilding? BuildingAt(float e, float n)
    {
        foreach (SatelliteBuilding b in Buildings) if (b.Has(e, n)) return b;
        return null;
    }

    /// <summary>Reads the one map that fits best out of the list of all of them, which is more than a megabyte. Null: Satellite has no picture of this place.</summary>
    /// <param name="missing">What the add-on with this place is called, if there is one.</param>
    public static SatelliteMapInfo? Read(JsonText json, byte[] text, string loc, string season, out string? missing)
    {
        missing = null;
        (int Rank, int Start, int End) best = (0, 0, 0);
        json.On(text);
        if (json.Enter('{'))
            while (json.Next())
            {
                if (json.Is("maps") && json.Enter('['))
                    while (json.Next())
                    {
                        int start = json.Place;
                        json.Skip();
                        int end = json.Place;
                        int rank = Rank(new JsonHead(text, start, end).Loc, loc, season);
                        if (rank > best.Rank) best = (rank, start, end);
                    }
                else if (json.Is("addons") && json.Enter('['))
                    while (json.Next())
                    {
                        string its = "", name = "";
                        if (json.Enter('{')) while (json.Next()) { if (json.Is("loc")) its = json.Text(); else if (json.Is("name")) name = json.Text(); else json.Skip(); }
                        if (Rank(its, loc, season) > 0) missing = name;
                    }
                else if (!json.Is("maps") && !json.Is("addons")) json.Skip();
            }
        return best.Rank == 0 ? null : One(json.On(text, best.Start, best.End));
    }

    /// <summary>Season maps come as "Woods@snow", other versions of a place as "Interchange~old".</summary>
    public static int Rank(string has, string wanted, string season)
    {
        string dress = season switch { "Winter" => "@snow", "AutumnLate" => "@lateautumn", "SpringEarly" => "@earlyspring", _ => "" };
        static string Plain(string loc) => loc.Split('~', '@')[0];
        static string Place(string loc) => Plain(loc).ToLowerInvariant() switch { "factory4_night" => "factory4_day", "sandbox_high" => "sandbox", { } other => other };
        const StringComparison any = StringComparison.OrdinalIgnoreCase;
        if (has.Length == 0 || wanted.Length == 0) return 0;
        if (dress != "" && string.Equals(has, wanted + dress, any)) return 6;
        if (string.Equals(has, wanted, any)) return 5;
        if (dress != "" && string.Equals(has, Plain(wanted) + dress, any)) return 4;
        if (string.Equals(has, Plain(wanted), any)) return 3;
        // Factory by night has the walls it has by day, and Ground Zero is the same for everybody.
        return has.IndexOf('~') < 0 && has.IndexOf('@') < 0 && Place(has) == Place(wanted) ? 2 : 0;
    }

    private static SatelliteMapInfo One(JsonText json)
    {
        var map = new SatelliteMapInfo();
        if (!json.Enter('{')) return map;
        while (json.Next())
        {
            if (json.Is("loc")) map.Loc = json.Text();
            else if (json.Is("v")) map.Version = json.Text();
            else if (json.Is("min")) (map.West, map.South, _) = json.Spot();
            else if (json.Is("tile")) map.Tile = json.Float();
            else if (json.Is("px")) map.Pixels = json.Int();
            else if (json.Is("cols")) map.Columns = json.Int();
            else if (json.Is("rows")) map.Rows = json.Int();
            else if (json.Is("small")) map.HasSmall = json.Flag();
            else if (json.Is("zones")) map.Zones = Zones_(json);
            else if (json.Is("floors")) Floors_(json, map);
            else json.Skip();
        }
        // Whatever comes from outside has to make sense before memory is set aside for it.
        if (map.Tile is not (> 1f and < 4000f) || map.Pixels is < 16 or > 4096 || map.Columns is < 1 or > 200 || map.Rows is < 1 or > 200) throw new FormatException($"a map of {map.Columns} x {map.Rows} tiles with {map.Pixels} pixels for {map.Tile} m");
        return map;
    }

    private static SatelliteZone[] Zones_(JsonText json)
    {
        var all = new List<SatelliteZone>();
        if (json.Enter('['))
            while (json.Next())
            {
                var zone = new SatelliteZone();
                if (!json.Enter('{')) continue;
                while (json.Next())
                {
                    if (json.Is("k")) zone.Kind = json.Text() switch { "claymore" => ZoneKind.Claymore, "sniper" => ZoneKind.Sniper, _ => ZoneKind.Mine };
                    else if (json.Is("p")) zone.Line = json.Loop();
                    else if (json.Is("off")) zone.IsOff = json.Flag();
                    else json.Skip();
                }
                int points = zone.Line.Length / 2;
                if (points < 3) continue;
                for (int i = 0; i < points; i++) { zone.East += zone.Line[2 * i] / points; zone.North += zone.Line[2 * i + 1] / points; }
                for (int i = 0; i < points; i++) zone.Reach = MathF.Max(zone.Reach, MathF.Max(MathF.Abs(zone.Line[2 * i] - zone.East), MathF.Abs(zone.Line[2 * i + 1] - zone.North)));
                all.Add(zone);
            }
        return all.ToArray();
    }

    private static float[][] Loops_(JsonText json)
    {
        var all = new List<float[]>();
        if (json.Enter('[')) while (json.Next()) { float[] one = json.Loop(); if (one.Length >= 6) all.Add(one); }
        return all.ToArray();
    }

    private static void Floors_(JsonText json, SatelliteMapInfo map)
    {
        var buildings = new List<SatelliteBuilding>();
        var tiles = new List<HashSet<int>>();
        if (!json.Enter('{')) return;
        while (json.Next())
        {
            if (json.Is("tiles") && json.Enter('[')) while (json.Next()) tiles.Add([.. json.Ints()]);
            else if (json.Is("buildings") && json.Enter('['))
                while (json.Next())
                {
                    var b = new SatelliteBuilding();
                    var parts = new List<SatellitePart>();
                    if (!json.Enter('{')) continue;
                    while (json.Next())
                    {
                        if (json.Is("l")) b.Loops = Loops_(json);
                        else if (json.Is("gn")) b.Ground = json.Int();
                        else if (json.Is("parts") && json.Enter('['))
                            while (json.Next())
                            {
                                var part = new SatellitePart();
                                if (!json.Enter('{')) continue;
                                while (json.Next())
                                {
                                    if (json.Is("n")) part.Floor = json.Int();
                                    else if (json.Is("h")) part.High = json.Float();
                                    else if (json.Is("t")) part.Ceiling = json.Float();
                                    else if (json.Is("l")) part.Loops = Loops_(json);
                                    else json.Skip();
                                }
                                if (part.Floor > 0 && part.Loops.Length > 0) parts.Add(part);
                            }
                        else if (!json.Is("parts")) json.Skip();
                    }
                    if (parts.Count == 0 || b.Loops.Length == 0) continue;
                    b.Parts = parts.ToArray();
                    var floors = new SortedSet<int>();
                    foreach (SatellitePart part in parts) floors.Add(part.Floor);
                    b.Floors = [.. floors];
                    (b.West, b.South, b.East, b.North) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                    foreach (float[] l in b.Loops)
                        for (int i = 0; i + 1 < l.Length; i += 2)
                        {
                            (b.West, b.East) = (MathF.Min(b.West, l[i]), MathF.Max(b.East, l[i]));
                            (b.South, b.North) = (MathF.Min(b.South, l[i + 1]), MathF.Max(b.North, l[i + 1]));
                        }
                    buildings.Add(b);
                }
            else if (!json.Is("tiles") && !json.Is("buildings")) json.Skip();
        }
        (map.Buildings, map.FloorTiles) = (buildings.ToArray(), tiles.ToArray());
    }

    /// <summary>Only the name of a map, without reading all of it.</summary>
    private readonly struct JsonHead(byte[] text, int start, int end)
    {
        public string Loc
        {
            get
            {
                JsonText json = new JsonText().On(text, start, end);
                if (json.Enter('{')) while (json.Next()) { if (json.Is("loc")) return json.Text(); json.Skip(); }
                return "";
            }
        }
    }
}
