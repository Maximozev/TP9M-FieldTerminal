using System;

namespace FieldTerminal.Core;

/// <summary>How the PDA is looked over. Plain is the one way for a device whose hands leave its back free anyway.</summary>
public enum InspectWay { Plain, Look, Snap, Edges }

/// <summary>
/// Looking the PDA over. Look: the right hand lets go and the left forearm turns over, as when looking at a watch, so its back can be
/// seen, tilts it a little while they read, and turns back. Snap: a flick of the wrist to its back, and one home. Edges: both hands stay
/// on it and tip its upper edge and its sides towards the eyes. It never spins in the air or between the fingers. The poses were fitted on the game's arm rig: no
/// elbow, forearm or wrist goes further than a real one. Everything is added to the way it is held, so it can start and end at any moment.
/// </summary>
public sealed class InspectMotion(int? seed = null)
{
    private const float Stop = 0.70f;

    // Metres from the hold, and a turn: around which way, and how many degrees. So every way between two is the straight one.
    private static readonly Pose Left = At(0.030f, -0.032f, -0.003f, -11f, 19f, 6f), Right = At(-0.020f, -0.020f, -0.002f, -7f, -19f, -3f),
        Back = At(0.008f, 0.005f, 0.036f, -100f, -82f, -11f, 1f);

    /// <param name="Pace">1 is the pace of the PDA.</param>
    /// <param name="Sooner">So many seconds earlier the hand is on its lower grip, and that much later it begins to leave it.</param>
    /// <param name="Square">With the hand on its lower grip: the back square to the eyes, and turned slowly from there to Glance.</param>
    /// <param name="Upper">This and the two sides: both hands on it.</param>
    /// <param name="WindUp">Before a flick the hands go the other way for a moment, and after it a little too far, to Past.</param>
    private sealed record Shape(float Pace, float Sooner, Pose Square, Pose Glance, Pose Upper, Pose LeftSide, Pose RightSide, Pose WindUp, Pose Past, Pose Waggle);

    private static readonly Shape
        Pda = new(1f, 0f, At(0.016f, 0.012f, 0.006f, -148f, -80f, -6f, 1f), At(0.020f, 0.006f, 0.004f, -141f, -86f, -3f, 1f),
            At(0.010f, -0.030f, -0.028f, -29f, 3f, 1f), At(0.022f, 0.005f, -0.014f, -10f, -15f, -7f), At(-0.022f, -0.026f, -0.010f, -12f, 20f, 13f),
            At(-0.010f, -0.016f, -0.010f, 5f, 0f, 5f), At(0.020f, 0.006f, 0.004f, -153f, -83f, -10f, 1f), At(0.013f, 0.010f, 0.010f, -146f, -82f, 7f, 1f)),
        // The PDA-7M2 is wider and its hands lie further round it, so the same turns would twist the forearm too far. It is heavier too.
        Rugged = new(0.95f, 0.16f, At(0.014f, 0.018f, 0.020f, -147f, -64f, -18f, 1f), At(0.018f, 0.013f, 0.019f, -140f, -68f, -20f, 1f),
            At(0.002f, -0.012f, -0.026f, -20f, -2f, 4f), At(0.010f, 0.002f, -0.008f, -6f, -16f, -5f), At(-0.010f, -0.012f, -0.006f, -5f, 21f, 7f),
            At(-0.008f, -0.012f, -0.008f, 5f, 0f, 4f), At(0.018f, 0.013f, 0.019f, -150f, -65f, -22f, 1f), At(0.012f, 0.016f, 0.022f, -145f, -65f, -9f, 1f));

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
    private static Plan[] Make(Shape to) =>
    [
        new(Plain.Duration, 1.75f, 6.20f, 2.95f, 5.40f, null, []),
        new(5.30f, 0.10f, 4.70f, 0.55f, 3.55f, (0.35f - to.Sooner, 1.15f - to.Sooner, 3.75f + to.Sooner, 4.70f), [new(0f, 1.75f, to.Square), new(1.55f, 1.85f, to.Glance), new(3.20f, 1.80f, default)]),
        new(4.62f, 0.05f, 4.05f, 0.45f, 3.10f, (0.22f - to.Sooner, 0.85f - to.Sooner, 3.35f + to.Sooner, 4.10f), [new(0f, 0.55f, to.WindUp), new(0.40f, 0.95f, to.Past), new(1.15f, 0.60f, to.Square), new(1.75f, 0.50f, to.Waggle), new(2.10f, 0.60f, to.Square), new(2.95f, 1.45f, default)]),
        new(5.82f, float.MaxValue, float.MaxValue, 0f, 0f, null, [new(0f, 1.30f, to.Upper), new(1.40f, 1.45f, to.LeftSide), new(2.75f, 1.70f, to.RightSide), new(4.35f, 1.35f, default)]),
    ];
    private static readonly Plan[] OfPda = Make(Pda), OfRugged = Make(Rugged);
    // The arm goes first and the wrist follows so much later, in seconds.
    private const float Trails = 0.10f;

    private readonly Random _random = seed is { } from ? new(from) : new();
    private Plan[] _plans = OfPda;
    private float _pace = 1f;
    private Plan _plan = OfPda[0];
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
    /// <summary>The device has a lower grip, and is looked over in one of several ways. Else it is always the plain one.</summary>
    public bool Varied { get; set; }

    /// <summary>From here on it is this device that is looked over.</summary>
    public void Use(DeviceUnit unit) => (Room, Varied, _plans, _pace) = (unit.Room, unit.LowGrip != null, unit.Kind == PdaUnit.RuggedTablet ? OfRugged : OfPda, unit.Kind == PdaUnit.RuggedTablet ? Rugged.Pace : Pda.Pace);

    /// <summary>
    /// What to add to the hold. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it.
    /// HandAngle says how far the left arm is turned over, 0 to 1.
    /// </summary>
    public Pose Now { get; private set; }
    /// <summary>0 to 1: how far it is away from the plain hold.</summary>
    public float Amount { get; private set; }
    /// <summary>0 to 1: how far the left hand is on its lower grip, see DeviceUnit.LowGrip.</summary>
    public float Low { get; private set; }

    /// <summary>1 is the usual speed. The times of a way are for that.</summary>
    public float Tempo => _tempo;

    /// <summary>Every way is as likely as the others, each time.</summary>
    public void Start()
    {
        if (IsOn) return;
        Start(Varied ? (InspectWay)_random.Next(1, _plans.Length) : InspectWay.Plain);
    }

    public void Start(InspectWay way)
    {
        if (IsOn) return;
        (Way, _plan, _time, _amount, _stopping, IsOn, _tempo) = (way, _plans[(int)way], 0f, 1f, false, true, 1f);
        if (way == InspectWay.Plain) return;
        // Nobody does it twice the same: a little quicker or slower, and each look from a little elsewhere.
        (_tempo, _phase) = (_pace * (1f + 0.08f * Any()), 50f * Any());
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
