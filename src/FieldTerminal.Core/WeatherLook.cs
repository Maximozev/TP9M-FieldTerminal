using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>
/// The shapes that the weather on a device is drawn with. Drops show the page behind them upside down, as a lens does. What makes them stand out is lit by the world and
/// not by the page: a dark edge under each, and a spot of sky in it.
/// </summary>
public sealed class WeatherLook
{
    public const int OnGlass = 230;
    private const int Around = 14; // points around a drop, and around the dark edge under it: they have the same outline
    /// <summary>Places in the picture of the marks: its left half is dark, its right half white.</summary>
    private static Vector2 Dark => new(0.25f, 0.5f);
    private static Vector2 White => new(0.75f, 0.5f);
    // How far in front of the glass they start, so that they never flicker with it: the dark edges, the drops, the droplets.
    private const float Edge = 0.00010f, Before = 0.00020f, MistBefore = 0.00008f, SmearBefore = 0.00006f;

    private readonly Weathering _weather;
    private readonly Area _screen;
    private readonly float _glass;
    private readonly Vector2 _perMetre;
    private readonly int _spots;

    public WeatherLook(Weathering weather, DeviceUnit unit)
    {
        (_weather, _screen, _glass, _perMetre, _spots) = (weather, unit.Screen, -unit.Front, new Vector2(1f / unit.Screen.Width, 1f / unit.Screen.Height), weather.Relief.Spots.Count);
        Drops = new ShapeList(weather.Glass.Beads.Length, Around, 3);
        Mist = new ShapeList(weather.Glass.Mist.Length, 8, 1);
        Smears = new ShapeList(weather.Glass.Smears.Length, 12, 1);
        Streaks = new StreakShapes(weather.Glass.Streaks.Length);
        Marks = new ShapeList(2 * weather.Glass.Beads.Length + _spots, Around, 1);
        Beads = new ShapeList(_spots, 12, 3);
        Runners = new ShapeList(Runoff.Most, Around, 3);
        Skies = new ShapeList(Runoff.Most, Around, 1);
        Flakes = new ShapeList(weather.Snow.Flakes.Length + 3 * weather.Snow.Clumps.Length, 12, 2);
    }

    /// <summary>Water on the glass, with the page in it.</summary>
    public ShapeList Drops { get; }
    public ShapeList Mist { get; }
    /// <summary>What a glove has smeared.</summary>
    public ShapeList Smears { get; }
    /// <summary>What running drops leave behind.</summary>
    public StreakShapes Streaks { get; }
    /// <summary>Dark edges and spots of sky.</summary>
    public ShapeList Marks { get; }
    /// <summary>Water on the case, in its colours.</summary>
    public ShapeList Beads { get; }
    /// <summary>Water that runs down the case and drips off, and the spots of sky in it. Apart from the others, as they change in every frame.</summary>
    public ShapeList Runners { get; }
    public ShapeList Skies { get; }
    /// <summary>Flakes and clumps.</summary>
    public ShapeList Flakes { get; }

    /// <summary>Brings every shape that changed up to date.</summary>
    /// <param name="tail">On the glass, against the way that water runs.</param>
    public void Draw(Vector2 tail)
    {
        DrawGlass(tail);
        DrawCase();
        DrawRunners(tail);
        DrawSnow();
    }

    private void DrawRunners(Vector2 tail)
    {
        if (!_weather.Off.Changed) return;
        _weather.Off.Changed = false;
        for (int i = 0; i < Runoff.Most; i++)
        {
            Runner d = _weather.Off.Runners[i];
            if (!d.IsThere) { Runners.Hide(i); Skies.Hide(i); continue; }
            Vector3 at = d.At + d.Normal * Before;
            Runners.Dome(i, at, d.Normal, d.R, d.Tall, 0.5f, tail, d.Place, Vector2.Zero, 0f, d.Turn, 0.4f);
            Skies.Spot(i, at + d.Normal * (0.47f * d.R) + new Vector3(-0.30f * d.R, 0.42f * d.R, 0f), d.Normal, 0.25f * d.R, 0.15f * d.R, White);
        }
    }

    private void DrawGlass(Vector2 tail)
    {
        WetGlass glass = _weather.Glass;
        for (int i = 0; i < glass.Beads.Length; i++)
        {
            if (!glass.Changed[i]) continue;
            glass.Changed[i] = false;
            Bead b = glass.Beads[i];
            int edge = 2 * i, sky = edge + 1;
            if (!b.IsThere) { Drops.Hide(i); Marks.Hide(edge); Marks.Hide(sky); continue; }
            var at = new Vector3(_screen.X + b.X, _screen.Y + b.Y, _glass);
            // It hits the glass flat and wide, and draws together.
            float splash = Math.Clamp(1f - b.Age / WetGlass.Splash, 0f, 1f), r = b.R * (1f + 0.55f * splash * splash), tall = 1f + MathF.Min(0.7f, b.Speed * 14f);
            // Its rim is torn at first, and a drop that runs is smooth.
            float uneven = (1f + 2.2f * splash) * (b.Speed > 0f ? 0.4f : 1f);
            Drops.Dome(i, at with { Z = _glass - Before }, -Vector3.UnitZ, r, tall, 0.45f * (1f - 0.7f * splash), tail, new Vector2(b.X, b.Y) * _perMetre + new Vector2(0.5f, 0.5f), _perMetre, 2.6f, b.Turn, uneven);
            // Just as wide around the thin end of a drop that runs as around its foot.
            float rim = r * 0.055f + 0.000025f, tip = r < 0.0005f ? tall : (((2f * tall - 1f) * r + rim * 0.6f) / (r + rim) + 1f) / 2f;
            // The light comes from above, so the edge is darkest there, as it is upside down in the drop.
            Marks.Dome(edge, at + new Vector3(0f, 0.05f * r, -Edge), -Vector3.UnitZ, r < 0.0005f ? 0f : r + rim, tip, 0f, tail, Dark, Vector2.Zero, 0f, b.Turn, uneven);
            // The sky in the drop: a small spot near its top, as bright as the light around the player.
            Marks.Spot(sky, at + new Vector3(-0.30f * r, 0.42f * r, -Before - 0.46f * r), -Vector3.UnitZ, r < 0.0005f ? 0f : 0.26f * r, 0.15f * r, White);
        }
        DrawSmears(glass);
        for (int i = 0; i < glass.Streaks.Length; i++) Streaks.Band(i, glass.Streaks[i], new Vector3(_screen.X, _screen.Y, _glass - SmearBefore), _perMetre, 0.45f);
        if (!glass.MistChanged) return;
        glass.MistChanged = false;
        for (int i = 0; i < glass.Mist.Length; i++)
        {
            (float x, float y, float r) = glass.Mist[i];
            Mist.Dome(i, new Vector3(_screen.X + x, _screen.Y + y, _glass - MistBefore), -Vector3.UnitZ, r, 1f, 0.5f, Vector2.UnitY, new Vector2(x, y) * _perMetre + new Vector2(0.5f, 0.5f), _perMetre, 5f);
        }
    }

    private void DrawSmears(WetGlass glass)
    {
        if (!glass.SmearsChanged) return;
        glass.SmearsChanged = false;
        for (int i = 0; i < glass.Smears.Length; i++)
        {
            Smear s = glass.Smears[i];
            if (!s.IsThere) { Smears.Hide(i); continue; }
            // The film dries: it gets narrower and flat, until it can not be told from the glass. It never breaks up, that looks like dashes.
            float left = s.Left, wide = s.Wide * (0.35f + 0.65f * left);
            Smears.Film(i, new Vector3(_screen.X + s.X, _screen.Y + s.Y, _glass - SmearBefore), new Vector2(s.WayX, s.WayY), s.Long, wide, 0.12f * wide,
                new Vector2(s.X, s.Y) * _perMetre + new Vector2(0.5f, 0.5f), _perMetre, 0.9f, left);
        }
    }

    private void DrawCase()
    {
        WetCase wet = _weather.Case;
        for (int i = 0; i < _spots; i++)
        {
            if (!wet.Changed[i]) continue;
            wet.Changed[i] = false;
            CaseSpot spot = _weather.Relief.Spots[i];
            // Each place has drops of its own size.
            float r = 0.0022f * wet.Spots[i] * (0.55f + 0.45f * MathF.Abs(MathF.Sin(i * 1.7f)));
            Beads.Dome(i, spot.At, spot.Normal, r, 1f, 0.5f, Vector2.UnitY, spot.Place, Vector2.Zero, 0f, i * 0.618f % 1f, 1f);
            Marks.Spot(2 * _weather.Glass.Beads.Length + i, spot.At + spot.Normal * (0.47f * r) + new Vector3(-0.30f * r, 0.42f * r, 0f), spot.Normal, r < 0.0004f ? 0f : 0.24f * r, 0.14f * r, White);
        }
    }

    private void DrawSnow()
    {
        SnowCover snow = _weather.Snow;
        for (int i = 0; i < snow.Flakes.Length; i++)
        {
            if (!snow.FlakeChanged[i]) continue;
            snow.FlakeChanged[i] = false;
            Flake f = snow.Flakes[i];
            // On top of what already lies there.
            float under = f.IsThere ? MathF.Max(0f, snow.Depth(f.Point) - SnowCover.Shows) * 0.0009f : 0f;
            Flakes.Flake(i, f.At + f.Normal * (under + 0.00012f), f.Normal, f.Shown, f.Turn);
        }
        if (!snow.Moved) return;
        snow.Moved = false;
        for (int i = 0; i < snow.Clumps.Length; i++)
        {
            Clump c = snow.Clumps[i];
            int first = snow.Flakes.Length + 3 * i, point = c.IsThere ? _weather.Relief.Nearest(c.X, c.Y) : -1;
            float z = point >= 0 && c.Drops <= 0f ? _weather.Relief.At[point].Z : -0.012f, r = c.R;
            // Three lumps that hold together: a big one and two at its sides.
            Flakes.Flake(first, new Vector3(c.X, c.Y, z), -Vector3.UnitZ, r, c.Turn, 0.6f);
            Flakes.Flake(first + 1, new Vector3(c.X - 0.75f * r, c.Y + (0.9f * c.Turn - 0.3f) * r, z), -Vector3.UnitZ, 0.62f * r, c.Turn * 0.7f, 0.65f);
            Flakes.Flake(first + 2, new Vector3(c.X + 0.70f * r, c.Y + (0.5f - 0.9f * c.Turn) * r, z), -Vector3.UnitZ, 0.55f * r, c.Turn * 0.4f, 0.65f);
        }
    }
}
