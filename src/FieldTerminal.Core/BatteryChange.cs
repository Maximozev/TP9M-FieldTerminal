using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

public enum ChangeCue { Turn, Cover, Out, Pouch, Take, Push, Swap, Close, TurnBack }

/// <summary>One battery, or one of two cells: metres from its place in the PDA, in the space described at ChangeState. Held: it is in the right hand.</summary>
public readonly record struct BatteryPart(bool Seen, float X, float Y, float Z, float Tilt, bool Held = false);

/// <summary>
/// One moment of the change. Places are in metres from the battery's place, as the player sees the PDA with its back up:
/// x right, y up, z away from the player.
/// </summary>
/// <param name="Look">What the left forearm adds to the hold when it turns the PDA over. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it. HandAngle: 0 to 1, how far it is over.</param>
/// <param name="Slide">1: the left hand holds only the end of the case, so that the battery is free.</param>
/// <param name="Work">0: the right hand is at its end of the case. 1: it works at the battery, or waits out of view.</param>
/// <param name="X">Where the right hand's fingertips meet.</param>
/// <param name="Gap">Between thumb and finger, 0: a thin cell. 1: the pack, or two cells.</param>
/// <param name="Flat">1: the fingertips lie on the cover instead.</param>
/// <param name="Cover">0: closed. 1: slid open.</param>
/// <param name="Push">How far the PDA gives way under a push, 0 to 1.</param>
public readonly record struct ChangeState(Pose Look, float Slide, float Work, float X, float Y, float Z,
    float Gap, float Flat, float Cover, float Push, BatteryPart Old1, BatteryPart Old2, BatteryPart New1, BatteryPart New2)
{
    /// <summary>0: the screen faces the player. 1: the back does.</summary>
    public float Turn => Look.HandAngle;

    /// <summary>
    /// 0: the right hand is at the battery and its places follow the turned PDA. 1: it is far from it, and they are as the
    /// player sees them, so that the way to the pouch leads down out of view however the PDA is held.
    /// </summary>
    public float Far { get { float t = Math.Clamp((MathF.Sqrt(X * X + Y * Y) - 0.06f) / 0.18f, 0f, 1f); return t * t * (3f - 2f * t); } }
}

/// <summary>
/// The left forearm turns the PDA over, as when looking at a watch, and the right hand changes its battery. Or it is only
/// looked at from all sides. The turn and its poses are JoelHauser's InspectMotion, fitted to this PDA. When something interrupts it before the
/// new battery is in, the same way is gone back, quickly, so the old battery ends up inside again.
/// </summary>
public sealed class BatteryChange
{
    /// <summary>How far the cover slides, and how far apart the middles of two cells lie.</summary>
    public const float CoverSlide = 0.038f, CellApart = 0.0255f;

    private const float CellThick = 0.0073f, Away = -0.045f, Hover = -0.030f;

    /// <summary>The hand comes from the right and holds things there, so that they can be seen.</summary>
    private const float CoverHold = 0.030f;

    /// <summary>Where the right hand is out of view, at the pouch.</summary>
    private const float AsideX = 0.12f, AsideY = -0.34f;
    private static float HoldAt(BatteryShape shape, bool both) => shape != BatteryShape.Cells ? 0.034f : both ? 0.012f : 0.010f;

    private sealed class Track(float start)
    {
        private readonly List<(float From, float To, float Value)> _moves = [];

        public void Move(float from, float to, float value) => _moves.Add((from, to, value));

        public float At(float time)
        {
            float value = start;
            foreach ((float from, float to, float next) in _moves)
            {
                if (time <= from) break;
                float t = Math.Clamp((time - from) / (to - from), 0f, 1f);
                value += (next - value) * PoseTimeline.Sweep(t);
            }
            return value;
        }
    }

    private readonly List<(float At, ChangeCue Cue)> _cues = [], _heard = [];
    private Track _turn = new(0f), _slide = new(0f), _work = new(0f), _x = new(0f), _y = new(0f), _z = new(0f), _gap = new(0f), _flat = new(0f),
        _cover = new(0f), _push = new(0f), _tilt = new(0f), _first = new(0f), _second = new(0f);
    private BatteryShape? _old, _new;
    private float _time, _end, _grab, _gone, _arrives, _firstIn, _swapAt, _speed;
    private bool _looks, _back;

    // JoelHauser's way of looking it over: a little to one side, a little to the other, then the forearm turns over.
    private const float LetsGo = 1.75f, Over = 5.15f, Stays = 1.2f;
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

    // For the battery the back comes further round and lies flatter, so that the right hand can reach it.
    private static readonly Pose Open = At(0.010f, 0.020f, 0.055f, -146f, -34f, -6f, 1f);

    // Coming back from looking: from where, and how far.
    private Pose _from;
    private float _fromWork, _return, _returns;

    private static float Room(Pose look) => 0.10f * look.HandAngle * (1f - look.HandAngle);

    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll, float over = 0f) => new(x, y, z, pitch, yaw, roll, over, 0f, 0f, 0f);

    public bool IsOn { get; private set; }

    /// <summary>Only turned over to be looked at.</summary>
    public bool IsLooking => IsOn && _looks;

    /// <summary>It goes back, or hurries to the end.</summary>
    public bool IsEnding { get; private set; }

    /// <summary>There is no battery in the PDA right now.</summary>
    public bool IsOut => IsOn && !_looks && _time > _grab && _time < _swapAt;

    public BatteryShape? Old => _old;
    public BatteryShape? New => _new;
    public float Seconds => _end;

    /// <summary>What happened in the last step. Only on the way forward.</summary>
    public IReadOnlyList<(float At, ChangeCue Cue)> Heard => _heard;

    public ChangeState Now => IsOn ? At(_time) : default;

    /// <param name="old">Null: nothing was inside.</param>
    public void Start(BatteryShape? old, BatteryShape fresh)
    {
        Clear();
        (_old, _new) = (old, fresh);
        TurnOver();
        // The right hand lets go, and comes back to the cover when the back is up.
        _x.Move(1.05f, 1.85f, CoverHold);
        _y.Move(1.05f, 1.85f, 0f);
        _z.Move(1.80f, 2.04f, 0f);
        Cue(2.08f, ChangeCue.Cover);
        _cover.Move(2.10f, 2.48f, 1f);
        _y.Move(2.10f, 2.48f, -CoverSlide);

        float t = 2.54f;
        if (old is { } inside)
        {
            _z.Move(t, t + 0.20f, Hover);
            _y.Move(t + 0.02f, t + 0.34f, 0f);
            _flat.Move(t, t + 0.30f, 0f);
            _x.Move(t + 0.02f, t + 0.34f, HoldAt(inside, true));
            _gap.Move(t, t + 0.25f, Width(inside) + 0.35f);
            _z.Move(t + 0.20f, t + 0.42f, 0f);
            _gap.Move(t + 0.40f, t + 0.50f, Width(inside));
            _grab = t + 0.52f;
            Cue(_grab, ChangeCue.Out);
            _z.Move(_grab, _grab + 0.26f, Away);
            t = _grab + 0.18f;
        }
        else
        {
            _grab = t;
            _z.Move(t, t + 0.20f, Away);
            _flat.Move(t, t + 0.35f, 0f);
        }
        _x.Move(t, t + 0.58f, AsideX);
        _y.Move(t + 0.04f, t + 0.60f, AsideY);
        _gone = _arrives = t + 0.62f;
        if (old != null) Cue(_gone, ChangeCue.Pouch);
        Cue(_gone + 0.25f, ChangeCue.Take);

        // Out of view it takes the new one, and comes back up with it.
        bool pair = fresh == BatteryShape.Cells;
        _gap.Move(_gone, _gone + 0.10f, Width(fresh));
        if (fresh == BatteryShape.Pack) _tilt.Move(_gone, _gone + 0.10f, 13f);
        t = _gone + 0.40f;
        _x.Move(t, t + 0.60f, HoldAt(fresh, false) - (pair ? CellApart : 0f));
        _y.Move(t, t + 0.58f, pair ? CellThick : 0f);
        t += 0.62f;
        switch (fresh)
        {
            case BatteryShape.Cell:
                _z.Move(t, t + 0.24f, -0.011f);
                _z.Move(t + 0.30f, t + 0.39f, 0f);
                _swapAt = t + 0.38f;
                break;
            case BatteryShape.Pack: // one end first, then flat
                _z.Move(t, t + 0.26f, -0.014f);
                _tilt.Move(t + 0.32f, t + 0.48f, 0f);
                _z.Move(t + 0.32f, t + 0.48f, 0f);
                _swapAt = t + 0.47f;
                break;
            default: // the thumb pushes the lower one out of the hand, then the other one follows
                _z.Move(t, t + 0.24f, -0.016f);
                _first.Move(t + 0.26f, t + 0.38f, 1f);
                _firstIn = t + 0.38f;
                Cue(_firstIn - 0.01f, ChangeCue.Push);
                _z.Move(t + 0.42f, t + 0.62f, -0.034f);
                _gap.Move(t + 0.46f, t + 0.66f, 0f);
                _second.Move(t + 0.46f, t + 0.72f, 1f);
                _x.Move(t + 0.44f, t + 0.78f, CellApart + HoldAt(fresh, false));
                _y.Move(t + 0.44f, t + 0.78f, 0f);
                _z.Move(t + 0.78f, t + 0.94f, -0.009f);
                _z.Move(t + 0.98f, t + 1.08f, 0f);
                _swapAt = t + 1.07f;
                break;
        }
        if (_firstIn > 0f) Bump(_firstIn - 0.05f, 0.6f);
        Bump(_swapAt - 0.05f, 1f);
        Cue(_swapAt, ChangeCue.Swap);

        t = _swapAt + 0.12f;
        _gap.Move(t, t + 0.10f, Width(fresh) + 0.35f);
        _z.Move(t + 0.04f, t + 0.24f, Hover);
        _x.Move(t + 0.10f, t + 0.40f, CoverHold);
        _y.Move(t + 0.10f, t + 0.40f, -CoverSlide);
        _flat.Move(t + 0.08f, t + 0.38f, 1f);
        _gap.Move(t + 0.12f, t + 0.38f, 0f);
        _z.Move(t + 0.30f, t + 0.48f, 0f);
        t += 0.52f;
        _cover.Move(t, t + 0.28f, 0f);
        _y.Move(t, t + 0.28f, 0f);
        Cue(t + 0.24f, ChangeCue.Close);
        t += 0.32f;
        _z.Move(t, t + 0.20f, Hover);
        _x.Move(t + 0.05f, t + 0.70f, AsideX);
        _y.Move(t + 0.05f, t + 0.70f, AsideY);
        TurnBack(t + 0.30f);
        Sort();
    }

    /// <summary>Turns it over, shows the back for a moment and turns it back.</summary>
    public void Look()
    {
        Clear();
        _looks = true;
        _work.Move(LetsGo, LetsGo + 0.65f, 1f);
        Cue(2.90f, ChangeCue.Turn);
        _end = Over + Stays;
        _swapAt = float.MaxValue;
        Sort();
    }

    /// <summary>
    /// Stops it. Before the new battery is in, everything goes back the way it came. Afterwards the rest happens faster.
    /// </summary>
    /// <param name="speed">1: as fast as it was done.</param>
    public void End(float speed)
    {
        if (!IsOn) return;
        if (_looks && !IsEnding)
        {
            // From wherever it is, straight to the hold: it does not go through the other sides again.
            ChangeState now = At(_time);
            (_from, _fromWork, _return, _returns) = (now.Look with { Z = now.Look.Z - Room(now.Look) }, now.Work, 0f, 0.70f + 0.90f * now.Look.HandAngle);
        }
        _speed = IsEnding ? Math.Max(_speed, speed) : speed;
        IsEnding = true;
        _back = _time < _swapAt;
    }

    /// <summary>The game did not take the new battery, so the hands go back with it.</summary>
    public void Refuse()
    {
        if (!IsOn || _looks) return;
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
        if (_looks && IsEnding)
        {
            _return += seconds * _speed / _returns;
            if (_return >= 1f) Reset();
            return false;
        }
        float before = _time;
        _time += seconds * (_back ? -_speed : _speed);
        if (_back)
        {
            if (_time <= 0f) Reset();
            return false;
        }
        foreach ((float at, ChangeCue cue) in _cues) if (at > before && at <= _time) _heard.Add((at, cue));
        bool swaps = before < _swapAt && _time >= _swapAt;
        if (_time < _end) return swaps;
        _time = _end;
        if (_looks) { End(1f); _heard.Add((_end, ChangeCue.TurnBack)); }
        else IsOn = false;
        return swaps;
    }

    public ChangeState At(float time)
    {
        float x = _x.At(time), y = _y.At(time), z = _z.At(time), tilt = _tilt.At(time);
        BatteryPart old1 = default, old2 = default, new1 = default, new2 = default;
        if (_old is { } old && time < _gone)
        {
            bool held = time >= _grab;
            BatteryPart Place(float at) => new(true, at + (held ? x - HoldAt(old, true) : 0f), held ? y : 0f, held ? z : 0f, 0f, held);
            if (old == BatteryShape.Cells) (old1, old2) = (Place(-CellApart), Place(CellApart));
            else old1 = Place(0f);
        }
        if (!_looks && _new is { } fresh && time >= _arrives)
        {
            bool inside = time >= _swapAt;
            float at = x - HoldAt(fresh, false);
            if (fresh != BatteryShape.Cells) new1 = inside ? new(true, 0f, 0f, 0f, 0f) : new(true, at, y, z, tilt, true);
            else
            {
                float first = _first.At(time), beside = 1f - _second.At(time);
                new1 = time >= _firstIn ? new(true, -CellApart, 0f, 0f, 0f) : new(true, at, y - CellThick, z * (1f - first), 0f, true);
                new2 = inside ? new(true, CellApart, 0f, 0f, 0f) : new(true, at, y + CellThick * beside, z, 0f, true);
            }
        }
        Pose look;
        float work = _work.At(time);
        if (_looks)
        {
            look = Way.Sample(time);
            if (IsEnding)
            {
                look = Pose.Lerp(_from, default, PoseTimeline.Sweep(Math.Clamp(_return, 0f, 1f)));
                // The right hand is there again when the PDA is.
                work = _fromWork * (1f - PoseTimeline.Sweep(Math.Clamp((_return - 0.45f) / 0.55f, 0f, 1f)));
            }
        }
        else look = Pose.Lerp(default, Open, _turn.At(time));
        // Halfway round its long side points at the face, so there it is a little further away.
        look = look with { Z = look.Z + Room(look) };
        return new(look, _slide.At(time), work, x, y, z, _gap.At(time), _flat.At(time), _cover.At(time), _push.At(time), old1, old2, new1, new2);
    }

    private static float Width(BatteryShape shape) => shape switch { BatteryShape.Pack => 1f, _ => 0f };

    private void TurnOver()
    {
        _work.Move(0.05f, 0.75f, 1f);
        Cue(0.30f, ChangeCue.Turn);
        _turn.Move(0.20f, 1.75f, 1f);
        _slide.Move(0.70f, 1.50f, 1f);
    }

    private void TurnBack(float t)
    {
        Cue(t + 0.10f, ChangeCue.TurnBack);
        _slide.Move(t + 0.15f, t + 0.85f, 0f);
        _turn.Move(t, t + 1.45f, 0f);
        _work.Move(t + 0.85f, t + 1.55f, 0f);
        _end = t + 1.56f;
    }

    private void Bump(float t, float most)
    {
        _push.Move(t, t + 0.06f, most);
        _push.Move(t + 0.06f, t + 0.26f, 0f);
    }

    private void Cue(float at, ChangeCue cue) => _cues.Add((at, cue));

    private void Sort() => _cues.Sort((a, b) => a.At.CompareTo(b.At));

    private void Clear()
    {
        (_turn, _slide, _work, _x, _y, _z) = (new(0f), new(0f), new(0f), new(AsideX), new(AsideY), new(Hover));
        (_gap, _flat, _cover, _push, _tilt, _first, _second) = (new(0f), new(1f), new(0f), new(0f), new(0f), new(0f), new(0f));
        _cues.Clear();
        _heard.Clear();
        (_old, _new) = (null, null);
        (_from, _fromWork, _return, _returns) = (default, 0f, 0f, 0f);
        _time = _end = _grab = _gone = _arrives = _firstIn = _swapAt = 0f;
        _speed = 1f;
        _looks = _back = IsEnding = false;
        IsOn = true;
    }
}
