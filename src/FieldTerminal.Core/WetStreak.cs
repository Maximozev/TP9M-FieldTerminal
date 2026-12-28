using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>
/// The wet way that one running drop leaves behind: a single band from the drop up to where it is dry again. It is as wide as the drop's foot at first, gets thinner the
/// older it is, and draws together into a row of small swellings before it is gone.
/// </summary>
public sealed class WetStreak
{
    public const int Most = 48;
    private const float Step = 0.0011f; // from one point to the next, in metres

    private readonly (float X, float Y, float Wide, float Age, float Way)[] _points = new (float, float, float, float, float)[Most];
    private int _count;
    private float _lasts = 1f, _turn;

    /// <summary>The drop that draws it, or -1: it only fades.</summary>
    public int Drop { get; private set; } = -1;
    public bool IsThere => _count > 1;
    public int Count => _count;

    public void Start(int drop, float x, float y, float wide, float lasts, float turn)
    {
        (Drop, _lasts, _turn, _count) = (drop, lasts, turn, 2);
        _points[0] = _points[1] = (x, y, wide, 0f, 0f);
    }

    public void LetGo() => Drop = -1;

    /// <summary>The drop is here now. The last point goes with it, so the band never ends short of it.</summary>
    public void Follow(float x, float y, float wide)
    {
        if (_count < 2) return;
        var before = _points[_count - 2];
        float far = MathF.Sqrt((x - before.X) * (x - before.X) + (y - before.Y) * (y - before.Y));
        _points[_count - 1] = (x, y, wide, 0f, before.Way + far);
        if (far < Step) return;
        if (_count == Most) { Array.Copy(_points, 1, _points, 0, Most - 1); _count--; }
        _points[_count] = _points[_count - 1];
        _count++;
    }

    /// <returns>Some of it can still be seen.</returns>
    public bool Fade(float seconds)
    {
        if (_count == 0) return false;
        int dry = 0;
        for (int i = 0; i < _count; i++)
        {
            _points[i].Age += seconds;
            if (dry == i && _points[i].Age >= _lasts) dry++;
        }
        // The first dry one stays: the band runs out to nothing there.
        if (dry > 1) { Array.Copy(_points, dry - 1, _points, 0, _count - dry + 1); _count -= dry - 1; }
        if (_count < 2) Clear();
        return _count > 0;
    }

    /// <summary>What a glove has passed is dry.</summary>
    public void Wipe(in Glove glove)
    {
        for (int i = 0; i < _count; i++) if (glove.HasPassed(_points[i].X, _points[i].Y)) _points[i].Age = _lasts;
    }

    public void Clear() => (_count, Drop) = (0, -1);

    /// <summary>One point of the band: where it is and half its width there.</summary>
    public (Vector2 At, float Wide) this[int i]
    {
        get
        {
            var p = _points[i];
            float old = Math.Clamp(p.Age / _lasts, 0f, 1f), left = 1f - old * old * (3f - 2f * old);
            // Water draws together: the thinner it is, the more it gathers in some places and leaves others.
            float gathers = 1f - 0.75f * old * (0.5f + 0.5f * MathF.Sin(p.Way * 1500f + 9f * _turn + 1.7f * MathF.Sin(p.Way * 610f + 5f * _turn)));
            // When it is longer than there are points, it still ends in a tip.
            float tip = Math.Min(1f, i / 5f);
            return (new Vector2(p.X, p.Y), p.Wide * MathF.Sqrt(left) * gathers * tip * (2f - tip));
        }
    }
}

/// <summary>The bands as one mesh: five points across, so that the light runs over them as over a round thread of water.</summary>
public sealed class StreakShapes : Shapes
{
    private const int Across = 5;
    private static readonly float[] Aside = [-1f, -0.62f, 0f, 0.62f, 1f], Rise = [0f, 0.72f, 1f, 0.72f, 0f], Lean = [1.1f, 0.62f, 0f, 0.62f, 1.1f];
    private readonly bool[] _shown;
    private readonly (Vector2 At, float Wide)[] _line = new (Vector2, float)[WetStreak.Most]; // each point is asked for by its neighbours too

    public StreakShapes(int most) : base(most * WetStreak.Most * Across) => _shown = new bool[most];

    public override int[] Corners()
    {
        var corners = new int[_shown.Length * (WetStreak.Most - 1) * (Across - 1) * 6];
        for (int s = 0, i = 0; s < _shown.Length; s++)
        for (int k = 0; k < WetStreak.Most - 1; k++)
        for (int c = 0; c < Across - 1; c++)
        {
            int a = (s * WetStreak.Most + k) * Across + c, b = a + 1, up = a + Across, both = up + 1;
            (corners[i++], corners[i++], corners[i++]) = (a, b, up);
            (corners[i++], corners[i++], corners[i++]) = (b, both, up);
        }
        return corners;
    }

    /// <param name="middle">The middle of the glass on the device, a little in front of it.</param>
    /// <param name="lens">How far it moves the page behind it out of its place.</param>
    public void Band(int shape, WetStreak streak, Vector3 middle, Vector2 perMetre, float lens)
    {
        bool shown = streak.IsThere;
        if (!shown && !_shown[shape]) return;
        Changed = true;
        if (shown != _shown[shape]) { _shown[shape] = shown; Count += shown ? 1 : -1; }
        int first = shape * WetStreak.Most * Across;
        if (!shown) { Array.Clear(At, first, WetStreak.Most * Across); return; }
        int last = streak.Count - 1;
        // The end has only just been set down on the point before it: nothing lies between them that could have a direction.
        for (int k = 0; k <= last; k++) _line[k] = streak[k];
        if (Vector2.DistanceSquared(_line[last].At, _line[last - 1].At) < 4e-8f) last--;
        for (int k = 0; k < WetStreak.Most; k++)
        {
            if (k > last)
            {
                // Those that are left over lie on the end, where they are nothing.
                int row = first + k * Across;
                Array.Copy(At, row - Across, At, row, Across);
                Array.Copy(Normals, row - Across, Normals, row, Across);
                Array.Copy(Places, row - Across, Places, row, Across);
                continue;
            }
            (Vector2 at, float wide) = _line[k];
            // From a little before to a little after, so that a bend is round.
            Vector2 way = _line[Math.Min(k + 2, last)].At - _line[Math.Max(Math.Min(k, last - 1) - 2, 0)].At;
            float far = way.Length();
            way = far > 1e-6f ? way / far : -Vector2.UnitY;
            var aside = new Vector2(-way.Y, way.X);
            for (int c = 0; c < Across; c++)
            {
                Vector2 off = aside * (Aside[c] * wide);
                int i = first + k * Across + c;
                // Almost flat: it stays under the dark edge of the drop that draws it. Its normals make it look round.
                At[i] = middle + new Vector3(at + off, -MathF.Min(0.42f * wide, 0.00003f) * Rise[c]);
                Normals[i] = Vector3.Normalize(new Vector3(aside * (MathF.Sign(Aside[c]) * Lean[c]), -1f));
                // Hardly in the middle, more towards its edges: letters under it bend and do not turn into blocks.
                Places[i] = (at + off * (1f - lens * Aside[c] * Aside[c])) * perMetre + new Vector2(0.5f, 0.5f);
            }
        }
    }
}
