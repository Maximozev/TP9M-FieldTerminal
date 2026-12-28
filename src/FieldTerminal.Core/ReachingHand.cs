using System;

namespace FieldTerminal.Core;

public enum Reaching { Left, Right }

/// <summary>
/// One hand leaves the PDA for an item, a door, a container, a body or a switch, takes hold and comes back, while the other
/// one keeps the PDA. With empty hands the game moves no arm at all for doors, and for items it is over in half a second,
/// so this movement is our own: always whole, and never faster than a hand.
/// </summary>
public sealed class ReachingHand
{
    public const float OutSeconds = 0.55f, HoldSeconds = 0.22f, BackSeconds = 0.75f;
    private const float Closes = 0.16f;

    private float _way, _held;
    private bool _goes;

    public Reaching Hand { get; private set; }
    public bool IsOn { get; private set; }

    /// <summary>0: on the PDA. 1: at the thing it reaches for. One movement from rest to rest each way.</summary>
    public float Free => Math.Clamp(PoseTimeline.Sweep(_way), 0f, 1f);

    /// <summary>0: the hand is open. 1: it has closed around the thing.</summary>
    public float Grasp { get; private set; }

    /// <returns>False if it is already on its way there.</returns>
    public bool Start(Reaching hand)
    {
        if (IsOn && _goes) return false;
        // On its way back it turns round, and stays the same hand.
        if (!IsOn) Hand = hand;
        (IsOn, _goes, _held) = (true, true, 0f);
        return true;
    }

    public void Step(float seconds)
    {
        if (!IsOn) return;
        if (_goes)
        {
            _way = Math.Min(1f, _way + seconds / OutSeconds);
            if (_way >= 1f) _held += seconds;
            if (_held >= HoldSeconds) _goes = false;
        }
        else
        {
            _way -= seconds / BackSeconds;
            if (_way <= 0f) Reset();
        }
        bool closes = _goes ? _way > 0.85f : _way > 0.55f;
        Grasp = Math.Clamp(Grasp + (closes ? seconds : -seconds) / Closes, 0f, 1f);
    }

    public void Reset() { (_way, _held, Grasp) = (0f, 0f, 0f); IsOn = _goes = false; }
}
