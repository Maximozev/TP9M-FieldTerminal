using System;

namespace FieldTerminal.Core;

/// <summary>
/// Looking the PDA over: a little to one side, a little to the other, then the right hand lets go and the left forearm
/// turns over, as when looking at a watch, so its back can be seen. The poses were fitted on the game's arm rig: no
/// elbow, forearm or wrist goes further than a real one. Everything is added to the way it is held, so it can start and end at any moment.
/// </summary>
public sealed class InspectMotion
{
    /// <summary>The right hand is off the PDA between these, in seconds.</summary>
    public const float LetsGo = 1.75f, TakesHold = 6.20f;
    private const float Stop = 0.70f;

    // Metres from the hold, and a turn: around which way, and how many degrees. So every way between two is the straight one.
    private static readonly Pose Left = At(0.030f, -0.032f, -0.003f, -11f, 19f, 6f), Right = At(-0.020f, -0.020f, -0.002f, -7f, -19f, -3f),
        Back = At(0.008f, 0.005f, 0.036f, -100f, -82f, -11f, 1f);
    private static readonly PoseTimeline Way = new(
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

    private float _time, _amount;
    private bool _stopping;

    public static float Length => Way.Duration;
    public bool IsOn { get; private set; }
    /// <summary>It goes on, and was not broken off.</summary>
    public bool IsRunning => IsOn && !_stopping;
    /// <summary>The left hand has the PDA alone.</summary>
    public bool FreesRight => IsRunning && _time is >= LetsGo and < TakesHold;
    /// <summary>So much further from the eyes while the forearm turns over, in metres. A wide device needs it, or the elbow would fold too far.</summary>
    public float Room { get; set; }
    /// <summary>
    /// What to add to the hold. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it.
    /// HandAngle says how far the left arm is turned over, 0 to 1.
    /// </summary>
    public Pose Now { get; private set; }
    /// <summary>0 to 1: how far it is away from the plain hold.</summary>
    public float Amount { get; private set; }

    public void Start()
    {
        if (IsOn) return;
        (_time, _amount, _stopping, IsOn) = (0f, 1f, false, true);
    }

    /// <summary>Back to the hold from wherever it is, without a jerk.</summary>
    public void End() => _stopping |= IsOn;

    public void Reset() => (IsOn, _stopping, _time, _amount, Now, Amount) = (false, false, 0f, 0f, default, 0f);

    public void Update(float seconds)
    {
        if (!IsOn) return;
        // Broken off, it does not go any further along its way, but fades out from there.
        if (_stopping) _amount -= seconds / Stop; else _time += seconds;
        if (_amount <= 0f || _time >= Length) { Reset(); return; }
        float s = _amount * _amount * (3f - 2f * _amount), edge = Math.Min(_time, Length - _time) / 0.6f;
        Pose at = Way.Sample(_time);
        float over = at.HandAngle;
        Now = Pose.Add(default, at with { Z = at.Z + Room * (4f * over * (1f - over) + 0.5f * over) }, s);
        edge = Math.Clamp(edge, 0f, 1f);
        Amount = edge * edge * (3f - 2f * edge) * s;
    }

    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll, float over = 0f) => new(x, y, z, pitch, yaw, roll, over, 0f, 0f, 0f);
}
