using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>A drop on its way down the case or through the air, in metres from the middle of the device.</summary>
/// <param name="Tall">Longer than wide: while it runs, while it hangs at the lower rim, and while it falls.</param>
/// <param name="Turn">A random number from 0 to 1 of its own.</param>
public record struct Runner(Vector3 At, Vector3 Normal, Vector2 Place, float R, float Speed, float Tall, float Turn, float Age, float Hangs, Vector3 Falls, RunnerIs Is)
{
    public readonly bool IsThere => Is != RunnerIs.Gone;
}

public enum RunnerIs : byte { Gone, Running, Hanging, Falling }

/// <summary>
/// Water that has left the glass. It runs on over the case to its lower rim, hangs there for a moment, gets long and falls off. Big drops on the case go the same way, and
/// one that comes to the glass from above runs on over it.
/// </summary>
public sealed class Runoff(Relief relief, WetGlass glass, WetCase wet, int seed = 0)
{
    public const int Most = 20;
    private const float Least = 0.0006f, Biggest = 0.0030f, Slow = 0.016f, Flat = 0.15f, InAir = 0.45f;

    private readonly Random _random = seed == 0 ? new() : new(seed + 31);

    public Runner[] Runners { get; } = new Runner[Most];
    /// <summary>They look different since this was last set to false.</summary>
    public bool Changed { get; set; }
    public bool IsClear { get; private set; } = true;

    /// <summary>Every frame and not in steps, as a falling drop is quick.</summary>
    public void Update(in Weather weather, float seconds)
    {
        Collect();
        if (IsClear) return;
        seconds = Math.Clamp(seconds, 0f, 0.1f);
        Changed = IsClear = true;
        for (int i = 0; i < Most; i++)
        {
            ref Runner r = ref Runners[i];
            if (!r.IsThere) continue;
            r.Age += seconds;
            switch (r.Is)
            {
                case RunnerIs.Running: Run(ref r, weather, seconds); break;
                case RunnerIs.Hanging: Hang(i, weather, seconds); break;
                default: Fall(ref r, weather, seconds); break;
            }
            if (r.IsThere) IsClear = false;
        }
    }

    /// <summary>What has run over the edge of the glass, and what got too big on the case.</summary>
    private void Collect()
    {
        for (int i = 0; i < glass.Over.Count; i++)
        {
            Bead b = glass.Over.Drops[i];
            Start(relief.Screen.X + b.X, relief.Screen.Y + b.Y, b.R, b.Speed, b.Turn);
        }
        glass.Over.Count = 0;
        for (int i = 0; i < wet.Heavy.Count; i++)
        {
            CaseSpot spot = relief.Spots[wet.Heavy.Spots[i]];
            Start(spot.At.X, spot.At.Y, 0.0012f + 0.0008f * _random.NextSingle(), 0f, _random.NextSingle());
        }
        wet.Heavy.Count = 0;
    }

    private void Start(float x, float y, float r, float speed, float turn)
    {
        for (int i = 0; i < Most; i++)
        {
            if (Runners[i].IsThere) continue;
            Runners[i] = new Runner(new Vector3(x, y, -float.MaxValue), -Vector3.UnitZ, default, MathF.Min(r, Biggest), speed, 1f + MathF.Min(0.7f, speed * 14f), turn, 0f, 0f, default, RunnerIs.Running);
            Lie(ref Runners[i], 1f);
            IsClear = false;
            return;
        }
    }

    private void Run(ref Runner r, in Weather weather, float seconds)
    {
        float slope = weather.Slope;
        // The device lies flat: it stays, and dries.
        if (slope < Flat) { r.Speed = 0f; Dry(ref r, seconds, 0.00006f); return; }
        float load = r.R * MathF.Sqrt(slope) / 0.0019f, wanted = MathF.Max(Slow, 0.024f * load * load) * (0.55f + 0.9f * MathF.Pow(MathF.Sin(r.Age * (2.1f + r.Turn) + 9f * r.Turn), 2f));
        r.Speed += (wanted - r.Speed) * (1f - MathF.Exp(-6f * seconds));
        float way = r.Speed * seconds, x = weather.DownX / slope, y = weather.DownY / slope;
        r.At += new Vector3((x + 0.14f * MathF.Sin(r.Age * 3f + 20f * r.Turn)) * way, y * way, 0f);
        r.Tall += (1f + MathF.Min(0.7f, r.Speed * 14f) - r.Tall) * (1f - MathF.Exp(-10f * seconds));
        Dry(ref r, seconds, 0.00005f);
        if (!r.IsThere) return;
        Ground under = Under(r.At.X, r.At.Y);
        // From above it comes to the glass, and is a drop on the page from then on. Not while a glove wipes it.
        if (under == Ground.Glass && r.Age > 0.1f && glass.Enter(r.At.X - relief.Screen.X, r.At.Y - relief.Screen.Y, r.R, r.Speed)) { r = default; return; }
        if (under == Ground.Nothing && Under(r.At.X + 2f * Relief.Cell * x, r.At.Y + 2f * Relief.Cell * y) == Ground.Nothing)
        {
            // A big one is soon too heavy, a small one holds on a little longer.
            (r.Is, r.Hangs, r.Falls) = (RunnerIs.Hanging, 0.25f + 0.65f * Math.Clamp(1.6f - r.R / 0.0016f, 0f, 1f) + 0.2f * r.Turn, new Vector3(0f, 0f, r.Tall));
            r.Age = 0f;
            return;
        }
        Lie(ref r, 1f - MathF.Exp(-60f * seconds));
        wet.Take(relief, r.At, r.R);
    }

    /// <summary>At the lower rim: it gathers, gets long, and lets go.</summary>
    private void Hang(int i, in Weather weather, float seconds)
    {
        ref Runner r = ref Runners[i];
        for (int k = 0; k < Most; k++)
        {
            Runner other = Runners[k];
            if (k == i || other.Is != RunnerIs.Hanging || Vector3.Distance(other.At, r.At) > 0.9f * (other.R + r.R)) continue;
            r.R = MathF.Min(Biggest, MathF.Cbrt(r.R * r.R * r.R + other.R * other.R * other.R));
            Runners[k] = default;
        }
        // It hangs free, so it is round to whoever looks at it, however the rim lies.
        r.Normal = Vector3.Normalize(Vector3.Lerp(r.Normal, -Vector3.UnitZ, 1f - MathF.Exp(-9f * seconds)) - 0.0001f * Vector3.UnitZ);
        // Turned over, the rim is not below it any more.
        if (weather.Slope < Flat) { Dry(ref r, seconds, 0.00006f); r.Age = 0f; return; }
        float part = Math.Clamp(r.Age / r.Hangs, 0f, 1f);
        r.Tall = r.Falls.Z + (1.75f - r.Falls.Z) * part * part;
        r.At += new Vector3(weather.DownX, weather.DownY, 0f) / weather.Slope * (0.0018f * part * seconds / r.Hangs);
        if (part >= 1f) (r.Is, r.Age, r.Falls) = (RunnerIs.Falling, 0f, new Vector3(weather.DownX, weather.DownY, 0f) / weather.Slope * 0.03f);
    }

    private static void Fall(ref Runner r, in Weather weather, float seconds)
    {
        var pull = new Vector3(weather.DownX, weather.DownY, weather.DownZ);
        float far = pull.Length();
        // Shaking pulls at the device and not at a drop in the air.
        if (far > 1f) pull /= far;
        r.Normal = Vector3.Normalize(Vector3.Lerp(r.Normal, -Vector3.UnitZ, 1f - MathF.Exp(-20f * seconds)) - 0.0001f * Vector3.UnitZ);
        r.Falls += pull * (9.81f * seconds);
        r.At += r.Falls * seconds;
        r.Tall += (1.15f - r.Tall) * (1f - MathF.Exp(-14f * seconds));
        if (r.Age > InAir) r = default;
    }

    private static void Dry(ref Runner r, float seconds, float each)
    {
        r.R -= each * seconds;
        if (r.R < Least) r = default;
    }

    private Ground Under(float x, float y) => relief.Nearest(x, y) is >= 0 and var at ? relief.Kind[at] : Ground.Nothing;

    /// <summary>Lies on whatever is under it. Where the case rises it climbs in good time, so that it never goes into it.</summary>
    private void Lie(ref Runner r, float quick)
    {
        float column = (r.At.X - relief.Left) / Relief.Cell, row = (r.At.Y - relief.Bottom) / Relief.Cell, sum = 0f, z = 0f;
        int left = (int)MathF.Floor(column), low = (int)MathF.Floor(row);
        Vector3 normal = default;
        Vector2 place = default;
        for (int k = 0; k < 4; k++)
        {
            int c = left + (k & 1), w = low + (k >> 1);
            if (c < 0 || w < 0 || c >= relief.Columns || w >= relief.Front) continue;
            int at = w * relief.Columns + c;
            float part = ((k & 1) == 0 ? 1f - (column - left) : column - left) * (k < 2 ? 1f - (row - low) : row - low);
            if (relief.Kind[at] == Ground.Nothing || part <= 0f) continue;
            (sum, z, normal, place) = (sum + part, z + part * relief.At[at].Z, normal + part * relief.Normal[at], place + part * relief.Place[at]);
        }
        if (sum < 0.001f) { if (r.At.Z < -1f) r.At = r.At with { Z = relief.Screen.Width > 0f ? relief.GlassAt : 0f }; return; }
        z /= sum;
        r.At = r.At with { Z = r.At.Z < -1f || z < r.At.Z ? z : r.At.Z + (z - r.At.Z) * quick };
        if (normal.LengthSquared() > 0.01f) r.Normal = Vector3.Normalize(Vector3.Lerp(r.Normal, Vector3.Normalize(normal), quick) - 0.0001f * Vector3.UnitZ);
        // Next to the glass a corner of the net has no colour of the case.
        if (Under(r.At.X, r.At.Y) == Ground.Case && relief.Place[relief.Nearest(r.At.X, r.At.Y)] != default) r.Place = relief.Place[relief.Nearest(r.At.X, r.At.Y)];
    }

    public void Clear()
    {
        Array.Clear(Runners, 0, Most);
        (Changed, IsClear, glass.Over.Count, wet.Heavy.Count) = (true, true, 0, 0);
    }
}
