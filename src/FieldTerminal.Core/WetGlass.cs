using System;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>What falls on the PDA right now, in the PDA's own directions: x to the right, y up, z away from the player who looks at it.</summary>
/// <param name="Falls">0 nothing, 1 as hard as it gets; up to 2 when the player wants more of it.</param>
/// <param name="Snow">Flakes instead of drops.</param>
/// <param name="DownX">Which way things run on it: 0, -1 is straight down, 0, 0 is a PDA that lies flat. Longer than 1 while it is shaken.</param>
/// <param name="DownZ">Above 0: the glass looks up. Below: it looks down, and nothing falls on it.</param>
/// <param name="Way">Where rain and snow fly to, with the wind, of length 1.</param>
public readonly record struct Weather(float Falls, bool Snow, float DownX, float DownY, float DownZ = 0f, System.Numerics.Vector3 Way = default)
{
    public float Slope => MathF.Min(1.6f, MathF.Sqrt(DownX * DownX + DownY * DownY));

    /// <summary>How much of it a surface catches. One that looks up to the sky gets all, an upright one less, and one that is turned away nothing at all.</summary>
    public float Caught(in System.Numerics.Vector3 normal) => Way == default ? 1f : Math.Clamp(0.45f - 1.1f * System.Numerics.Vector3.Dot(normal, Way), 0f, 1f);
}

/// <summary>A drop on the glass, in metres from its middle.</summary>
/// <param name="Speed">How fast it runs down, in metres a second.</param>
/// <param name="Turn">A random number from 0 to 1 of its own.</param>
public record struct Bead(float X, float Y, float R, float Speed, float Turn, float Age)
{
    public readonly bool IsThere => R > 0f;
}

/// <summary>A film of water that a glove has left behind, in metres from the middle of the glass.</summary>
/// <param name="WayX">Which way it lies, of length 1.</param>
/// <param name="Long">Half its length.</param>
/// <param name="Wide">Half its width when it is fresh.</param>
public record struct Smear(float X, float Y, float WayX, float WayY, float Long, float Wide, float Age, float Lasts)
{
    public readonly bool IsThere => Age < Lasts;
    /// <summary>1 when it is fresh, then less and less.</summary>
    public readonly float Left { get { float t = Math.Clamp(Age / MathF.Max(Lasts, 0.01f), 0f, 1f); return 1f - t * t * (3f - 2f * t); } }
}

/// <summary>
/// Rain on the screen. Between the drops a mist of droplets gets denser. Drops land, join, get heavy swell and run down in jerks; one that runs takes the mist along, so its
/// way stays clear, and leaves a thin trail. At the lower edge they run on over the frame, see Runoff. A hard rain has bigger drops, a tilt or a jolt changes where
/// they run. Under a roof all of it dries. What melts of the snow becomes water here too.
/// </summary>
public sealed class WetGlass
{
    private const float Heavy = 0.0019f, Most = 0.0036f, Trail = 0.00055f, Step = 1f / 30f, Near = 0.014f, Swells = 0.000016f, MistCell = 0.0039f;
    /// <summary>So long a drop is flat and wide after it has hit the glass, in seconds.</summary>
    public const float Splash = 0.16f;
    /// <summary>The largest droplet of the mist, in metres.</summary>
    public const float Droplet = 0.00048f;
    // So much of the glass under water counts as unreadable.
    private const float Full = 0.145f;

    private readonly float _halfWide, _halfHigh;
    private readonly Random _random;
    private readonly float[] _left; // how far each has run since it last left a trace
    private readonly float[] _most; // how big each droplet gets
    private readonly int _across, _up;
    private float _falling, _time, _misting;

    private struct Lane { public float X, Y, Aside, Lets; public bool IsOn; }
    private const int Lanes = 34;
    private const float Holds = 1.5f; // so long after the glove nothing new shows on the glass, in seconds
    private readonly Lane[] _lanes = new Lane[Lanes];
    private readonly Random _smearing; // its own, so that a wipe changes nothing about the rain
    private readonly bool[] _swept; // on their way out
    private Glove _glove;
    private bool _wiping;
    private float _sinceGlove, _held, _load, _goesX, _goesY;
    private int _nextSmear;

    public WetGlass(int most, float halfWide, float halfHigh, int seed = 0)
    {
        (_halfWide, _halfHigh, _random, _smearing) = (halfWide, halfHigh, seed == 0 ? new() : new(seed), seed == 0 ? new() : new(seed + 77));
        (Beads, Changed, _left, _swept) = (new Bead[most], new bool[most], new float[most], new bool[most]);
        for (int k = 0; k < Streaks.Length; k++) Streaks[k] = new WetStreak();
        for (int k = 0; k < Lanes; k++) (_lanes[k].Aside, _lanes[k].Lets) = (_smearing.NextSingle(), _smearing.NextSingle());
        (_across, _up) = ((int)(2f * halfWide / MistCell), (int)(2f * halfHigh / MistCell));
        (Mist, _most) = (new (float, float, float)[_across * _up], new float[_across * _up]);
        for (int i = 0; i < Mist.Length; i++)
        {
            Mist[i] = ((i % _across + 0.08f + 0.84f * _random.NextSingle()) / _across * 2f * halfWide - halfWide, (i / _across + 0.08f + 0.84f * _random.NextSingle()) / _up * 2f * halfHigh - halfHigh, 0f);
            _most[i] = Droplet * (0.45f + 0.55f * _random.NextSingle());
        }
    }

    public Bead[] Beads { get; }
    /// <summary>Those that look different since the last time this was cleared.</summary>
    public bool[] Changed { get; }
    /// <summary>Droplets that stay where they are: place and radius.</summary>
    public (float X, float Y, float R)[] Mist { get; }
    /// <summary>The mist looks different since this was last set to false.</summary>
    public bool MistChanged { get; set; }
    /// <summary>What has run over the edge of the glass, for the case to take.</summary>
    public sealed class Left
    {
        public Bead[] Drops { get; } = new Bead[12];
        public int Count { get; set; }
    }
    public Left Over { get; } = new();
    /// <summary>What a glove has just left behind.</summary>
    public Smear[] Smears { get; } = new Smear[760];
    /// <summary>The wet ways behind running drops.</summary>
    public WetStreak[] Streaks { get; } = new WetStreak[16];
    /// <summary>They look different since this was last set to false.</summary>
    public bool SmearsChanged { get; set; }
    /// <summary>It is being wiped, or was until a moment ago: nothing new comes onto it.</summary>
    public bool IsHeld => _held > 0f;
    /// <summary>0 to 1: how much of the screen is hard to read.</summary>
    public float Cover { get; private set; }
    public bool IsDry { get; private set; } = true;

    /// <param name="weather">With what the glass catches of it as Falls.</param>
    public void Update(in Weather weather, float seconds)
    {
        bool rains = weather.Falls > 0f && !weather.Snow;
        if (IsDry && !rains && !_wiping && _held <= 0f) return;
        // The same at every frame rate, and never a long catching up.
        _time = Math.Min(_time + seconds, 3f * Step);
        for (; _time >= Step; _time -= Step) Tick(weather, rains);
    }

    private void Tick(in Weather weather, bool rains)
    {
        Follow();
        rains &= !IsHeld;
        if (rains)
        {
            _falling += weather.Falls * 20f * Step;
            for (; _falling >= 1f; _falling--) Land(weather);
        }
        float slope = weather.Slope, dries = (rains ? 0.000004f : weather.Falls > 0f ? 0.000010f : 0.000022f) * Step, area = Dampen(rains ? weather.Falls : 0f, dries);
        bool any = area > 0f | FadeSmears() | FadeStreaks();
        for (int i = 0; i < Beads.Length; i++)
        {
            ref Bead b = ref Beads[i];
            if (!b.IsThere) continue;
            any = true;
            b.Age += Step;
            if (b.Age < Splash + 2f * Step) Changed[i] = true;
            float was = b.R;
            // One that sits there swells in the rain, until it is too heavy.
            b.R += rains && b.Speed <= 0f && b.R > Trail * 1.4f && b.R < Most ? Swells * weather.Falls * (0.5f + b.Turn) * Step : -dries;
            if (b.R < 0.00028f) { Remove(i); continue; }
            if ((int)(was * 60000f) != (int)(b.R * 60000f)) Changed[i] = true;
            Run(i, weather, slope);
            area += b.R * b.R;
        }
        IsDry = !any;
        Cover = Math.Clamp(area * MathF.PI / (4f * _halfWide * _halfHigh) / Full, 0f, 1f);
    }

    /// <summary>The mist: a few droplets at a time get bigger, or all of them smaller.</summary>
    /// <returns>The squares of their radii.</returns>
    private float Dampen(float falls, float dries)
    {
        _misting += falls * 0.15f * Mist.Length * Step;
        for (; _misting >= 1f; _misting--)
        {
            int i = _random.Next(Mist.Length);
            if (Mist[i].R >= _most[i]) continue;
            Mist[i].R = MathF.Min(_most[i], Mist[i].R + Droplet * (0.25f + 0.3f * _random.NextSingle()));
            MistChanged = true;
        }
        float area = 0f;
        for (int i = 0; i < Mist.Length; i++)
        {
            float r = Mist[i].R;
            if (r <= 0f) continue;
            float now = r - dries * 0.8f;
            if (now < 0.00012f) now = 0f;
            if ((int)(now * 40000f) != (int)(r * 40000f)) MistChanged = true;
            Mist[i].R = now;
            area += now * now;
        }
        return area;
    }

    /// <summary>A drop goes over the mist and takes it along.</summary>
    private void Take(float x, float y, float reach)
    {
        int left = Math.Max(0, (int)((x - reach + _halfWide) / (2f * _halfWide) * _across)), right = Math.Min(_across - 1, (int)((x + reach + _halfWide) / (2f * _halfWide) * _across));
        int low = Math.Max(0, (int)((y - reach + _halfHigh) / (2f * _halfHigh) * _up)), high = Math.Min(_up - 1, (int)((y + reach + _halfHigh) / (2f * _halfHigh) * _up));
        for (int row = low; row <= high; row++)
        for (int column = left; column <= right; column++)
        {
            ref (float X, float Y, float R) m = ref Mist[row * _across + column];
            if (m.R <= 0f || (m.X - x) * (m.X - x) + (m.Y - y) * (m.Y - y) > reach * reach) continue;
            m.R = 0f;
            MistChanged = true;
        }
    }

    /// <summary>Too heavy for the glass to hold: it goes down, now faster, now slower.</summary>
    private void Run(int i, in Weather weather, float slope)
    {
        ref Bead b = ref Beads[i];
        float load = b.R * MathF.Sqrt(slope) / Heavy;
        float x = weather.DownX / MathF.Max(slope, 0.01f), y = weather.DownY / MathF.Max(slope, 0.01f);
        // One that has come this far goes over the edge too, or they would all end up in a row there.
        bool nearly = b.Speed > 0f && slope > 0.15f && (y != 0f && (_halfHigh - b.Y * MathF.Sign(y)) < Near * MathF.Abs(y) || x != 0f && (_halfWide - b.X * MathF.Sign(x)) < Near * MathF.Abs(x));
        if (!nearly && load <= (b.Speed > 0f ? 0.82f : 1f)) { if (b.Speed > 0f) Changed[i] = true; b.Speed = 0f; return; }
        float wanted = 0.020f * load * load * (0.35f + 1.3f * MathF.Pow(MathF.Sin(b.Age * (2.1f + b.Turn) + 9f * b.Turn), 2f));
        if (nearly) wanted = MathF.Max(wanted, 0.016f);
        b.Speed += (wanted - b.Speed) * 0.2f;
        float way = b.Speed * Step;
        b.X += (x + 0.18f * MathF.Sin(b.Age * 3f + 20f * b.Turn)) * way;
        b.Y += y * way;
        // At the edge of the glass nothing holds it: it goes on over the frame.
        if (MathF.Abs(b.X) > _halfWide || MathF.Abs(b.Y) > _halfHigh)
        {
            if (!_swept[i] && Over.Count < Over.Drops.Length) Over.Drops[Over.Count++] = b;
            Remove(i);
            return;
        }
        Changed[i] |= way > 0f;
        if (b.Speed <= 0f) { Join(i); return; }
        Take(b.X, b.Y, b.R * 1.15f);
        _left[i] += way;
        // Right behind it the glass is wet all along, for a moment.
        if (!_swept[i]) Draw(i);
        if (_left[i] > 0.006f + 0.010f * b.Turn)
        {
            _left[i] = 0f;
            b.R -= 0.00004f;
            Put(b.X - x * b.R * 1.6f, b.Y - y * b.R * 1.6f, Trail * (0.55f + 0.6f * _random.NextSingle()), Splash);
        }
        Join(i);
    }

    private void Land(in Weather weather)
    {
        float falls = MathF.Min(1f, weather.Falls), r = (0.75f + 0.35f * falls) * (0.0005f + 0.0015f * MathF.Pow(_random.NextSingle(), 2.2f));
        float x = (2f * _random.NextSingle() - 1f) * (_halfWide - 2f * r), y = (2f * _random.NextSingle() - 1f) * (_halfHigh - 2f * r);
        Take(x, y, r);
        if (Feed(x, y, r)) return;
        int at = Put(x, y, r);
        if (at < 0) return;
        Join(at);
        // A big one bursts: a few specks around it.
        if (r < 0.0013f) return;
        for (int k = 0; k < 3; k++)
        {
            float turn = 6.28f * _random.NextSingle(), far = r * (1.7f + 1.6f * _random.NextSingle()), sx = x + MathF.Cos(turn) * far, sy = y + MathF.Sin(turn) * far, speck = Trail * (0.7f + 0.5f * _random.NextSingle());
            if (MathF.Abs(sx) < _halfWide - speck && MathF.Abs(sy) < _halfHigh - speck) Put(sx, sy, speck);
        }
    }

    /// <summary>Every place is taken: it falls into the nearest drop, which grows.</summary>
    private bool Feed(float x, float y, float r)
    {
        int at = -1;
        float near = float.MaxValue;
        for (int i = 0; i < Beads.Length; i++)
        {
            if (!Beads[i].IsThere) return false;
            float far = (Beads[i].X - x) * (Beads[i].X - x) + (Beads[i].Y - y) * (Beads[i].Y - y);
            if (far < near) (at, near) = (i, far);
        }
        if (at < 0) return false;
        ref Bead b = ref Beads[at];
        b.R = MathF.Min(MathF.Cbrt(b.R * b.R * b.R + r * r * r), Most);
        Changed[at] = true;
        return true;
    }

    /// <summary>Water comes to a place on the glass, from a cloud or from melting snow. It takes a free place, or that of the smallest drop.</summary>
    /// <param name="age">0: it hits the glass now.</param>
    public int Put(float x, float y, float r, float age = 0f)
    {
        int at = -1;
        for (int i = 0; i < Beads.Length; i++)
        {
            if (!Beads[i].IsThere) { at = i; break; }
            if (Beads[i].Speed <= 0f && (at < 0 || Beads[i].R < Beads[at].R)) at = i;
        }
        if (at < 0) return -1;
        (Beads[at], Changed[at], _left[at], _swept[at], IsDry) = (new Bead(x, y, r, 0f, _random.NextSingle(), age), true, 0f, false, false);
        return at;
    }

    /// <summary>A drop from the case above runs onto the glass, and goes on there.</summary>
    /// <returns>It is taken. While a glove wipes the glass it is gone too.</returns>
    public bool Enter(float x, float y, float r, float speed)
    {
        if (IsHeld) return true;
        int at = Put(x, y, r, Splash + 3f * Step);
        if (at >= 0) Beads[at].Speed = speed;
        return true;
    }

    /// <summary>Water that touches water becomes one drop.</summary>
    private void Join(int i)
    {
        for (int k = 0; k < Beads.Length; k++)
        {
            if (k == i || !Beads[k].IsThere) continue;
            ref Bead a = ref Beads[i];
            Bead b = Beads[k];
            float x = a.X - b.X, y = a.Y - b.Y, touch = (a.R + b.R) * 0.9f;
            if (x * x + y * y > touch * touch) continue;
            float mine = a.R * a.R * a.R, theirs = b.R * b.R * b.R, part = a.Speed > 0f ? 0f : theirs / (mine + theirs);
            a = a with { X = a.X - x * part, Y = a.Y - y * part, R = MathF.Min(MathF.Cbrt(mine + theirs), Most), Speed = MathF.Max(a.Speed, b.Speed) };
            Changed[i] = true;
            Remove(k);
        }
    }

    /// <summary>
    /// A glove lies here. What is under it is gone, and what its edge has passed goes too, up to the frame. Behind it the water is smeared: thin films along the way of the
    /// hand, which get narrower and flat, and are gone after a moment.
    /// </summary>
    /// <param name="glove">In metres from the middle of the glass.</param>
    /// <param name="wet">0 to 1: how much there is to smear that is not water yet, such as snow.</param>
    public void Wipe(in Glove glove, float wet = 0f)
    {
        if (!_wiping) (_wiping, _load) = (true, Math.Clamp(3f * MathF.Max(Cover, wet), 0f, 1f));
        float wayX = glove.HeelX - _glove.HeelX, wayY = glove.HeelY - _glove.HeelY, way = MathF.Sqrt(wayX * wayX + wayY * wayY);
        if (way is > 0.0003f and < 0.05f) (_goesX, _goesY) = (wayX / way, wayY / way);
        (_glove, _sinceGlove, _held) = (glove, 0f, Holds);
        Sweep(glove, true);
        if (_load > 0.04f) Smear(glove);
    }

    /// <summary>Everything to the right of the glove's front edge goes: at once under the glove, where nobody sees it, and quickly beside it.</summary>
    private void Sweep(in Glove glove, bool lies)
    {
        for (int i = 0; i < Beads.Length; i++)
        {
            Bead b = Beads[i];
            if (!b.IsThere) continue;
            if (lies && glove.Covers(b.X, b.Y)) Remove(i);
            else if (glove.HasPassed(b.X, b.Y)) _swept[i] = true;
        }
        for (int i = 0; i < Mist.Length; i++)
        {
            if (Mist[i].R <= 0f || !glove.HasPassed(Mist[i].X, Mist[i].Y)) continue;
            Mist[i].R = 0f;
            MistChanged = true;
        }
        foreach (WetStreak streak in Streaks) if (streak.IsThere) streak.Wipe(glove);
    }

    /// <summary>Lays the films: each lane is a place on the hand, so they bend the way it goes.</summary>
    private void Smear(in Glove glove)
    {
        for (int k = 0; k < Lanes; k++)
        {
            float along = -0.55f + 1.75f * (k + _lanes[k].Aside) / Lanes, x = glove.HeelX + (glove.TipX - glove.HeelX) * along, y = glove.HeelY + (glove.TipY - glove.HeelY) * along;
            ref Lane lane = ref _lanes[k];
            float wayX = x - lane.X, wayY = y - lane.Y, way = MathF.Sqrt(wayX * wayX + wayY * wayY);
            if (!lane.IsOn || way > 0.05f) { (lane.X, lane.Y, lane.IsOn) = (x, y, true); continue; }
            if (way < 0.0055f) continue;
            float middleX = x - wayX / 2f, middleY = y - wayY / 2f, half = way / 2f + 0.0014f;
            (lane.X, lane.Y) = (x, y);
            // Not everywhere the same: a glove lets some through here, and none there.
            lane.Lets = Math.Clamp(lane.Lets + 0.42f * (_smearing.NextSingle() - 0.5f), 0f, 1f);
            float wide = (0.00020f + 0.00050f * lane.Lets * lane.Lets + 0.00045f * MathF.Pow(lane.Lets, 7f)) * (0.55f + 0.45f * _load);
            if (lane.Lets < 0.10f || MathF.Abs(middleX) + half > _halfWide || MathF.Abs(middleY) + wide > _halfHigh) continue;
            Lay(new Smear(middleX, middleY, wayX / way, wayY / way, half, wide, 0f, 0.62f + 0.16f * lane.Aside + 0.07f * _smearing.NextSingle()));
        }
    }

    private void Lay(in Smear film)
    {
        Smears[_nextSmear] = film;
        _nextSmear = (_nextSmear + 1) % Smears.Length;
        (SmearsChanged, IsDry) = (true, false);
    }

    /// <summary>The hand is off the glass: what it pushed goes on to the frame. Only when it got that far, and did not stop half way.</summary>
    private void Follow()
    {
        _held = MathF.Max(0f, _held - Step);
        for (int i = 0; i < Beads.Length; i++)
        {
            if (!_swept[i]) continue;
            if (!Beads[i].IsThere) { _swept[i] = false; continue; }
            Beads[i].R *= 0.68f;
            Changed[i] = true;
        }
        if (!_wiping || (_sinceGlove += Step) < 0.05f) return;
        float middle = _glove.HeelX - _glove.HeelY * (_glove.TipX - _glove.HeelX) / MathF.Max(0.01f, _glove.TipY - _glove.HeelY);
        if (middle > 0.08f * _halfWide || _sinceGlove > 0.5f)
        {
            _wiping = false;
            for (int k = 0; k < Lanes; k++) _lanes[k].IsOn = false;
            return;
        }
        // Out of the way that the hand had, in a bend and not at an angle.
        (_goesX, _goesY) = (_goesX + 0.22f * (-0.90f - _goesX), _goesY + 0.22f * (-0.45f - _goesY));
        _glove = _glove.Moved(0.62f * Step * _goesX, 0.62f * Step * _goesY);
        Sweep(_glove, false);
        if (_load > 0.04f) Smear(_glove);
    }

    /// <summary>The band behind a running drop goes on with it. The drop gets a new one when it starts to run.</summary>
    private void Draw(int drop)
    {
        ref Bead b = ref Beads[drop];
        WetStreak? own = null, free = null;
        foreach (WetStreak streak in Streaks)
        {
            if (streak.Drop == drop) own = streak;
            else if (!streak.IsThere) free ??= streak;
        }
        float wide = b.R * 0.52f;
        if (own != null) own.Follow(b.X, b.Y, wide);
        else free?.Start(drop, b.X, b.Y, wide, 1.3f + 0.7f * _smearing.NextSingle(), b.Turn);
    }

    private bool FadeStreaks()
    {
        bool any = false;
        foreach (WetStreak streak in Streaks)
        {
            // It has stopped, joined another one or is gone.
            if (streak.Drop >= 0 && Beads[streak.Drop].Speed <= 0f) streak.LetGo();
            any |= streak.Fade(Step);
        }
        return any;
    }

    /// <returns>Some can still be seen.</returns>
    private bool FadeSmears()
    {
        bool any = false;
        for (int i = 0; i < Smears.Length; i++)
        {
            if (!Smears[i].IsThere) continue;
            Smears[i].Age += Step;
            if (!Smears[i].IsThere) Smears[i] = default;
            else any = true;
            SmearsChanged = true;
        }
        return any;
    }

    public void Clear()
    {
        for (int i = 0; i < Beads.Length; i++) if (Beads[i].IsThere) Remove(i);
        for (int i = 0; i < Mist.Length; i++) Mist[i].R = 0f;
        Array.Clear(Smears, 0, Smears.Length);
        foreach (WetStreak streak in Streaks) streak.Clear();
        for (int k = 0; k < Lanes; k++) _lanes[k].IsOn = false;
        (Cover, IsDry, MistChanged, SmearsChanged, _wiping, _held, Over.Count) = (0f, true, true, true, false, 0f, 0);
    }

    private void Remove(int i) => (Beads[i], Changed[i], _swept[i]) = (default, true, false);
}

/// <summary>Drops on the case. They stay where they land, and it gets wet and shiny under them. What gets too big runs off, see Runoff, all the sooner when it is shaken.</summary>
public sealed class WetCase(int spots, int seed = 0)
{
    private readonly Random _random = seed == 0 ? new() : new(seed);
    private float _falling, _next;

    /// <summary>How big each drop is, 0 to 1.</summary>
    public float[] Spots { get; } = new float[spots];
    public bool[] Changed { get; } = new bool[spots];
    /// <summary>0 dry, 1 wet all over.</summary>
    public float Wet { get; private set; }
    public bool IsDry { get; private set; } = true;

    /// <summary>The places where a drop got too big and runs off now.</summary>
    public sealed class Off
    {
        public int[] Spots { get; } = new int[8];
        public int Count { get; set; }
    }
    public Off Heavy { get; } = new();

    /// <param name="melts">0 to 1: how much water comes from snow on it.</param>
    public void Update(in Weather weather, float seconds, float melts = 0f)
    {
        float falls = weather.Snow ? melts : weather.Falls;
        if (IsDry && falls <= 0f) return;
        Wet = Math.Clamp(Wet + seconds * (falls > 0f ? falls / 40f : -1f / 90f), 0f, 1f);
        _falling = Math.Min(_falling + falls * Spots.Length / 14f * seconds, 6f);
        for (; _falling >= 1f; _falling--)
        {
            int i = _random.Next(Spots.Length);
            Spots[i] = Spots[i] <= 0f ? 0.25f + 0.35f * _random.NextSingle() : Spots[i] + 0.12f;
            // It runs off, and leaves a little.
            if (Spots[i] > 1f) RunsOff(i);
            Changed[i] = true;
        }
        // They change slowly, so a few times a second is enough.
        if ((_next -= seconds) > 0f) return;
        const float step = 0.2f;
        _next = step;
        bool any = Wet > 0f;
        float shaken = MathF.Max(0f, weather.Slope - 1.15f);
        for (int i = 0; i < Spots.Length; i++)
        {
            float size = Spots[i];
            if (size <= 0f) continue;
            any = true;
            size -= step / (falls > 0f ? 60f : 28f);
            if (shaken > 0f && size > 0.45f && _random.NextSingle() < shaken) { RunsOff(i); size = Spots[i]; }
            // Only a change that can be seen has to be drawn.
            size = size <= 0.12f ? 0f : size;
            if ((int)(size * 24f) != (int)(Spots[i] * 24f)) Changed[i] = true;
            Spots[i] = size;
        }
        IsDry = !any;
    }

    private void RunsOff(int i)
    {
        Spots[i] = 0.2f + 0.1f * _random.NextSingle();
        if (Heavy.Count < Heavy.Spots.Length) Heavy.Spots[Heavy.Count++] = i;
    }

    /// <summary>A drop runs over these and takes them along.</summary>
    public void Take(Relief relief, System.Numerics.Vector3 at, float r)
    {
        for (int i = 0; i < Spots.Length && i < relief.Spots.Count; i++)
        {
            System.Numerics.Vector3 spot = relief.Spots[i].At;
            float x = spot.X - at.X, y = spot.Y - at.Y, reach = r + 0.0010f;
            if (Spots[i] > 0f && x * x + y * y < reach * reach) (Spots[i], Changed[i]) = (0f, true);
        }
    }

    public void Clear()
    {
        Heavy.Count = 0;
        for (int i = 0; i < Spots.Length; i++) if (Spots[i] > 0f) (Spots[i], Changed[i]) = (0f, true);
        (Wet, IsDry) = (0f, true);
    }
}
