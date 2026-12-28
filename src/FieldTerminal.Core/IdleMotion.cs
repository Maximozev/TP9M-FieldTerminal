using System;

namespace FieldTerminal.Core;

/// <summary>What idle hands do now and then, besides shifting a little.</summary>
public enum IdleMoment
{
    /// <summary>The left thumb taps the case two or three times.</summary>
    Tap,
    /// <summary>The right thumb strolls over the pad without pressing it.</summary>
    Stroll,
    /// <summary>The PDA is turned to the light and back.</summary>
    Tilt,
    /// <summary>It is brought closer to the eyes for a moment.</summary>
    Closer,
    /// <summary>The arms get tired, sink, and lift it back.</summary>
    Sink,
    /// <summary>The right hand lets go, drops out of view to rest, and takes hold again.</summary>
    LetGo,
}

/// <summary>
/// What hands do while their owner reads: every few seconds the PDA sinks or tilts a touch to rest differently, now and
/// then one hand loosens its fingers and takes hold again, and every quarter of a minute or so there is something larger, see IdleMoment. Small enough to go on reading. By JoelHauser.
/// </summary>
public sealed class IdleMotion(int seed = 0)
{
    private const float Fades = 0.4f, FirstAfter = 7f;

    private readonly Random _random = seed == 0 ? new() : new(seed);
    private Pose _from, _to;
    private float _at, _takes = 1f, _rests = 2.5f, _left = 9f, _right = 9f;
    private float _time, _length, _next = FirstAfter, _whole = 1f, _side = 1f; // of the moment. _whole 1: nothing has interrupted it
    private readonly IdleMoment[] _open = new IdleMoment[6];
    private int _taps, _seen; // those that have been, one bit each
    private readonly (float X, float Y)[] _places = new (float X, float Y)[3];
    private bool _lastLeft;
    private IdleMoment? _last;

    /// <summary>To be added to the way it is held.</summary>
    public Pose Now { get; private set; }
    /// <summary>0 to 1: how far the fingers of a hand are loosened.</summary>
    public float LeftLoose => Loose(_left);
    public float RightLoose => Loose(_right);

    public IdleMoment? Moment { get; private set; }
    /// <summary>0 to 1: how far the left thumb is off the case, to tap it.</summary>
    public float Tapping { get; private set; }
    /// <summary>Where the right thumb wants to be on the pad, see PadThumb. Null: on its rest.</summary>
    public (float X, float Y)? Strolls => Moment != IdleMoment.Stroll || _whole < 1f ? null : _places[Math.Min(2, (int)(_time / _length * 3f))];
    /// <summary>The right hand is on its way out of view, or rests there.</summary>
    public bool FreesRight => Moment == IdleMoment.LetGo && _whole >= 1f && _time < 1.75f;

    /// <param name="calm">The player does something with it: it goes back to the middle and stays there.</param>
    /// <param name="busy">The player uses it a little. The small shifts go on, but none of the moments.</param>
    /// <param name="both">Both hands hold it.</param>
    /// <param name="near">It is close to the eyes already.</param>
    public void Update(float seconds, bool calm, bool busy = false, bool both = true, bool near = false)
    {
        _at += seconds;
        (_left, _right) = (_left + seconds, _right + seconds);
        UpdateMoment(seconds, calm || busy, both, near);
        if (calm && !_to.Equals(default)) Go(default, 0.9f);
        else if (!calm && Moment == null && _at >= _takes + _rests)
        {
            Go(new Pose(Any(0.0070f), Any(0.0045f) - 0.0015f, Any(0.0050f), Any(1.6f), Any(2.4f), Any(2.6f), 0f, 0f, 0f, 0f), 1.1f + 0.8f * _random.NextSingle());
            if (_random.NextSingle() < 0.5f) { if (_lastLeft = !_lastLeft) _left = -0.15f; else _right = -0.15f; }
        }
        Now = Pose.Add(Pose.Lerp(_from, _to, Smooth(_at / _takes)), Moves(), Smooth(_whole));
        // Taking hold again presses it down for a moment.
        Now = Now with { Y = Now.Y - 0.0016f * (LeftLoose + RightLoose), Roll = Now.Roll + 0.7f * (LeftLoose - RightLoose) };
    }

    public void Reset()
    {
        (_from, _to, Now, _at, _takes, _rests, _left, _right) = (default, default, default, 0f, 1f, 2.5f, 9f, 9f);
        (Moment, Tapping, _whole, _next) = (null, 0f, 1f, FirstAfter);
    }

    /// <summary>Begins one now. Usually they come by themselves.</summary>
    public void Start(IdleMoment moment)
    {
        _seen |= 1 << (int)moment;
        (Moment, _last, _time, _whole, _side, _taps) = (moment, moment, 0f, 1f, _random.Next(2) == 0 ? 1f : -1f, _random.Next(2, 4));
        _length = moment switch { IdleMoment.Tap => 0.3f + 0.24f * _taps, IdleMoment.Stroll => 2.1f + 0.9f * _random.NextSingle(), IdleMoment.Tilt => 3.1f, IdleMoment.Closer => 4.3f, IdleMoment.Sink => 2.7f, _ => 3.1f };
        for (int i = 0; i < _places.Length; i++)
        {
            float angle = MathF.PI * (0.4f + 0.7f * i + 0.5f * _random.NextSingle()) * _side, far = 0.35f + 0.35f * _random.NextSingle();
            _places[i] = (far * MathF.Cos(angle), far * MathF.Sin(angle));
        }
    }

    private void UpdateMoment(float seconds, bool stops, bool both, bool near)
    {
        if (Moment is { } now)
        {
            _time += seconds;
            // What needs the other hand ends when that has gone.
            if (stops || !both && now is IdleMoment.Stroll or IdleMoment.Closer or IdleMoment.LetGo || _whole < 1f) _whole = Math.Max(0f, _whole - seconds / Fades);
            Tapping = now != IdleMoment.Tap ? 0f : Smooth(_whole) * Taps();
            if (_time < _length && _whole > 0f) return;
            (Moment, Tapping, _whole, _next) = (null, 0f, 1f, 7f + 11f * _random.NextSingle());
            return;
        }
        // After a pause of the player it takes a while again.
        _next = stops ? Math.Max(_next, 4f) : _next - seconds;
        if (_next > 0f || _at < _takes) return;
        // Each comes once before any of them comes again.
        int count = Open(both, near);
        if (count == 0) { _seen = 0; count = Open(both, near); }
        if (count > 0) Start(_open[_random.Next(count)]);
    }

    private int Open(bool both, bool near)
    {
        int count = 0;
        for (IdleMoment m = 0; m <= IdleMoment.LetGo; m++)
            if (m != _last && (_seen >> (int)m & 1) == 0 && (both || m is IdleMoment.Tap or IdleMoment.Tilt or IdleMoment.Sink) && !(near && m == IdleMoment.Closer)) _open[count++] = m;
        return count;
    }

    private float Taps()
    {
        float t = (_time - 0.15f) / 0.24f;
        if (t <= 0f || t >= _taps) return 0f;
        float u = t - MathF.Floor(t);
        // Up slowly, down quickly, and each a little lower than the one before.
        u = u < 0.62f ? Smooth(u / 0.62f) : 1f - Smooth((u - 0.62f) / 0.38f);
        return u * (1f - 0.18f * MathF.Floor(t));
    }

    private Pose Moves()
    {
        Pose Of(float x, float y, float z, float pitch, float yaw, float roll) => new(x, y, z, pitch, yaw, roll, 0f, 0f, 0f, 0f);
        switch (Moment)
        {
            case IdleMoment.Tap: return Of(0f, 0f, 0f, 0f, 0f, 0.25f * Tapping);
            case IdleMoment.Tilt:
                float there = Hump(1.0f, 0.4f, 1.1f, 0f), further = Hump(0.8f, 0f, 0.9f, 0.9f);
                return Of(0.003f * _side * there, 0.002f * there, 0f, 2.6f * there + 1.2f * further, _side * (5.2f * there + 1.6f * further), _side * -1.6f * there);
            case IdleMoment.Closer: { float by = Hump(1.1f, 1.8f, 1.2f, 0f); return Of(0f, 0.004f * by, -0.024f * by, -1.4f * by, 0f, 0f); }
            case IdleMoment.Sink: { float by = Hump(1.2f, 0.2f, 1.1f, 0f); return Of(0f, -0.013f * by, 0.003f * by, 1.8f * by, 0f, 0f); }
            // One hand alone holds it, and its other side sinks a little.
            case IdleMoment.LetGo: { float by = Hump(0.8f, 1.1f, 0.9f, 0.1f); return Of(-0.003f * by, -0.005f * by, 0f, 0.8f * by, 0f, -1.6f * by); }
            default: return default;
        }
    }

    /// <summary>From 0 to 1, stays there, and goes back, in so many seconds each.</summary>
    private float Hump(float up, float stays, float down, float after) => Smooth((_time - after) / up) * (1f - Smooth((_time - after - up - stays) / down));

    private void Go(Pose to, float takes) =>
        (_from, _to, _at, _takes, _rests) = (Pose.Lerp(_from, _to, Smooth(_at / _takes)), to, 0f, takes, 2.5f + 4.5f * _random.NextSingle());

    private float Any(float most) => (2f * _random.NextSingle() - 1f) * most;

    /// <summary>Neither speed nor push jumps at its ends.</summary>
    private static float Smooth(float t) => (t = Math.Clamp(t, 0f, 1f)) * t * t * (10f + t * (-15f + 6f * t));

    private static float Loose(float t) => t is <= 0f or >= 0.9f ? 0f : 0.5f - 0.5f * MathF.Cos(t / 0.9f * 2f * MathF.PI);
}
