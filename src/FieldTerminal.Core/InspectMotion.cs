using System;

namespace FieldTerminal.Core;

/// <summary>How the PDA is looked over. Plain is the one way for a device whose hands leave its back free anyway.</summary>
public enum InspectWay { Plain, Sides, Edges, Toss, Smack, Snap }

/// <summary>
/// Looking the PDA over. Sides: a little to one side, a little to the other, then the right hand lets go and the left forearm
/// turns over, as when looking at a watch, so its back can be seen. Edges: both hands stay on it
/// and tip its upper edge and its sides towards the eyes. Toss: both hands feel its weight, then throw it up a little and catch it. Smack: the right hand
/// claps on its side, as on old hardware. Snap: a flick of the wrist to its back, and one home. It never spins in the air or between the fingers. The poses were fitted on the game's arm rig: no
/// elbow, forearm or wrist goes further than a real one. Everything is added to the way it is held, so it can start and end at any moment.
/// </summary>
public sealed class InspectMotion(int? seed = null)
{
    private const float Stop = 0.70f;

    // Metres from the hold, and a turn: around which way, and how many degrees. So every way between two is the straight one.
    private static readonly Pose Left = At(0.030f, -0.032f, -0.003f, -11f, 19f, 6f), Right = At(-0.020f, -0.020f, -0.002f, -7f, -19f, -3f),
        Back = At(0.008f, 0.005f, 0.036f, -100f, -82f, -11f, 1f),
        // With the hand on its lower grip: the back square to the eyes, tipped so that the upper edge comes closer.
        Square = At(0.016f, 0.012f, 0.006f, -148f, -80f, -6f, 1f), Tipped = At(0.026f, -0.030f, 0.024f, -105f, -100f, 4f, 1f),
        // Both hands on it.
        Upper = At(0.010f, -0.030f, -0.028f, -29f, 3f, 1f), LeftSide = At(0.022f, 0.005f, -0.014f, -10f, -15f, -7f), RightSide = At(-0.022f, -0.026f, -0.010f, -12f, 20f, 13f),
        // Before a flick the hands go the other way for a moment, and after it a little too far.
        WindUp = At(-0.010f, -0.016f, -0.010f, 5f, 0f, 5f), Past = At(0.020f, 0.006f, 0.004f, -153f, -83f, -10f, 1f), Waggle = At(0.013f, 0.010f, 0.010f, -146f, -82f, 7f, 1f);

    /// <summary>One movement of the arms to a pose. The next one may begin before it is over: then the PDA never stops on its way.</summary>
    private readonly record struct Move(float From, float Takes, Pose To);

    /// <param name="LetsGo">The right hand is off the PDA between this and TakesHold, in seconds.</param>
    /// <param name="Lower">When the left hand goes to its lower grip: starts, is there, leaves it, is back.</param>
    private sealed record Plan(float Length, float LetsGo, float TakesHold, float TurnsOver, float TurnsBack, (float From, float There, float Leaves, float Back)? Lower, Move[] Moves);

    private static readonly PoseTimeline Plain = new(
    [
        new(0.00f, default, Ease.Linear),
        new(1.05f, Pose.Lerp(default, Left, 0.96f), Ease.Sweep),
        new(1.35f, Left, Ease.Sweep),
        new(2.45f, Pose.Lerp(default, Right, 0.96f), Ease.Sweep),
        new(2.75f, Right, Ease.Sweep),
        new(4.45f, Pose.Lerp(default, Back, 0.95f), Ease.Sweep),
        new(5.15f, Back, Ease.Sweep),
        new(6.75f, default, Ease.Sweep),
    ]);
    private static readonly Plan[] Plans =
    [
        new(Plain.Duration, 1.75f, 6.20f, 2.95f, 5.40f, null, []),
        new(8.02f, 1.60f, 7.45f, 2.95f, 6.45f, (2.05f, 2.90f, 6.55f, 7.55f), [new(0f, 1.25f, Left), new(1.05f, 1.60f, Right), new(2.40f, 2.05f, Square), new(4.70f, 1.65f, Tipped), new(6.15f, 1.75f, default)]),
        new(5.82f, float.MaxValue, float.MaxValue, 0f, 0f, null, [new(0f, 1.30f, Upper), new(1.40f, 1.45f, LeftSide), new(2.75f, 1.70f, RightSide), new(4.35f, 1.35f, default)]),
        new(5.22f, float.MaxValue, float.MaxValue, 0f, 0f, null, [new(0f, 0.95f, Pose.Lerp(default, RightSide, 0.55f)), new(0.75f, 0.70f, Pose.Lerp(default, Upper, 0.35f)), new(3.05f, 1.05f, Pose.Lerp(default, LeftSide, 0.8f)), new(4.00f, 1.10f, default)]),
        new(5.52f, float.MaxValue, float.MaxValue, 0f, 0f, null, [new(0f, 1.05f, Pose.Lerp(default, LeftSide, 0.7f)), new(0.95f, 0.75f, Pose.Lerp(default, Upper, 0.25f)), new(2.05f, 0.90f, Pose.Lerp(default, RightSide, 0.7f)), new(3.35f, 0.90f, Pose.Lerp(default, Upper, 0.6f)), new(4.30f, 1.10f, default)]),
        new(4.62f, 0.05f, 4.05f, 0.45f, 3.10f, (0.22f, 0.85f, 3.35f, 4.10f), [new(0f, 0.55f, WindUp), new(0.40f, 0.95f, Past), new(1.15f, 0.60f, Square), new(1.75f, 0.50f, Waggle), new(2.10f, 0.60f, Square), new(2.95f, 1.45f, default)]),
    ];
    // The arm goes first and the wrist follows so much later, in seconds.
    private const float Trails = 0.10f;

    /// <summary>The height of the PDA while it is thrown, at some moments: seconds, metres, and how fast and with what pull. From Up to Down nobody holds it: then it falls as things do.</summary>
    private static readonly (float At, float High, float Speed, float Pull)[] Throw =
    [
        (0f, 0f, 0f, 0f), (0.34f, -0.026f, 0f, 6f), (0.51f, 0.016f, Up1, -G), (0.51f + 2f * Up1 / G, 0.016f, -Up1, -G),
        (0.93f, -0.052f, 0f, 9f), (1.12f, 0.020f, Up2, -G), (1.12f + 2f * Up2 / G, 0.020f, -Up2, -G), (1.62f, -0.044f, 0f, 9f), (2.02f, 0.003f, 0f, 0f), (2.30f, 0f, 0f, 0f),
    ];
    private const float G = 9.81f, Up1 = 0.83f, Up2 = 1.34f, Throws = 1.10f;
    /// <summary>When the right hand hits, how long it draws out before, and how far, in seconds and metres.</summary>
    private static readonly (float At, float Draws, float Far)[] Hits = [(1.55f, 0.42f, 0.055f), (1.93f, 0.26f, 0.045f), (3.22f, 0.55f, 0.080f)];
    private const float Strikes = 0.11f;

    private readonly Random _random = seed is { } from ? new(from) : new();
    private Plan _plan = Plans[0];
    private readonly Pose[] _strays = new Pose[8];
    private float _time, _amount, _tempo, _phase;
    private bool _stopping;

    public InspectWay Way { get; private set; }
    public float Length => _plan.Length;
    public float LetsGo => _plan.LetsGo;
    public float TakesHold => _plan.TakesHold;
    /// <summary>When the forearm begins to turn over, and to turn back, in seconds.</summary>
    public float TurnsOver => _plan.TurnsOver;
    public float TurnsBack => _plan.TurnsBack;
    public bool IsOn { get; private set; }
    /// <summary>It goes on, and was not broken off.</summary>
    public bool IsRunning => IsOn && !_stopping;
    /// <summary>The left hand has the PDA alone.</summary>
    public bool FreesRight => IsRunning && _time >= LetsGo && _time < TakesHold;
    /// <summary>So much further from the eyes while the forearm turns over, in metres. A wide device needs it, or the elbow would fold too far.</summary>
    public float Room { get; set; }
    /// <summary>The device has a lower grip, and is looked over in another way each time. Else it is always the plain one.</summary>
    public bool Varied { get; set; }
    /// <summary>
    /// What to add to the hold. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it.
    /// HandAngle says how far the left arm is turned over, 0 to 1.
    /// </summary>
    public Pose Now { get; private set; }
    /// <summary>0 to 1: how far it is away from the plain hold.</summary>
    public float Amount { get; private set; }
    /// <summary>0 to 1: how far the left hand is on its lower grip, see DeviceUnit.LowGrip.</summary>
    public float Low { get; private set; }

    /// <summary>How far the PDA is above both hands while it is in the air, in metres.</summary>
    public float Air { get; private set; }
    /// <summary>How far the right hand is beside its place on the case, to clap on it, in metres.</summary>
    public float Beside { get; private set; }
    /// <summary>1 is the usual speed. The times of a way are for that.</summary>
    public float Tempo => _tempo;
    /// <summary>When it leaves the hands and lands in them again, and when the right hand hits it, in seconds.</summary>
    public static IEnumerable<(float Up, float Down)> Flights => [(Throws + Throw[2].At, Throws + Throw[3].At), (Throws + Throw[5].At, Throws + Throw[6].At)];
    public static IEnumerable<float> Claps => Hits.Select(h => h.At);

    /// <summary>In another way than the last time.</summary>
    public void Start()
    {
        if (IsOn) return;
        Start(!Varied ? InspectWay.Plain : Way == InspectWay.Plain ? (InspectWay)_random.Next(1, Plans.Length) : (InspectWay)(1 + ((int)Way - 1 + _random.Next(1, Plans.Length - 1)) % (Plans.Length - 1)));
    }

    public void Start(InspectWay way)
    {
        if (IsOn) return;
        (Way, _plan, _time, _amount, _stopping, IsOn, _tempo) = (way, Plans[(int)way], 0f, 1f, false, true, 1f);
        if (way == InspectWay.Plain) return;
        // Nobody does it twice the same: a little quicker or slower, and each look from a little elsewhere.
        (_tempo, _phase) = (1f + 0.08f * Any(), 50f * Any());
        for (int i = 0; i < _strays.Length; i++) _strays[i] = At(0.003f * Any(), 0.003f * Any(), 0.003f * Any(), 2.2f * Any(), 2.2f * Any(), 2.2f * Any());
    }

    /// <summary>Back to the hold from wherever it is, without a jerk.</summary>
    public void End() => _stopping |= IsOn;

    public void Reset() => (IsOn, _stopping, _time, _amount, Now, Amount, Low, Air, Beside) = (false, false, 0f, 0f, default, 0f, 0f, 0f, 0f);

    public void Update(float seconds)
    {
        if (!IsOn) return;
        // Broken off, it does not go any further along its way, but fades out from there.
        if (_stopping) _amount -= seconds / Stop; else _time += seconds * _tempo;
        if (_amount <= 0f || _time >= Length) { Reset(); return; }
        float s = _amount * _amount * (3f - 2f * _amount), edge = Math.Min(_time, Length - _time) / 0.6f;
        Pose at = Way == InspectWay.Plain ? Plain.Sample(_time) : Sample();
        float over = at.HandAngle;
        Pose now = Pose.Add(default, at with { Z = at.Z + Room * (4f * over * (1f - over) + 0.5f * over) }, s);
        edge = Math.Clamp(edge, 0f, 1f);
        Amount = edge * edge * (3f - 2f * edge) * s;
        Now = Way == InspectWay.Plain ? now : Pose.Add(now, Drift(), Amount);
        Air = Beside = 0f;
        if (Way == InspectWay.Toss) { (float high, float air) = Thrown(_time - Throws); (Now, Air) = (Now with { Y = Now.Y + high * s, Pitch = Now.Pitch - 40f * air * s }, air * s); }
        else if (Way == InspectWay.Smack) { (Pose jolt, float beside) = Clapped(_time); (Now, Beside) = (Pose.Add(Now, jolt, s), beside * s); }
        Low = _plan.Lower is { } low ? Sweep((_time - low.From) / (low.There - low.From)) * (1f - Sweep((_time - low.Leaves) / (low.Back - low.Leaves))) * s : 0f;
    }

    private static float Sweep(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * t * (10f + t * (-15f + 6f * t)); }

    /// <summary>All movements on top of each other, each as far as it has come.</summary>
    private Pose Sample()
    {
        Pose place = default, turn = default, from = default;
        for (int i = 0; i < _plan.Moves.Length; i++)
        {
            Move move = _plan.Moves[i];
            Pose to = i == _plan.Moves.Length - 1 ? move.To : Pose.Add(move.To, _strays[i], 1f), way = Pose.Add(to, from, -1f);
            place = Pose.Add(place, way, Swing((_time - move.From) / move.Takes));
            turn = Pose.Add(turn, way, Swing((_time - Trails - move.From) / move.Takes));
            from = to;
        }
        return turn with { X = place.X, Y = place.Y, Z = place.Z };
    }

    /// <summary>How high it is, and how far of that is above the hands. They follow a little way, sink, and are there again when it lands.</summary>
    private static (float High, float Air) Thrown(float t)
    {
        if (t <= 0f || t >= Throw[^1].At) return (0f, 0f);
        int i = 0;
        while (Throw[i + 1].At <= t) i++;
        var (a, b) = (Throw[i], Throw[i + 1]);
        float all = b.At - a.At, u = t - a.At;
        if (i is 2 or 5) { float w = u / all, up = a.Speed * u - G / 2f * u * u, most = a.Speed * a.Speed / (2f * G); return (a.High + up, 16f * w * w * (1f - w) * (1f - w) * (most * 0.75f)); }
        // One curve from rest to throw, or from the catch to rest: place, speed and pull fit at both ends, so nothing jerks.
        float d = b.High - a.High - a.Speed * all - a.Pull * all * all / 2f, v = (b.Speed - a.Speed - a.Pull * all) * all, p = (b.Pull - a.Pull) * all * all;
        float x = u / all;
        return (a.High + a.Speed * u + a.Pull * u * u / 2f + x * x * x * (10f * d - 4f * v + p / 2f + x * (-15f * d + 7f * v - p + x * (6f * d - 3f * v + p / 2f))), 0f);
    }

    /// <summary>What the hits do to the PDA, and where the right hand is. It draws out, strikes, and stays on it.</summary>
    private static (Pose Jolt, float Beside) Clapped(float t)
    {
        Pose jolt = default;
        float beside = 0f;
        foreach ((float at, float draws, float far) in Hits)
        {
            float since = t - at;
            if (since >= 0f) jolt = Pose.Add(jolt, At(-0.011f, -0.002f, 0f, 0f, 4.5f, 4f), far / 0.06f * MathF.Exp(-9f * since) * MathF.Sin(23f * since) * 1.5f);
            else if (since > -Strikes) { float u = 1f + since / Strikes; beside = far * (1f - u * u); }
            else if (since > -Strikes - draws) beside = far * Sweep(1f + (since + Strikes) / draws);
        }
        return (jolt, beside);
    }

    /// <summary>Hands that hold something up are never quite still.</summary>
    private Pose Drift()
    {
        float t = _time + _phase;
        static float Wave(float t, float slow, float quick) => 0.65f * MathF.Sin(t * slow) + 0.35f * MathF.Sin(t * quick + slow);
        return At(0.0014f * Wave(t, 1.7f, 3.9f), 0.0018f * Wave(t, 1.3f, 3.1f), 0.0014f * Wave(t, 1.1f, 2.7f), 1.0f * Wave(t, 1.5f, 3.7f), 1.1f * Wave(t, 1.2f, 3.3f), 0.8f * Wave(t, 1.9f, 4.3f));
    }

    private float Any() => (float)_random.NextDouble() * 2f - 1f;
    /// <summary>A sweep that is quick to begin and settles for longer.</summary>
    private static float Swing(float t) { t = Math.Clamp(t, 0f, 1f); return Sweep(t + 0.25f * t * (1f - t)); }
    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll, float over = 0f) => new(x, y, z, pitch, yaw, roll, over, 0f, 0f, 0f);
}
