using System;
using System.Collections.Generic;
using System.Numerics;

namespace FieldTerminal.Core;

public enum ChangeCue { Turn, Cover, Out, Stow, Take, Push, Swap, Shut, Close, TurnBack }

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
/// <param name="Flat">1: the fingertips lie on the cover instead.</param>
/// <param name="Cover">0: closed. 1: slid open.</param>
/// <param name="Push">How far the PDA gives way under a push. Below 0 it swings back.</param>
/// <param name="Down">1: both hands have it out of view, where it is turned over.</param>
public readonly record struct ChangeState(Pose Look, float Work, float Free, FreeArm Arm, float X, float Y, float Z, float Pitch, float Yaw, float Roll,
    float Loose, float Gap, float Flat, float Cover, float Push, BatteryPart Old1, BatteryPart Old2, BatteryPart New1, BatteryPart New2, float Down = 0f)
{
    /// <summary>0: the screen faces the player. 1: the back does.</summary>
    public float Turn => Look.HandAngle;
}

/// <summary>
/// Both hands take the PDA down out of view, as when it is put away, and turn it over there. It comes up again in the left hand with
/// its back up, held as it always is, and the right hand changes its battery. The hand is on one way
/// from its grip to its grip: a swipe over the cover runs on into the reach for the battery, that comes out one end first, and
/// so on. It rests only where it holds something still. The PDA answers all the time: it comes towards the hand, gives way under it, and
/// sinks a little while it is gone. When something interrupts it before the new battery is in, the same way is gone back,
/// quickly, so the old battery ends up inside again.
/// </summary>
public sealed class BatteryChange
{
    /// <summary>How far the cover slides, and how far apart the middles of two cells lie.</summary>
    public const float CoverSlide = 0.038f, CellApart = 0.0255f;

    private const float CellThick = 0.0073f;

    /// <summary>The hand comes from the right and holds things there, so that they can be seen.</summary>
    private const float CoverHold = 0.030f;

    /// <summary>Two cells one behind the other, or one pack.</summary>
    private static bool IsPair(BatteryShape shape) => shape != BatteryShape.Pack;

    private static float HoldAt(BatteryShape shape) => IsPair(shape) ? 0.010f : 0.034f;

    /// <summary>From the fingertips to the far end, around which it is tilted out and in.</summary>
    private static float Lever(BatteryShape shape) => HoldAt(shape) + (IsPair(shape) ? 0.0252f : 0.0506f);

    /// <summary>How far the fingertips are up when the far end still lies in the PDA.</summary>
    private static float Tilted(float lever, float yaw) => -lever * MathF.Sin(yaw * MathF.PI / 180f);

    private readonly List<(float At, ChangeCue Cue)> _cues = [], _heard = [];
    private FlowPath _turn = new(), _over = new(), _down = new(), _work = new(), _free = new(), _armX = new(), _armY = new(), _armZ = new(), _armTurn = new(), _armBend = new(), _x = new(), _y = new(), _z = new(), _pitch = new(), _yaw = new(), _roll = new(),
        _loose = new(), _gap = new(), _flat = new(), _first = new(), _second = new(), _outer = new(), _inner = new(), _lean = new(), _sink = new(), _tip = new();
    private readonly List<(float At, float Most)> _bumps = [];
    private BatteryShape? _old, _new;
    private float _time, _end, _grab, _nextOut, _gone, _arrives, _firstIn, _swapAt, _speed, _rate, _opens, _opened, _closes, _closed;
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

    /// <summary>What happened in the last step. Only on the way forward.</summary>
    public IReadOnlyList<(float At, ChangeCue Cue)> Heard => _heard;

    public ChangeState Now => IsOn ? At(_time) : default;

    /// <param name="old">Null: nothing was inside.</param>
    /// <param name="cover">False: it is lost. The hand goes straight to the battery, and there is nothing to close.</param>
    public void Start(BatteryShape? old, BatteryShape fresh, bool cover = true)
    {
        Clear();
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
        _y.To(1.08f, 0.030f);
        _z.To(1.08f, -0.075f);
        _pitch.To(1.08f, 8f);
        _yaw.To(1.08f, -5f);
        _roll.To(1.08f, -5f);
        _loose.To(0.64f, 0f).By(1.00f, 0.30f);
        _flat.To(0f, cover ? 1f : 0f);
        _gap.To(0f, 0f);

        // One swipe down: it touches the cover on its way, takes it along, and runs on when the cover has reached its end.
        (_opens, _opened) = cover ? (1.84f, 2.12f) : (1.62f, 1.62f);
        float t = _opened;
        if (cover)
        {
            _loose.To(1.76f, 0f);
            _y.By(1.66f, 0.012f);
            _z.By(1.70f, -0.026f);
            _x.To(_opens, CoverHold);
            _y.By(_opens, 0f).By(_opened, -CoverSlide).By(_opened + 0.09f, -CoverSlide - 0.007f);
            _z.To(_opens - 0.01f, 0f).To(_opened - 0.02f, 0f);
            _pitch.By(_opens, 2f).By(_opened, -7f);
            _yaw.To(_opens, 0f);
            _roll.To(_opens, 0f);
            Cue(_opens + 0.02f, ChangeCue.Cover);
            Bump(_opened - 0.02f, 0.35f);
            _flat.To(t + 0.02f, 1f);
        }
        if (old is { } inside)
        {
            // It curls on up to the battery, open, and closes on it just as it arrives.
            _grab = t + 0.50f;
            bool two = IsPair(inside);
            float hold = HoldAt(inside), lever = Lever(inside), first = two ? CellApart + hold : hold;
            if (cover)
            {
                _flat.To(_grab - 0.10f, 0f);
                _loose.Wait(t + 0.02f);
                _x.Wait(t);
                _yaw.Wait(t + 0.05f);
            }
            else _roll.To(_grab - 0.02f, 0f);
            _gap.Wait(t).By(t + 0.30f, Width(inside) + 0.40f).To(_grab, Width(inside));
            _loose.By(t + 0.28f, 0.16f).To(_grab, 0f);
            _x.To(_grab - 0.04f, first);
            _y.By(t + 0.30f, cover ? -0.012f : 0.004f).To(_grab - 0.04f, 0f);
            _z.By(t + 0.14f, cover ? -0.020f : -0.034f).By(t + 0.32f, -0.017f).To(_grab - 0.03f, 0f);
            _pitch.By(t + 0.26f, 5f).To(_grab - 0.02f, 0f);
            _yaw.By(t + 0.28f, -5f).To(_grab - 0.02f, 0f);
            // The near end comes up first, around the other one. Then all of it leaves, down to the side.
            const float Tilt = 11f;
            Cue(_grab + 0.03f, ChangeCue.Out);
            Bump(_grab + 0.06f, -0.45f);
            float last = _grab;
            if (two)
            {
                // One after the other: the outer one swings up into the hand and lies on the fingers there, while they reach on for the inner one.
                last = _nextOut = _grab + 0.62f;
                _yaw.By(_grab + 0.20f, 12.5f).By(_grab + 0.42f, 12f).To(last, 10f);
                _z.By(_grab + 0.20f, Tilted(lever, 12.5f) - 0.001f).By(_grab + 0.40f, -0.028f).To(last, -0.013f);
                _x.Wait(_grab + 0.22f).To(last - 0.02f, hold - CellApart);
                _y.Wait(_grab + 0.24f).To(last - 0.02f, CellThick);
                _outer.To(_grab + 0.24f, 0f).To(last - 0.04f, 1f);
                _inner.To(last, 0f).To(last + 0.24f, 1f);
                Cue(last + 0.05f, ChangeCue.Out);
                Bump(last + 0.08f, -0.4f);
            }
            _yaw.By(last + 0.20f, two ? 14f : Tilt).By(last + 0.45f, 13f);
            _z.By(last + 0.20f, Tilted(lever, two ? 14f : Tilt)).By(last + 0.36f, -0.052f);
            _x.Wait(last + 0.10f).By(last + 0.36f, hold + 0.030f);
            _y.Wait(last + 0.16f).By(last + 0.36f, -0.026f);
            t = last + 0.36f;
        }
        else if (cover)
        {
            _grab = t;
            _flat.To(t + 0.45f, 0f);
            _z.By(t + 0.18f, -0.035f);
            _x.Wait(t).By(t + 0.22f, 0.052f);
            _yaw.By(t + 0.22f, 8f);
            t += 0.22f;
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
        _free.Wait(deep + 0.12f).To(deep + 0.78f, 0f);
        _armX.By(deep, 0.275f).To(deep + 0.78f, 0.27f);
        _armY.To(deep + 0.02f, -0.45f).To(deep + 0.78f, -0.12f);
        _armZ.To(deep, 0.13f).To(deep + 0.78f, 0.21f);
        _armTurn.To(deep, 5f).To(deep + 0.78f, -30f);
        _armBend.To(deep, -14f).To(deep + 0.78f, 0f);
        _loose.By(deep + 0.02f, 0.35f).To(deep + 0.16f, 0f);
        _gap.Wait(deep - 0.14f).To(deep + 0.14f, Width(fresh));

        // Up in an arc from the side, and the far end goes in first.
        bool pair = IsPair(fresh);
        float held = HoldAt(fresh), arm = Lever(fresh), near = deep + 0.76f, tilt = pair ? 14f : 11f;
        float toX = pair ? held - CellApart : held, toY = pair ? CellThick : 0f;
        // While the arm is down, the places at the battery wait where the hand will come in: above it, and a little to the right.
        _x.To(deep, toX + 0.052f).By(near - 0.10f, toX + 0.013f).To(near + 0.12f, toX);
        _y.To(deep, toY - 0.030f).By(near - 0.08f, toY - 0.004f).To(near + 0.10f, toY);
        if (comes) _z.By(t + 0.22f, -0.105f);
        _z.To(deep, Tilted(arm, tilt) - 0.095f).By(near - 0.06f, Tilted(arm, tilt) - 0.024f).By(near + 0.12f, Tilted(arm, tilt) - 0.001f);
        _yaw.To(deep, tilt + 3f).By(near + 0.12f, tilt);
        _pitch.To(deep, 7f).To(near + 0.12f, 0f);
        _roll.To(deep, -6f).To(near + 0.10f, 0f);
        t = near + 0.12f;
        if (!pair)
        {
            _swapAt = t + 0.22f;
            _yaw.To(_swapAt, 0f);
            _z.To(_swapAt, 0f);
        }
        else
        {
            // The thumb pushes the lower one out of the hand into its place. The other one rolls after it on the way to its own.
            _firstIn = t + 0.18f;
            _first.To(t - 0.04f, 0f).To(_firstIn, 1f);
            Cue(_firstIn - 0.01f, ChangeCue.Push);
            Bump(_firstIn - 0.04f, 0.5f);
            _z.By(_firstIn, -0.013f).By(_firstIn + 0.18f, -0.029f);
            _yaw.By(_firstIn, 10f).By(_firstIn + 0.18f, 13f);
            _second.To(_firstIn - 0.02f, 0f).To(_firstIn + 0.32f, 1f);
            _gap.Wait(_firstIn - 0.02f).To(_firstIn + 0.32f, 0f);
            _x.Wait(_firstIn - 0.06f).To(_firstIn + 0.36f, CellApart + held);
            _y.Wait(_firstIn - 0.04f).To(_firstIn + 0.34f, 0f);
            _swapAt = _firstIn + 0.58f;
            _z.By(_firstIn + 0.40f, Tilted(arm, tilt) - 0.001f).To(_swapAt, 0f);
            _yaw.By(_firstIn + 0.40f, tilt - 1.5f).To(_swapAt, 0f);
        }
        Cue(_swapAt, ChangeCue.Swap);
        Bump(_swapAt - 0.05f, 1f);

        t = _swapAt + 0.09f;
        _gap.Wait(t).By(t + 0.14f, Width(fresh) + 0.35f).To(t + 0.38f, 0f);
        if (cover) Shut(t);
        // Without a cover the fingers open and are on their way at once.
        else _closes = _closed = t;

        // The follow-through leads away to the side and down. The PDA follows, is turned over out of view, and comes up in both hands.
        t = _closed;
        Cue(t + 0.52f, ChangeCue.TurnBack);
        _x.Wait(t + 0.01f).To(t + 0.50f, 0.095f);
        _y.To(t + 0.45f, 0.022f);
        _z.To(t + 0.40f, -0.070f);
        _pitch.To(t + 0.45f, 8f);
        _yaw.Wait(t + 0.02f).To(t + 0.45f, -6f);
        _roll.To(t + 0.45f, -6f);
        _loose.Wait(t + 0.04f).By(t + 0.50f, 0.30f).To(t + 1.12f, 0f);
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
            _lean.To(_opens - 0.02f, 0.8f).By(_opened + 0.05f, -0.9f);
            _tip.By(_opened, 0.5f);
        }
        if (comes)
        {
            _lean.By(_grab + 0.10f, 0.35f);
            _sink.By(_grab + 0.30f, 0.15f);
            _tip.By(_grab + 0.24f, -0.8f);
        }
        _lean.By(_gone, -0.6f).By(back, 1f).By(_swapAt + 0.05f, -0.5f);
        if (cover) _lean.By(_closes, 0.3f).By(_closed + 0.02f, 0.9f);
        _lean.To(_closed + 0.7f, 0f);
        _sink.By(_gone + 0.05f, comes ? 1f : 0.4f).By(back, 0.1f).To(_swapAt + 0.4f, 0f);
        _tip.By(_gone + 0.1f, 0.6f).By(back, -0.6f).By(_swapAt + 0.08f, 0.7f).To(cover ? _closed : _closed + 0.5f, 0f);
        _cues.Sort((a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>The fingers stay on the battery for the press, open, and fall onto the open cover. That goes home with one push.</summary>
    private void Shut(float t)
    {
        _closes = t + 0.44f;
        _closed = _closes + 0.27f;
        _loose.Wait(t).By(t + 0.16f, 0.18f).To(_closes, 0f);
        _flat.Wait(t + 0.02f).To(_closes - 0.04f, 1f);
        _x.Wait(t + 0.02f).To(_closes, CoverHold);
        _z.Wait(t).By(t + 0.18f, -0.022f).By(t + 0.32f, -0.017f).To(_closes, 0f).To(_closed + 0.01f, 0f);
        _y.Wait(t + 0.02f).By(t + 0.28f, -CoverSlide - 0.002f).By(t + 0.38f, -CoverSlide - 0.004f).By(_closes, -CoverSlide).By(_closed, 0f).By(_closed + 0.10f, 0.009f);
        _pitch.Wait(t).By(t + 0.24f, -8f).By(_closes, -5f).By(_closed, 4f);
        _yaw.Wait(t).By(t + 0.22f, -5f).To(_closes, 0f);
        _roll.Wait(_closed - 0.06f);
        Cue(_closes + 0.01f, ChangeCue.Shut);
        Cue(_closed - 0.03f, ChangeCue.Close);
        Bump(_closed - 0.03f, 0.4f);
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
        BatteryPart Held(float fromX, float fromY)
        {
            Vector3 way = Vector3.Transform(new Vector3(fromX, fromY, 0f), turn);
            return new(true, x + way.X, y + way.Y, z + way.Z, pitch, yaw, roll, true);
        }
        static BatteryPart Laid(BatteryPart part, float atX, float t)
        {
            float rest = 1f - t;
            return t >= 1f ? new(true, atX, 0f, 0f, 0f, 0f, 0f) : new(true, atX + (part.X - atX) * rest, part.Y * rest, part.Z * rest, part.Pitch * rest, part.Yaw * rest, part.Roll * rest, true);
        }
        BatteryPart old1 = default, old2 = default, new1 = default, new2 = default;
        if (_old is { } old && time < _gone)
        {
            float to = -HoldAt(old);
            if (!IsPair(old)) old1 = Laid(Held(to, 0f), 0f, time >= _grab ? 0f : 1f);
            else
            {
                old1 = Laid(Held(to, -CellThick), -CellApart, time >= _nextOut ? 1f - _inner.At(time) : 1f);
                old2 = Laid(Held(to, CellThick * _outer.At(time)), CellApart, time >= _grab ? 0f : 1f);
            }
        }
        if (_new is { } fresh && time >= _arrives)
        {
            float to = -HoldAt(fresh), inside = time >= _swapAt ? 1f : 0f;
            if (!IsPair(fresh)) new1 = Laid(Held(to, 0f), 0f, inside);
            else
            {
                new1 = Laid(Held(to, -CellThick), -CellApart, _first.At(time));
                new2 = Laid(Held(to, CellThick * (1f - _second.At(time))), CellApart, inside);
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
        // The cover is where the fingertips are, for as long as they lie on it.
        float cover = !HasCover || time < _opens || time > _closed ? 0f : time > _opened && time < _closes ? 1f : Math.Clamp(-y / CoverSlide, 0f, 1f);
        return new(look, _work.At(time), _free.At(time), new(_armX.At(time), _armY.At(time), _armZ.At(time), _armTurn.At(time), _armBend.At(time), 0f), x, y, z, pitch, yaw, roll, _loose.At(time), _gap.At(time), _flat.At(time), cover, Push(time), old1, old2, new1, new2, down);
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
        (_loose, _gap, _flat, _first, _second, _outer, _inner, _lean, _sink, _tip) = (new(), new(), new(), new(), new(), new(), new(), new(), new(), new());
        (_free, _armX, _armY, _armZ, _armTurn, _armBend) = (new(), new(), new(), new(), new(), new());
        _bumps.Clear();
        _cues.Clear();
        _heard.Clear();
        (_old, _new) = (null, null);
        _time = _end = _grab = _nextOut = _gone = _arrives = _firstIn = _swapAt = 0f;
        _speed = _rate = 1f;
        _back = IsEnding = false;
        IsOn = true;
    }
}
