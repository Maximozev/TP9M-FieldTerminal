using System;

namespace FieldTerminal.Core;

/// <summary>
/// The PDA in the hands of another player. Whoever has this build tells it, see PdaNews. Of the others FIKA only tells that the hands are
/// empty, so it is taken from that: whoever puts everything away and carries a PDA is looking at it.
/// </summary>
public sealed class OtherHands
{
    /// <summary>The hands are also empty for a moment between two weapons.</summary>
    public const float Waits = 0.35f;
    /// <summary>How long it takes to come up, and to go down again: by then the weapon is coming.</summary>
    public const float Comes = 0.55f, Goes = 0.30f;
    /// <summary>Further away than this the game's own arms are left alone, in metres.</summary>
    public const float Far = 70f;

    /// <summary>From both hands to the left one beside the pistol, and back.</summary>
    public const float Joins = 0.45f;

    private float _empty, _up, _side, _run;

    /// <summary>What is in the hands, also while it goes down. Null: nothing of ours.</summary>
    public PdaUnit? Unit { get; private set; }

    /// <summary>0: down, 1: held up.</summary>
    public float Up => _up * _up * (3f - 2f * _up);

    /// <summary>How much of the arms is ours. They have it before it is halfway up.</summary>
    public float Weight { get { float t = Math.Min(1f, _up * 2.5f); return t * t * (3f - 2f * t); } }

    /// <summary>0: in both hands, 1: in the left one, beside the pistol.</summary>
    public float Side => _side * _side * (3f - 2f * _side);

    /// <summary>1: sprinting. With it in both hands the right one lets go and the game swings both arms, see RunSwing.</summary>
    public float Run => _run * _run * (3f - 2f * _run);
    private float Swings => Run * (1f - Side);

    /// <summary>How much of the left arm is held up by us. The rest is the game's run, and the hand stays closed around the case.</summary>
    public float LeftWeight => Weight * (1f - Swings);
    /// <summary>Beside the pistol the arm stays ours in a sprint, and only sinks.</summary>
    public float Height => Up * (1f - 0.6f * Run * Side);

    /// <summary>The right arm belongs to the pistol then.</summary>
    public float RightWeight => Weight * (1f - Side) * (1f - Run);

    /// <summary>It is drawn once the hands are around it.</summary>
    public bool IsSeen => Unit != null && Weight > 0.6f;

    /// <param name="empty">Nothing is in the hands.</param>
    /// <param name="has">The PDA this player would take out, or null.</param>
    /// <param name="told">What this player says about it. Null: nothing.</param>
    /// <param name="runs">Sprints with it.</param>
    public void Step(float seconds, bool empty, PdaUnit? has, HeldHow? told = null, bool runs = false)
    {
        _empty = empty ? _empty + seconds : 0f;
        bool now = told switch { null => _empty >= Waits, HeldHow.Both => empty, HeldHow.Beside => true, _ => false }, holds = now && has != null && (Unit == null || Unit == has);
        float side = told == HeldHow.Beside ? 1f : 0f;
        // It goes down where it is.
        if (_up <= 0f) _side = side;
        else if (holds) _side = Math.Clamp(_side + (side > _side ? seconds : -seconds) / Joins, Math.Min(side, _side), Math.Max(side, _side));
        if (holds) Unit = has;
        _up = Math.Clamp(_up + (holds ? seconds / Comes : -seconds / Goes), 0f, 1f);
        if (!holds && _up <= 0f) Unit = null;
        _run = _up <= 0f ? 0f : Math.Clamp(_run + seconds / (runs && holds ? RunSwing.Lets : -RunSwing.Brings), 0f, 1f);
    }

    /// <summary>Which PDA it is.</summary>
    /// <param name="carried">The one this player carries, or null.</param>
    /// <param name="itemNeeded">Here the PDA is an item. Else nobody carries one, and everyone has it.</param>
    /// <param name="usual">The one everyone has then.</param>
    /// <param name="armed">There is a weapon or a knife to hold. Without one the hands are empty anyway.</param>
    public static PdaUnit? Has(PdaUnit? carried, bool itemNeeded, PdaUnit usual, bool armed) => carried ?? (!itemNeeded && armed ? usual : null);

    /// <summary>
    /// Where it is held, from the middle between the shoulders: how high, how far in front, and how far it is tilted up. Measured with
    /// tools/hand_preview: held up, every joint has at least 10 degrees left with all devices, for shoulders from 30 to 38 cm and a chest turned by 20 degrees.
    /// </summary>
    /// <param name="prone">0: on the feet, 1: lying, where the chest is at the ground.</param>
    public static (float Y, float Z, float Pitch) Place(float up, float prone)
    {
        static float Mix(float a, float b, float t) => a + (b - a) * t;
        float y = Mix(-0.12f, -0.02f, prone), pitch = Mix(30f, 10f, prone);
        return (Mix(Mix(-0.26f, -0.08f, prone), y, up), Mix(0.28f, 0.30f, up), Mix(Mix(50f, 20f, prone), pitch, up));
    }

    /// <summary>
    /// The same beside the pistol, in the left hand: left of the middle, turned to the eyes and out of the pistol's way. Measured as above, for the left arm:
    /// at least 13 degrees left.
    /// </summary>
    /// <param name="side">0: in both hands, 1: beside the pistol.</param>
    public static (float X, float Y, float Z, float Pitch, float Yaw, float Roll) Place(float up, float prone, float side)
    {
        static float Mix(float a, float b, float t) => a + (b - a) * t;
        (float y, float z, float pitch) = Place(up, prone);
        float low = (1f - up) * 0.14f;
        return (-0.15f * side, Mix(y, Mix(-0.14f, -0.06f, prone) - low, side), Mix(z, 0.34f - low * 0.4f, side), Mix(pitch, Mix(28f, 20f, prone), side), -32f * side, -10f * side);
    }

    /// <summary>Which way it is held: between where the chest and where the eyes point, in degrees.</summary>
    public static float Facing(float chest, float eyes)
    {
        float off = (eyes - chest) % 360f;
        off = off > 180f ? off - 360f : off < -180f ? off + 360f : off;
        return chest + 0.65f * Math.Clamp(off, -60f, 60f);
    }
}
