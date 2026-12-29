using System;

namespace FieldTerminal.Core;

/// <summary>
/// The PDA in the hands of another player. FIKA only tells that the hands are empty, so it is taken from that: whoever puts
/// everything away and carries a PDA is looking at it. Nothing is sent, so it does not matter who else has this mod.
/// </summary>
public sealed class OtherHands
{
    /// <summary>The hands are also empty for a moment between two weapons.</summary>
    public const float Waits = 0.35f;
    /// <summary>How long it takes to come up, and to go down again: by then the weapon is coming.</summary>
    public const float Comes = 0.55f, Goes = 0.30f;
    /// <summary>Further away than this the game's own arms are left alone, in metres.</summary>
    public const float Far = 70f;

    private float _empty, _up;

    /// <summary>What is in the hands, also while it goes down. Null: nothing of ours.</summary>
    public PdaUnit? Unit { get; private set; }

    /// <summary>0: down, 1: held up.</summary>
    public float Up => _up * _up * (3f - 2f * _up);

    /// <summary>How much of the arms is ours. They have it before it is halfway up.</summary>
    public float Weight { get { float t = Math.Min(1f, _up * 2.5f); return t * t * (3f - 2f * t); } }

    /// <summary>It is drawn once the hands are around it.</summary>
    public bool IsSeen => Unit != null && Weight > 0.6f;

    /// <param name="empty">Nothing is in the hands.</param>
    /// <param name="has">The PDA this player would take out, or null.</param>
    public void Step(float seconds, bool empty, PdaUnit? has)
    {
        _empty = empty ? _empty + seconds : 0f;
        bool holds = _empty >= Waits && has != null && (Unit == null || Unit == has);
        if (holds) Unit = has;
        _up = Math.Clamp(_up + (holds ? seconds / Comes : -seconds / Goes), 0f, 1f);
        if (!holds && _up <= 0f) Unit = null;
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

    /// <summary>Which way it is held: between where the chest and where the eyes point, in degrees.</summary>
    public static float Facing(float chest, float eyes)
    {
        float off = (eyes - chest) % 360f;
        off = off > 180f ? off - 360f : off < -180f ? off + 360f : off;
        return chest + 0.65f * Math.Clamp(off, -60f, 60f);
    }
}
