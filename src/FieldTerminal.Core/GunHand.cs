using System;

namespace FieldTerminal.Core;

/// <summary>
/// The left hand while a weapon comes back after the PDA. The game's own movement lifts the weapon with the right hand, and the left one only comes to it
/// later. So until it is there by itself the hand is held at its place on the weapon, and both come up together.
/// </summary>
public sealed class GunHand
{
    /// <summary>So close, in metres, and for so long the game's own hand has to be there. A weapon that was only just made may stand in any pose for a moment.</summary>
    private const float Near = 0.02f, Stays = 0.12f;
    private const float On = 0.10f, Off = 0.25f, Longest = 3f, WaitsFor = 6f;

    private float _near, _waited;
    private bool _lets;

    public bool IsOn { get; private set; }
    /// <summary>0: where the game has the hand. 1: on the weapon.</summary>
    public float Weight { get; private set; }
    /// <summary>Since the weapon is there.</summary>
    public float Seconds { get; private set; }
    /// <summary>For the log: how far the game's own hand was from it at most, and whether it came by itself.</summary>
    public float Furthest { get; private set; }
    public bool Came { get; private set; }

    public void Begin()
    {
        Reset();
        IsOn = true;
    }

    public void Reset() => (_near, _waited, _lets, IsOn, Weight, Seconds, Furthest, Came) = (0f, 0f, false, false, 0f, 0f, 0f, false);

    /// <param name="away">How far the game's own hand is from its place on the weapon. Null: there is no such weapon in the hands yet.</param>
    public void Step(float? away, float dt)
    {
        if (!IsOn) return;
        if (away is not { } far)
        {
            _waited += dt;
            Weight = 0f;
            if (_waited >= WaitsFor || Seconds > 0f) IsOn = false; // it was taken away again
            return;
        }
        Seconds += dt;
        Furthest = Math.Max(Furthest, far);
        _near = far <= Near ? _near + dt : 0f;
        if (!_lets) { Came = _near >= Stays; _lets = Came || Seconds >= Longest; }
        Weight = Math.Clamp(Weight + (_lets ? -dt / Off : dt / On), 0f, 1f);
        if (_lets && Weight <= 0f) IsOn = false;
    }
}
