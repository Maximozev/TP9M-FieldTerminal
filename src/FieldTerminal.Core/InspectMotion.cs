using System;

namespace FieldTerminal.Core;

/// <summary>How the PDA is looked over. Plain is the one way for a device whose hands leave its back free anyway.</summary>
public enum InspectWay { Plain, Sides, Lens, Edges }

/// <summary>
/// Looking the PDA over. Sides: a little to one side, a little to the other, then the right hand lets go and the left forearm
/// turns over, as when looking at a watch, so its back can be seen. Lens: straight to the back, and closer to the camera on it.
/// Edges: both hands stay on it and tip its upper edge and its sides towards the eyes. The poses were fitted on the game's arm rig: no
/// elbow, forearm or wrist goes further than a real one. Everything is added to the way it is held, so it can start and end at any moment.
/// </summary>
public sealed class InspectMotion(int? seed = null)
{
    private const float Stop = 0.70f;

    // Metres from the hold, and a turn: around which way, and how many degrees. So every way between two is the straight one.
    private static readonly Pose Left = At(0.030f, -0.032f, -0.003f, -11f, 19f, 6f), Right = At(-0.020f, -0.020f, -0.002f, -7f, -19f, -3f),
        Back = At(0.008f, 0.005f, 0.036f, -100f, -82f, -11f, 1f),
        // With the hand on its lower grip: the back square to the eyes, tipped so that the upper edge comes closer, and the lens before the eyes.
        Square = At(0.016f, 0.012f, 0.006f, -148f, -80f, -6f, 1f), Tipped = At(0.026f, -0.030f, 0.024f, -105f, -100f, 4f, 1f), Close = At(-0.034f, 0.052f, -0.044f, -143f, -99f, 26f, 1f),
        // Both hands on it.
        Upper = At(0.010f, -0.030f, -0.028f, -29f, 3f, 1f), LeftSide = At(0.022f, 0.005f, -0.014f, -10f, -15f, -7f), RightSide = At(-0.022f, -0.026f, -0.010f, -12f, 20f, 13f);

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
        new(6.52f, 0.05f, 5.95f, 0.95f, 4.95f, (0.40f, 1.25f, 4.95f, 6.00f), [new(0f, 1.00f, Pose.Lerp(default, Right, 0.8f)), new(0.50f, 1.85f, Tipped), new(2.25f, 1.70f, Close), new(4.55f, 1.85f, default)]),
        new(5.82f, float.MaxValue, float.MaxValue, 0f, 0f, null, [new(0f, 1.30f, Upper), new(1.40f, 1.45f, LeftSide), new(2.75f, 1.70f, RightSide), new(4.35f, 1.35f, default)]),
    ];
    // The arm goes first and the wrist follows so much later, in seconds.
    private const float Trails = 0.10f;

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

    /// <summary>In another way than the last time.</summary>
    public void Start()
    {
        if (IsOn) return;
        Start(!Varied ? InspectWay.Plain : Way == InspectWay.Plain ? (InspectWay)_random.Next(1, 4) : (InspectWay)(1 + ((int)Way - 1 + _random.Next(1, 3)) % 3));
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

    public void Reset() => (IsOn, _stopping, _time, _amount, Now, Amount, Low) = (false, false, 0f, 0f, default, 0f, 0f);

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
