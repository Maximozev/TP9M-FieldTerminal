using System;

namespace FieldTerminal.Core;

/// <summary>
/// Looking the PDA over: a little to one side, a little to the other, then the right hand lets go and the left forearm turns over,
/// as when looking at a watch. It shows the back for a moment and comes back by itself. The movement is JoelHauser's InspectMotion.
/// </summary>
public sealed class LookOver
{
    private const float LetsGo = 1.75f, Over = 5.15f, Stays = 1.2f, TakesHold = 0.55f;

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
        new(Over, Back, Ease.Sweep),
    ]);

    // Coming back: from where, and how far.
    private Pose _from;
    private float _time, _return, _returns, _speed;

    public bool IsOn { get; private set; }

    /// <summary>It is on its way back.</summary>
    public bool IsEnding { get; private set; }

    /// <summary>The left hand has the PDA alone. The right one is there again when the PDA is.</summary>
    public bool FreesRight => IsOn && _time >= LetsGo && (!IsEnding || (1f - _return) * _returns / _speed > TakesHold);

    /// <summary>What to add to the hold. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it. HandAngle: 0 to 1, how far it is over.</summary>
    public Pose Now
    {
        get
        {
            if (!IsOn) return default;
            Pose look = IsEnding ? Pose.Lerp(_from, default, PoseTimeline.Sweep(Math.Clamp(_return, 0f, 1f))) : Way.Sample(_time);
            // Halfway round its long side points at the face, so there it is a little further away.
            return look with { Z = look.Z + Room(look) };
        }
    }

    public void Start() => (IsOn, IsEnding, _time, _return, _speed) = (true, false, 0f, 0f, 1f);

    /// <summary>From wherever it is, straight to the hold: it does not go through the other sides again.</summary>
    /// <param name="speed">1: as fast as it came.</param>
    public void End(float speed)
    {
        if (!IsOn) return;
        if (!IsEnding)
        {
            Pose now = Now;
            (_from, _return, _returns) = (now with { Z = now.Z - Room(now) }, 0f, 0.70f + 0.90f * now.HandAngle);
        }
        _speed = IsEnding ? Math.Max(_speed, speed) : speed;
        IsEnding = true;
    }

    public void Reset() => (IsOn, IsEnding, _time) = (false, false, 0f);

    /// <returns>What can be heard in this step.</returns>
    public ChangeCue? Step(float seconds)
    {
        if (!IsOn) return null;
        if (IsEnding)
        {
            _return += seconds * _speed / _returns;
            if (_return >= 1f) Reset();
            return null;
        }
        float before = _time;
        _time += seconds;
        if (_time < Over + Stays) return before < 2.90f && _time >= 2.90f ? ChangeCue.Turn : null;
        End(1f);
        return ChangeCue.TurnBack;
    }

    private static float Room(Pose look) => 0.10f * look.HandAngle * (1f - look.HandAngle);

    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll, float over = 0f) => new(x, y, z, pitch, yaw, roll, over, 0f, 0f, 0f);
}
