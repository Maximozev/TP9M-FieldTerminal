using System;
using System.Collections.Generic;
using System.Numerics;

namespace FieldTerminal.Core;

public enum ChangeCue { Turn, Cover, Out, Stow, Take, Push, Swap, Shut, Close, Tap, TurnBack }

/// <summary>One battery, or one of two cells: metres from its place in the PDA, in the space described at ChangeState, and how it is turned. Held: it is in the right hand.</summary>
public readonly record struct BatteryPart(bool Seen, float X, float Y, float Z, float Pitch, float Yaw, float Roll, bool Held = false);

/// <summary>
/// The right arm on its way, away from the PDA. The wrist is in metres from the eyes, right, up and away from the player. The hand is not
/// turned in space but against its forearm, in degrees, because there the limits of a wrist are: Turn is that of the forearm (above 0
/// the palm comes to face the player), Bend towards the palm, Tilt towards the thumb.
/// </summary>
public readonly record struct FreeArm(float X, float Y, float Z, float Turn, float Bend, float Tilt);

/// <summary>
/// One moment of the change. Places are in metres from the battery's place, as the player sees the PDA with its back up:
/// x right, y up, z away from the player.
/// </summary>
/// <param name="Look">What the hands add to the hold, so that the right one can reach the battery. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it. HandAngle: 0 to 1, how far the PDA is turned over in the left hand.</param>
/// <param name="Work">0: the right hand is at its end of the case. 1: it works at the battery, or waits out of view.</param>
/// <param name="X">Where the right hand's fingertips meet, when it is at the battery.</param>
/// <param name="Pitch">How the right hand is turned around its fingertips there, in degrees, with Yaw and Roll.</param>
/// <param name="Free">1: the right arm hangs free, see FreeArm. 0: its fingertips are at the battery, at X, Y and Z.</param>
/// <param name="Loose">1: its fingers are straight. 0: closed on what they hold.</param>
/// <param name="Gap">Between thumb and finger, 0: a thin cell. 1: the pack, or two cells.</param>
/// <param name="Cover">0: closed. 1: slid open.</param>
/// <param name="Push">How far the PDA gives way under a push. Below 0 it swings back.</param>
/// <param name="Down">1: both hands have it out of view, where it is turned over.</param>
/// <param name="Fist">How far thumb, forefinger and middle finger have closed around the cells that were picked up, see BatteryGrip.</param>
/// <param name="Keep">The same for the ring and the little finger, that hold the first cell while the others pick up the second one.</param>
/// <param name="Edge">1: the fingers lie around the edge of the case instead, with the thumb on the cover. X, Y and Z are then how far the hand is from there.</param>
/// <param name="Lift">1: that thumb is off the cover.</param>
public readonly record struct ChangeState(Pose Look, float Work, float Free, FreeArm Arm, float X, float Y, float Z, float Pitch, float Yaw, float Roll,
    float Loose, float Gap, float Cover, float Push, BatteryPart Old1, BatteryPart Old2, BatteryPart New1, BatteryPart New2, float Down = 0f, float Fist = 0f, float Keep = 0f, float Edge = 0f, float Lift = 0f)
{
    /// <summary>0: the screen faces the player. 1: the back does.</summary>
    public float Turn => Look.HandAngle;
}

/// <summary>
/// Both hands take the PDA down out of view, as when it is put away, and turn it over there. It comes up again in the left hand with
/// its back up, held as it always is, and the right hand changes its battery. Its fingers go around the edge that is up now, and
/// the thumb slides the cover open; at the end it pushes it shut the same way. The hand is on one way from its grip to its grip:
/// from the cover it runs on into the reach for the battery, that comes out one end first, and so on. It rests only where it holds something still. The PDA answers all the time: it comes towards the hand, gives way under it, and
/// sinks a little while it is gone. When something interrupts it before the new battery is in, the same way is gone back,
/// quickly, so the old battery ends up inside again.
/// </summary>
public sealed class BatteryChange
{
    /// <summary>How far the cover slides, and how far apart the middles of two cells lie.</summary>
    public const float CoverSlide = 0.038f, CellApart = 0.0255f;

    /// <summary>How far the free fingers open to reach over the second cell, as Loose.</summary>
    private const float Wide = 0.42f;

    /// <summary>How far the hand turns over while it closes around the first cell, in degrees.</summary>
    private const float CurlRoll = -6f, CurlPitch = -18f;

    /// <summary>Two cells one behind the other, or one pack.</summary>
    private static bool IsPair(BatteryShape shape) => shape != BatteryShape.Pack;

    private static float HoldAt(BatteryShape shape) => IsPair(shape) ? 0.010f : 0.034f;

    /// <summary>From the fingertips to the far end, around which it is tilted out and in.</summary>
    private static float Lever(BatteryShape shape) => HoldAt(shape) + (IsPair(shape) ? 0.0252f : 0.0506f);

    /// <summary>How far the fingertips are up when the far end still lies in the PDA.</summary>
    private static float Tilted(float lever, float yaw) => -lever * MathF.Sin(yaw * MathF.PI / 180f);

    /// <summary>How far the pack leans when only its left end is in the PDA, in degrees.</summary>
    private const float Leans = 20f;

    /// <summary>How far to the side the fingertips are then, so that this end stays at its end of the compartment.</summary>
    private static float Aside(float lever, float yaw) => 0.0067f * MathF.Sin(yaw * MathF.PI / 180f) - lever * (1f - MathF.Cos(yaw * MathF.PI / 180f));

    /// <summary>The pack stays where the fingers have it. It never moves in the hand.</summary>
    private static readonly (Vector3 At, Quaternion Turn) PackInHand = (new(-HoldAt(BatteryShape.Pack), 0f, 0f), Quaternion.Identity);

    private readonly List<(float At, ChangeCue Cue)> _cues = [], _heard = [];
    private FlowPath _turn = new(), _over = new(), _down = new(), _work = new(), _free = new(), _armX = new(), _armY = new(), _armZ = new(), _armTurn = new(), _armBend = new(), _x = new(), _y = new(), _z = new(), _pitch = new(), _yaw = new(), _roll = new(),
        _loose = new(), _gap = new(), _edge = new(), _lift = new(), _cover = new(), _fist = new(), _lean = new(), _sink = new(), _tip = new(), _comes = new();
    private readonly List<(float At, float Most)> _bumps = [];
    private BatteryShape? _old, _new;
    private float _time, _end, _grab, _collected, _nextOut, _gone, _arrives, _firstIn, _reaches, _swapAt, _speed, _rate;
    private bool _back;

    // A little further away and turned to the right hand. Found by .work/bat2/pose3.py: here, and with the hand as in ArmPoser.AtWork,
    // both wrists are straight and both forearms in the middle of what they can turn.
    private static readonly Pose Open = At(0.030f, 0f, 0.068f, 9.3f, -21.8f, 12.4f);

    // Out of view, on the way that both arms know from putting it away: the screen looks up.
    public static readonly Pose Under = At(-0.010f, -0.280f, 0.010f, 36f, 0f, 0f);

    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll, float over = 0f) => new(x, y, z, pitch, yaw, roll, over, 0f, 0f, 0f);

    public bool IsOn { get; private set; }

    /// <summary>It goes back, or hurries to the end.</summary>
    public bool IsEnding { get; private set; }

    /// <summary>There is no battery in the PDA right now.</summary>
    public bool IsOut => IsOn && _time > _grab && _time < _swapAt;

    /// <summary>False: it is lost, see Start.</summary>
    public bool HasCover { get; private set; } = true;

    public BatteryShape? Old => _old;
    public BatteryShape? New => _new;
    public float Seconds => _end;

    /// <summary>How well the cover still clicks shut, 0 to 1.</summary>
    public float Holds { get; private set; } = 1f;

    /// <summary>What happened in the last step. Only on the way forward.</summary>
    public IReadOnlyList<(float At, ChangeCue Cue)> Heard => _heard;

    public ChangeState Now => IsOn ? At(_time) : default;

    /// <summary>Not every time: about every second change ends with a tap or two on the cover.</summary>
    /// <param name="chance">0 to 1.</param>
    public static int Taps(float chance) => chance < 0.5f ? 0 : chance < 0.85f ? 2 : 1;

    /// <param name="old">Null: nothing was inside.</param>
    /// <param name="cover">False: it is lost. The hand goes straight to the battery, and there is nothing to close.</param>
    /// <param name="taps">How often the fingers tap on the closed cover, see Taps.</param>
    /// <param name="holds">How well the cover still clicks shut: 1 with a loud pop, 0 with hardly any.</param>
    public void Start(BatteryShape? old, BatteryShape fresh, bool cover = true, int taps = 0, float holds = 1f)
    {
        Clear();
        Holds = Math.Clamp(holds, 0f, 1f);
        (_old, _new, HasCover) = (old, fresh, cover);
        // Nothing to open and nothing to take out: the right hand goes for the new battery at once.
        bool comes = cover || old != null;

        // Down out of view with both hands, turned over there, and up again in the left one. The right one comes after it, to the cover.
        Cue(0.22f, ChangeCue.Turn);
        _down.To(0.04f, 0f).To(0.74f, 1f).To(1.50f, 0f);
        _over.To(0.64f, 0f).To(0.84f, 1f);
        _turn.To(0.70f, 0f).To(1.46f, 1f);
        _work.To(0.64f, 0f).To(0.84f, 1f);
        _free.To(1.00f, 1f);
        _armX.To(0.88f, 0.29f);
        _armY.To(0.86f, -0.45f);
        _armZ.To(0.88f, 0.15f);
        _armTurn.To(0.88f, 20f);
        _armBend.To(0.88f, 0f);
        if (comes)
        {
            _free.To(1.80f, 0f);
            _armX.By(1.35f, 0.32f).To(1.78f, 0.28f);
            _armY.To(1.78f, -0.12f);
            _armZ.To(1.78f, 0.21f);
            _armTurn.To(1.78f, -20f);
            _armBend.To(1.78f, 0f);
        }
        _x.To(1.08f, 0.075f);
        _y.To(1.08f, cover ? 0.048f : 0.030f);
        _z.To(1.08f, -0.075f);
        _pitch.To(1.08f, 8f);
        _yaw.To(1.08f, -5f);
        _roll.To(1.08f, -5f);
        _loose.To(0.64f, 0f).By(1.00f, 0.30f);
        _edge.To(0f, cover ? 1f : 0f);
        _lift.To(0f, 1f);
        _cover.To(0f, 0f);
        _gap.To(0f, 0f);

        // The fingers go over the edge and close around it, the thumb comes down on the cover and slides it away from them. All of it is one
        // movement: the thumb is still coming down when it catches the cover, and the hand leaves as soon as that has hit its end.
        (float opens, float opened) = cover ? (1.92f, 2.22f) : (1.62f, 1.62f);
        float t = opened;
        if (cover)
        {
            _loose.By(1.58f, 0.45f).To(opens - 0.02f, 0f);
            _x.To(opens - 0.03f, 0f);
            _y.By(opens - 0.26f, 0.024f).To(opens - 0.02f, 0f);
            _z.By(opens - 0.26f, -0.026f).To(opens - 0.02f, 0f);
            _pitch.To(opens - 0.03f, 0f);
            _yaw.To(opens - 0.03f, 0f);
            _roll.To(opens - 0.03f, 0f);
            Catches(opens);
            _lift.To(opened - 0.01f, 0f).To(opened + 0.20f, 1f);
            _cover.To(opens - 0.05f, -0.05f).By(opens, 0f).By(opened, 1f).To(opened + 0.07f, 1.08f);
            Cue(opens + 0.05f, ChangeCue.Cover);
            Bump(opens - 0.05f, 0.35f);
            Bump(opened - 0.02f, 0.45f);
        }
        if (old is { } inside)
        {
            // It curls on up to the battery, open, and closes on it just as it arrives.
            _grab = t + (cover ? 0.54f : 0.50f);
            bool two = IsPair(inside);
            float hold = HoldAt(inside), lever = Lever(inside), first = two ? CellApart + hold : hold;
            if (cover)
            {
                // The fingers straighten and come back over the edge, up and towards the player.
                _edge.To(t, 1f).To(_grab - 0.12f, 0f);
                _loose.To(t, 0f);
                _x.To(t, 0f);
                _y.To(t, 0f).By(t + 0.20f, 0.024f);
                _z.To(t, 0f).By(t + 0.20f, -0.034f);
                _yaw.To(t, 0f);
                _pitch.To(t, 0f);
            }
            else _roll.To(_grab - 0.02f, 0f);
            _gap.Wait(t).By(_grab - 0.20f, Width(inside) + 0.40f).To(_grab, Width(inside));
            _loose.By(_grab - (cover ? 0.36f : 0.22f), cover ? 0.40f : 0.16f).To(_grab, 0f);
            _x.To(_grab - 0.02f, first);
            _y.By(_grab - 0.18f, 0.005f).To(_grab - 0.02f, 0f);
            if (!cover) _z.By(t + 0.14f, -0.034f);
            _z.By(_grab - 0.17f, -0.017f).To(_grab - 0.01f, 0f);
            _pitch.By(_grab - 0.24f, 5f).To(_grab - 0.02f, 0f);
            _yaw.By(_grab - 0.22f, -5f).To(_grab - 0.02f, 0f);
            // The near end comes up first, around the other one. Then all of it leaves, down to the side.
            Cue(_grab + 0.03f, ChangeCue.Out);
            Bump(_grab + 0.06f, -0.45f);
            float last = _grab;
            if (two)
            {
                // The fingers have it, lift it out and carry it clear of the PDA. There the hand turns over a little and closes around it. Then thumb and two fingers open wide for the next one, and reach over it.
                last = _nextOut = _grab + 1.29f;
                _yaw.By(_grab + 0.18f, 12f).By(_grab + 0.46f, 6f).To(last, 0f);
                _z.By(_grab + 0.18f, Tilted(lever, 12f) - 0.003f).By(_grab + 0.44f, -0.036f).By(_grab + 0.86f, -0.037f).By(last - 0.18f, -0.026f).To(last, 0f);
                _x.Wait(_grab + 0.12f).By(_grab + 0.50f, first + 0.010f).To(last - 0.05f, hold - CellApart);
                _y.By(_grab + 0.50f, -0.007f).To(last - 0.05f, 0f);
                _roll.To(_grab + 0.26f, 0f).To(_grab + 0.70f, CurlRoll).To(last - 0.08f, 0f);
                _pitch.To(_grab + 0.26f, 0f).To(_grab + 0.70f, CurlPitch).To(last - 0.08f, 0f);
                _fist.To(_grab + 0.30f, 0f).To(_grab + 0.84f, 1f).To(_grab + 0.87f, 1f).To(last - 0.14f, 0f);
                _collected = _grab + 0.85f;
                _loose.Wait(_grab + 0.87f).By(last - 0.20f, Wide).To(last, 0f);
                Cue(last + 0.05f, ChangeCue.Out);
                Bump(last + 0.08f, -0.4f);
                _yaw.By(last + 0.20f, 12f).By(last + 0.50f, 9f);
                _z.By(last + 0.20f, Tilted(lever, 12f) - 0.003f).By(last + 0.38f, -0.046f).By(last + 0.56f, -0.058f);
                _x.Wait(last + 0.10f).By(last + 0.54f, hold + 0.024f);
                _y.Wait(last + 0.18f).By(last + 0.54f, -0.022f);
                _fist.To(last + 0.20f, 0f).To(last + 0.58f, 1f);
                t = last + 0.54f;
            }
            else
            {
                // The fingers have it firmly. They lift its right end, around the left one, and take it along to the side in the same grip.
                _yaw.By(last + 0.15f, Leans / 2f).By(last + 0.28f, Leans).By(last + 0.66f, 9f);
                _z.By(last + 0.15f, Tilted(lever, Leans / 2f)).By(last + 0.28f, Tilted(lever, Leans) - 0.003f).By(last + 0.48f, -0.056f).By(last + 0.68f, -0.064f);
                _x.By(last + 0.15f, hold + Aside(lever, Leans / 2f)).By(last + 0.28f, hold + Aside(lever, Leans)).By(last + 0.68f, hold + 0.020f);
                _y.Wait(last + 0.20f).By(last + 0.68f, -0.022f);
                _pitch.To(last + 0.20f, 0f).By(last + 0.68f, -10f);
                t = last + 0.62f;
            }
        }
        else if (cover)
        {
            _grab = t;
            _edge.To(t, 1f).To(t + 0.40f, 0f);
            _loose.To(t, 0f).By(t + 0.26f, 0.45f);
            _y.To(t, 0f).By(t + 0.22f, 0.026f);
            _z.To(t, 0f).By(t + 0.22f, -0.035f);
            _x.To(t, 0f).By(t + 0.30f, 0.040f);
            _yaw.To(t, 0f).By(t + 0.30f, 5f);
            _pitch.To(t, 0f);
            _roll.To(t, 0f);
            t += 0.30f;
        }

        // Out of view it swings through its lowest place, and is on its way up again with the new one.
        float deep = comes ? t + 0.62f : 1.34f;
        if (!comes) _grab = deep;
        _gone = _arrives = deep;
        if (old != null) Cue(deep - 0.08f, ChangeCue.Stow);
        Cue(deep + 0.12f, ChangeCue.Take);
        // The arm sinks from where the hand let go, turns over at the pocket, and comes up on another way than it went down.
        if (comes)
        {
            _free.Wait(t - 0.14f).To(deep - 0.10f, 1f);
            _armX.To(t - 0.14f, 0.25f);
            _armY.To(t - 0.14f, -0.13f);
            _armZ.To(t - 0.14f, 0.22f);
            _armTurn.To(t - 0.14f, -20f);
            _armBend.To(t - 0.14f, -5f);
            _loose.Wait(deep - 0.12f);
        }
        // Out of view the hand lets go of the old ones and closes around the new ones.
        bool hadPair = old is { } went && IsPair(went), pair = IsPair(fresh);
        if (hadPair != pair) _fist.To(deep + 0.02f, hadPair ? 1f : 0f).To(deep + (pair ? 0.20f : 0.28f), pair ? 1f : 0f);
        _free.Wait(deep + 0.12f).To(deep + 0.78f, 0f);
        _armX.By(deep, 0.275f).To(deep + 0.78f, 0.27f);
        _armY.To(deep + 0.02f, -0.45f).To(deep + 0.78f, -0.12f);
        _armZ.To(deep, 0.13f).To(deep + 0.78f, 0.21f);
        _armTurn.To(deep, 5f).To(deep + 0.78f, -26f);
        _armBend.To(deep, -14f).To(deep + 0.78f, 0f);
        if (old == null) _loose.By(deep + 0.02f, 0.35f).To(deep + 0.16f, 0f);
        _gap.Wait(deep - 0.14f).To(deep + 0.14f, Width(fresh));

        // Up in an arc from the side, and the far end goes in first.
        float held = HoldAt(fresh), arm = Lever(fresh), near = deep + 0.76f, tilt = pair ? 11f : Leans;
        float toX = pair ? held - CellApart : held + Aside(arm, Leans), toY = 0f;
        // While the arm is down, the places at the battery wait where the hand will come in: above it, and a little to the right.
        _x.To(deep, toX + 0.052f).By(near - 0.10f, toX + 0.013f);
        if (pair) _x.To(near + 0.12f, toX);
        else _x.By(near + 0.12f, toX);
        _y.To(deep, toY - 0.030f).By(near - 0.08f, toY - 0.004f).To(near + 0.10f, toY);
        if (comes) _z.By(t + 0.22f, -0.105f);
        _z.To(deep, Tilted(arm, tilt) - 0.095f).By(near - 0.06f, Tilted(arm, tilt) - 0.024f).By(near + 0.12f, Tilted(arm, tilt) - 0.001f);
        _yaw.To(deep, tilt + 1f).By(near + 0.12f, pair ? tilt - 1f : tilt);
        _pitch.To(deep, 7f).To(near + 0.12f, 0f);
        _roll.To(deep, -6f).To(near + 0.10f, 0f);
        t = near + 0.12f;
        if (!pair)
        {
            // Its left end is in. The hand lays it down from there to the right, and the fingers press the right end home.
            _swapAt = t + 0.44f;
            _yaw.By(t + 0.18f, Leans / 2f).To(_swapAt, 0f);
            _z.By(t + 0.18f, Tilted(arm, Leans / 2f)).To(_swapAt, 0f);
            _x.By(t + 0.18f, held + Aside(arm, Leans / 2f)).To(_swapAt, held);
        }
        else
        {
            // The hand opens while it arrives, with the first one between its fingertips, and puts it in. It goes back to the side, clear of the PDA, and gets hold
            // of the other one there: the fingers push that forward out of the palm until it looks out of the hand, as the first one did. So it is to be seen all the way back.
            float f = _firstIn = t + 0.22f, over = CellApart + held;
            _fist.To(near - 0.28f, 1f).To(near + 0.08f, 0f);
            _loose.Wait(f);
            _yaw.To(f, 0f);
            _z.To(f, 0f);
            Cue(f - 0.01f, ChangeCue.Push);
            Bump(f - 0.08f, 0.35f);
            _reaches = f + 0.32f;
            _swapAt = f + 1.31f;
            _fist.To(f + 0.06f, 0f).To(_reaches - 0.01f, 1f).To(f + 0.54f, 1f).To(f + 0.98f, 0f);
            _comes.To(_reaches - 0.06f, 0f).To(f + 0.62f, 1f);
            _loose.By(f + 0.07f, 0.10f).To(f + 0.20f, 0f);
            _pitch.To(f + 0.02f, 0f).By(f + 0.44f, 6f).To(f + 1.08f, 0f);
            _roll.To(f + 0.02f, 0f).By(f + 0.44f, -8f).To(f + 1.08f, 0f);
            _yaw.Wait(f + 0.01f).By(f + 0.46f, tilt + 4f).By(f + 1.12f, tilt).To(_swapAt, 0f);
            _z.Wait(f + 0.01f).By(f + 0.24f, -0.040f).By(f + 0.48f, -0.062f).By(f + 0.86f, Tilted(arm, tilt) - 0.022f).By(f + 1.12f, Tilted(arm, tilt) - 0.002f).To(_swapAt, 0f);
            _x.Wait(f + 0.05f).By(f + 0.48f, over + 0.034f).By(f + 0.88f, over + 0.012f).To(f + 1.12f, over);
            _y.Wait(f + 0.05f).By(f + 0.48f, -0.024f).By(f + 0.86f, -0.006f).To(f + 1.08f, 0f);
        }
        Cue(_swapAt, ChangeCue.Swap);
        Bump(_swapAt - 0.10f, 0.45f);

        t = _swapAt + 0.02f;
        _gap.Wait(t).By(t + 0.12f, Width(fresh) + 0.30f).To(t + 0.36f, 0f);
        // Without a cover the fingers open and are on their way at once.
        (float closes, float closed) = cover ? Shut(t) : (t, t);

        // The follow-through leads away to the side and down. The PDA follows, is turned over out of view, and comes up in both hands.
        t = closed;
        if (cover && taps > 0)
        {
            // It sits. The hand stays where it is, and the thumb taps on it.
            float last = t + (taps > 1 ? 0.55f : 0.34f);
            for (float tap = t + 0.34f; tap < last + 0.01f; tap += 0.21f)
            {
                _lift.By(tap - 0.10f, 0.75f).To(tap, 0f);
                Bump(tap - 0.02f, 0.5f);
                Cue(tap, ChangeCue.Tap);
            }
            _loose.Wait(last);
            t = last + 0.01f;
        }
        if (cover)
        {
            // The thumb first, then the fingers come back over the edge.
            _lift.To(t + 0.01f, 0f).To(t + 0.22f, 1f);
            _y.Wait(t).By(t + 0.20f, 0.024f);
            _z.Wait(t).By(t + 0.20f, -0.030f);
        }
        Cue(t + 0.52f, ChangeCue.TurnBack);
        _x.Wait(t + 0.01f).To(t + 0.50f, 0.095f);
        _y.To(t + 0.50f, cover ? 0.045f : 0.022f);
        _z.To(t + 0.46f, -0.070f);
        _pitch.Wait(t + 0.02f).To(t + 0.45f, 8f);
        _yaw.Wait(t + 0.02f).To(t + 0.45f, -6f);
        _roll.Wait(t + 0.02f).To(t + 0.45f, -6f);
        _loose.Wait(t + 0.02f).By(t + (cover ? 0.26f : 0.50f), cover ? 0.42f : 0.30f).To(t + 1.12f, 0f);
        _free.Wait(t + 0.04f).To(t + 0.60f, 1f);
        _armX.To(t + 0.06f, 0.28f).By(t + 0.40f, 0.37f).To(t + 0.96f, 0.29f);
        _armY.To(t + 0.10f, -0.12f).To(t + 1.00f, -0.45f);
        _armZ.To(t + 0.06f, 0.21f).To(t + 0.96f, 0.15f);
        _armTurn.To(t + 0.06f, -20f).To(t + 0.92f, 20f);
        _armBend.To(t + 0.06f, 0f).To(t + 0.92f, 0f);
        _turn.To(t + 0.20f, 1f).To(t + 1.00f, 0f);
        _down.To(t + 0.28f, 0f).To(t + 1.02f, 1f).To(t + 1.78f, 0f);
        _over.To(t + 0.92f, 1f).To(t + 1.12f, 0f);
        _work.To(t + 0.92f, 1f).To(t + 1.12f, 0f);
        _end = t + 1.79f;

        // What the left hand does all the time.
        float back = near + 0.05f;
        _lean.To(0.9f, 0f);
        _sink.To(0.9f, 0f);
        _tip.To(0.8f, 0f);
        if (cover)
        {
            _lean.To(opens - 0.04f, 0.8f).By(opened + 0.02f, -0.5f);
            _tip.By(opens - 0.04f, 0.5f).By(opened, -0.6f);
        }
        if (comes)
        {
            _lean.By(_grab + 0.10f, 0.35f);
            _sink.By(_grab + 0.30f, 0.15f);
            _tip.By(_grab + 0.24f, -0.8f);
        }
        _lean.By(_gone, -0.6f).By(back, 1f).By(_swapAt + 0.05f, -0.5f);
        if (cover) _lean.By(closes, 0.3f).By(closed + 0.02f, 0.8f);
        _lean.To(closed + 0.7f, 0f);
        _sink.By(_gone + 0.05f, comes ? 1f : 0.4f).By(back, 0.1f).To(_swapAt + 0.4f, 0f);
        _tip.By(_gone + 0.1f, 0.6f).By(back, -0.6f).By(_swapAt + 0.08f, 0.5f).To(cover ? closes : closed + 0.5f, 0f);
        if (cover) _tip.By(closed, 0.8f).To(closed + 0.4f, 0f);
        _cues.Sort((a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>The thumb comes down on the cover and is still moving when it gets there, so the push starts at once.</summary>
    private void Catches(float at) => _lift.To(at - 0.22f, 1f).By(at - 0.01f, 0f).To(at + 0.07f, -0.2f);

    /// <summary>
    /// The fingers open and go around the edge above the battery, the thumb comes down on the open cover on the way and pushes it up towards them without
    /// a stop. The last bit it goes by itself: a good one jumps home with a pop, a worn one only slips in.
    /// </summary>
    /// <returns>When it starts to move, and when it is shut.</returns>
    private (float Closes, float Closed) Shut(float t)
    {
        const float jumps = 0.15f; // so much of the way
        float closes = t + 0.52f, home = closes + 0.25f, closed = home + 0.10f - 0.072f * Holds;
        _loose.Wait(t).By(t + 0.22f, 0.45f).To(closes - 0.02f, 0f);
        _edge.Wait(t).To(t + 0.42f, 1f);
        _x.Wait(t).By(t + 0.24f, 0.022f).To(closes - 0.03f, 0f);
        _y.Wait(t).By(t + 0.24f, 0.026f).To(closes - 0.02f, 0f);
        _z.Wait(t).By(t + 0.20f, -0.036f).By(t + 0.36f, -0.018f).To(closes - 0.02f, 0f);
        _pitch.Wait(t).By(t + 0.22f, -5f).To(closes - 0.03f, 0f);
        _yaw.Wait(t).By(t + 0.22f, -4f).To(closes - 0.03f, 0f);
        Catches(closes);
        _cover.To(closes - 0.05f, 1.05f).By(closes, 1f).By(home, jumps).By(closed, 0f).To(closed + 0.05f, -0.03f);
        Cue(closes + 0.02f, ChangeCue.Shut);
        Cue(closed, ChangeCue.Close);
        // As hard as it hits, the case jumps in the hands.
        Bump(closed - 0.01f, 0.2f + 1.5f * Holds);
        return (closes, closed);
    }

    /// <summary>
    /// Stops it. Before the new battery is in, everything goes back the way it came. Afterwards the rest happens faster.
    /// </summary>
    /// <param name="speed">1: as fast as it was done.</param>
    public void End(float speed)
    {
        if (!IsOn) return;
        _speed = IsEnding ? Math.Max(_speed, speed) : speed;
        IsEnding = true;
        _back = _time < _swapAt;
    }

    /// <summary>The game did not take the new battery, so the hands go back with it.</summary>
    public void Refuse()
    {
        if (!IsOn) return;
        (_speed, _back, IsEnding) = (1.5f, true, true);
    }

    public void Reset()
    {
        IsOn = false;
        _heard.Clear();
    }

    /// <returns>True in the step in which the new battery has to be put in for real.</returns>
    public bool Step(float seconds)
    {
        _heard.Clear();
        if (!IsOn) return false;
        float before = _time;
        // The hands cannot turn around or hurry from one moment to the next.
        float change = seconds * 14f;
        _rate = _back ? Math.Max(-_speed, Math.Min(_rate, 0f) - change) : Math.Min(_speed, _rate + change);
        _time += seconds * _rate;
        if (_back)
        {
            if (_time <= 0f) Reset();
            return false;
        }
        foreach ((float at, ChangeCue cue) in _cues) if (at > before && at <= _time) _heard.Add((at, cue));
        bool swaps = before < _swapAt && _time >= _swapAt;
        if (_time < _end) return swaps;
        _time = _end;
        IsOn = false;
        return swaps;
    }

    public ChangeState At(float time)
    {
        float x = _x.At(time), y = _y.At(time), z = _z.At(time), pitch = _pitch.At(time), yaw = _yaw.At(time), roll = _roll.At(time);
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(yaw * MathF.PI / 180f, pitch * MathF.PI / 180f, roll * MathF.PI / 180f);
        // What the fingertips hold turns with the hand, around them.
        BatteryPart Lies((Vector3 At, Quaternion Turn) place)
        {
            (Vector3 at, Quaternion lies) = place;
            at = Vector3.Transform(at, turn);
            (float p, float w, float r) = BatteryGrip.Angles(turn * lies);
            return new(true, x + at.X, y + at.Y, z + at.Z, p, w, r, true);
        }
        float fist = Math.Clamp(_fist.At(time), 0f, 1f);
        // Closed: how far the hand has closed around it.
        BatteryPart Cell(bool second, float closed) => Lies(BatteryGrip.Cell(second, closed));
        // The second one on its way to where the first one was.
        static (Vector3 At, Quaternion Turn) Forward(float t, float closed)
        {
            t = Math.Clamp(t, 0f, 1f);
            (Vector3 a, Quaternion p) = BatteryGrip.Cell(false, closed);
            (Vector3 b, Quaternion q) = BatteryGrip.Cell(true, closed);
            return (Vector3.Lerp(a, b, t), Quaternion.Slerp(p, q, t));
        }
        static BatteryPart Laid(BatteryPart part, float atX, float t)
        {
            float rest = 1f - t;
            return t >= 1f ? new(true, atX, 0f, 0f, 0f, 0f, 0f) : new(true, atX + (part.X - atX) * rest, part.Y * rest, part.Z * rest, part.Pitch * rest, part.Yaw * rest, part.Roll * rest, true);
        }
        BatteryPart old1 = default, old2 = default, new1 = default, new2 = default;
        if (_old is { } old && time < _gone)
        {
            if (!IsPair(old)) old1 = Laid(Lies(PackInHand), 0f, time >= _grab ? 0f : 1f);
            else
            {
                old1 = Laid(Cell(true, fist), -CellApart, time >= _nextOut ? 0f : 1f);
                old2 = Laid(Cell(false, time < _collected ? fist : 1f), CellApart, time >= _grab ? 0f : 1f);
            }
        }
        if (_new is { } fresh && time >= _arrives)
        {
            float inside = time >= _swapAt ? 1f : 0f;
            if (!IsPair(fresh)) new1 = Laid(Lies(PackInHand), 0f, inside);
            else
            {
                new1 = Laid(Cell(true, fist), -CellApart, time >= _firstIn ? 1f : 0f);
                new2 = Laid(time < _reaches ? Cell(false, 1f) : Lies(Forward(_comes.At(time), fist)), CellApart, inside);
            }
        }
        float turn_ = Math.Clamp(_turn.At(time), 0f, 1f), down = _down.At(time), over = Math.Clamp(_over.At(time), 0f, 1f), lean = _lean.At(time), sink = _sink.At(time), tip = _tip.At(time);
        Pose look = Pose.Lerp(default, Open, turn_) with { HandAngle = over };
        look = Pose.Add(look, Under, down);
        look = look with
        {
            X = look.X + 0.004f * lean, Y = look.Y - 0.012f * sink + 0.002f * tip, Z = look.Z + 0.006f * sink,
            Pitch = look.Pitch + 2.2f * tip, Yaw = look.Yaw + 2.6f * lean, Roll = look.Roll + 1.6f * lean - 2.4f * sink,
        };
        return new(look, _work.At(time), _free.At(time), new(_armX.At(time), _armY.At(time), _armZ.At(time), _armTurn.At(time), _armBend.At(time), 0f), x, y, z, pitch, yaw, roll, _loose.At(time), _gap.At(time), Math.Clamp(_cover.At(time), 0f, 1f), Push(time), old1, old2, new1, new2, down, fist, Keeps(time, fist), Math.Clamp(_edge.At(time), 0f, 1f), Math.Clamp(_lift.At(time), 0f, 1f));
    }

    /// <summary>
    /// With free look the player can look at the place where it is turned over. It then goes back around the eyes, towards the chest, just far
    /// enough to stay below what the camera sees. Without free look this is 0.
    /// </summary>
    /// <param name="place">The middle of the PDA all the way down: from the eyes, as the body faces, in the size of the arms.</param>
    /// <param name="gaze">Where the camera looks, as seen from the way the body faces.</param>
    /// <param name="fov">The camera's vertical field of view in degrees.</param>
    /// <returns>Degrees.</returns>
    public static float GoesBack(Vector3 place, Quaternion gaze, float fov)
    {
        const float half = 0.12f, room = 0.095f; // of its width, and from its middle to the edge of the view: it is turned over there
        float edge = fov * MathF.PI / 360f, most = 0f;
        Vector3 below = Vector3.Transform(new Vector3(0f, -MathF.Cos(edge), -MathF.Sin(edge)), gaze);
        foreach (float x in new[] { -half, half })
        {
            // How far that end is below the view when all of it is turned back by an angle: rest + a cos + b sin.
            float need = room - below.X * (place.X + x), a = below.Y * place.Y + below.Z * place.Z, b = below.Z * place.Y - below.Y * place.Z;
            if (a >= need) continue;
            float far = MathF.Sqrt(a * a + b * b), angle = MathF.Atan2(b, a) - MathF.Acos(Math.Clamp(need / far, -1f, 1f));
            most = Math.Max(most, angle * 180f / MathF.PI);
        }
        return Math.Min(most, 100f);
    }

    /// <summary>How much of that it has gone back: all of it before it is turned over, and nothing while it is in front of the eyes.</summary>
    public static float WentBack(float down)
    {
        float t = Math.Clamp(down / 0.9f, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>From the first cell that is collected until the hand is empty, and from the pocket until the last one comes out of it.</summary>
    private float Keeps(float time, float fist)
    {
        bool has = _old is { } old && IsPair(old) && time >= _collected && time < _gone, brings = _new is { } fresh && IsPair(fresh) && time >= _arrives + 0.20f && time < _reaches;
        return has || brings || time >= _gone && time < _arrives + 0.20f && _old is { } was && IsPair(was) && _new is { } next && IsPair(next) ? 1f : fist;
    }

    private static float Width(BatteryShape shape) => shape == BatteryShape.Pack ? 1f : 0f;

    /// <summary>It gives way quickly, and swings back past its place once.</summary>
    private static readonly FlowPath Give = new FlowPath().To(0f, 0f).By(0.07f, 1f).By(0.21f, -0.26f).By(0.35f, 0.06f).To(0.50f, 0f);

    private float Push(float time)
    {
        float push = 0f;
        foreach ((float at, float most) in _bumps) push += most * Give.At(time - at);
        return push;
    }

    private void Bump(float at, float most) => _bumps.Add((at, most));

    private void Cue(float at, ChangeCue cue) => _cues.Add((at, cue));

    private void Clear()
    {
        (_turn, _over, _down, _work, _x, _y, _z, _pitch, _yaw, _roll) = (new(), new(), new(), new(), new(), new(), new(), new(), new(), new());
        (_loose, _gap, _edge, _lift, _cover, _fist, _lean, _sink, _tip, _comes) = (new(), new(), new(), new(), new(), new(), new(), new(), new(), new());
        (_free, _armX, _armY, _armZ, _armTurn, _armBend) = (new(), new(), new(), new(), new(), new());
        _bumps.Clear();
        _cues.Clear();
        _heard.Clear();
        (_old, _new) = (null, null);
        _time = _end = _grab = _collected = _nextOut = _gone = _arrives = _firstIn = _reaches = _swapAt = 0f;
        _speed = _rate = 1f;
        _back = IsEnding = false;
        IsOn = true;
    }
}
