using System;

namespace FieldTerminal.Core;

/// <summary>The keys under the right thumb. The model has its parts in the same order.</summary>
public enum PadKey { Ok, Up, Down, Left, Right }

/// <summary>
/// The right thumb on the keys, after JoelHauser's PadThumb. It has a place on the pad, a height above it and a push, and
/// all three follow what is wanted like a heavy thing on a spring: nothing starts or stops at once. After a press it
/// stays over the keys for a moment, in case another one follows.
/// </summary>
public sealed class PadThumb
{
    // How eagerly it follows. A spring like this is nine tenths there after 3.9 divided by the number, in seconds.
    private const float LiftRate = 15f, SettleRate = 9f, MoveRate = 17f, DownRate = 30f, UpRate = 20f, StrollRate = 6f;
    private const float Arrived = 0.94f, Near = 0.16f, HoldFor = 0.05f, Linger = 1.1f;

    /// <summary>The last part of the way down, where the key moves with the thumb.</summary>
    private const float Touch = 0.80f;

    private float _x, _y, _lift, _push, _xs, _ys, _ls, _ps;
    private float _toX, _toY, _idle = Linger, _held;
    private bool _pressing, _down;
    private (float X, float Y)? _strolls;

    /// <summary>Where it is on the pad: 0, 0 is the middle, 1 the right or upper arrow.</summary>
    public float X => _x;
    public float Y => _y;
    /// <summary>0: on its rest on the case, 1: over the keys.</summary>
    public float Lift => Math.Clamp(_lift, 0f, 1f);
    /// <summary>0: over the key, 1: the key is all the way down.</summary>
    public float Push => Math.Clamp(_push, 0f, 1f);
    /// <summary>How far the key itself is down.</summary>
    public float Depth => Math.Clamp((Push - Touch) / (1f - Touch), 0f, 1f);

    /// <summary>What it was sent to.</summary>
    public PadKey Key { get; private set; }
    /// <summary>What lies under it right now.</summary>
    public PadKey Under => Math.Max(Math.Abs(_x), Math.Abs(_y)) < 0.5f ? PadKey.Ok
        : Math.Abs(_x) > Math.Abs(_y) ? _x > 0f ? PadKey.Right : PadKey.Left : _y > 0f ? PadKey.Up : PadKey.Down;

    /// <summary>The key is down and is kept down.</summary>
    public bool IsDown => _down;
    /// <summary>A press was asked for and has not arrived yet.</summary>
    public bool IsOnItsWay => _pressing && !_down;
    public bool IsIdle => !_pressing && _lift < 0.01f && _push < 0.01f;

    public void Start(PadKey key)
    {
        Key = key;
        (_toX, _toY) = key switch
        {
            PadKey.Up => (0f, 1f), PadKey.Down => (0f, -1f), PadKey.Left => (-1f, 0f), PadKey.Right => (1f, 0f), _ => (0f, 0f),
        };
        _pressing = true;
        _down = false;
        _idle = 0f;
    }

    /// <summary>With nothing to do it goes here on the pad, slowly and without pressing. Null: it rests on the case.</summary>
    public void Stroll((float X, float Y)? to) => _strolls = to;

    /// <summary>Back to its rest. A press that has not arrived is not made.</summary>
    public void Cancel()
    {
        _pressing = _down = false;
        _idle = Linger;
    }

    public void Reset()
    {
        _x = _y = _lift = _push = _xs = _ys = _ls = _ps = 0f;
        _strolls = null;
        Cancel();
    }

    /// <param name="keep">The key on the keyboard is still held, so the thumb stays down.</param>
    /// <returns>True in the one step in which the key arrives at the bottom.</returns>
    public bool Update(float seconds, bool keep = false)
    {
        bool arrived = false;
        // Small steps, so that a slow frame ends in the same place as several quick ones.
        for (float left = Math.Clamp(seconds, 0f, 0.25f); left > 0f; left -= 0.004f) arrived |= Step(Math.Min(left, 0.004f), keep);
        return arrived;
    }

    private bool Step(float dt, bool keep)
    {
        bool arrived = false, over = _pressing || _idle < Linger, strolls = !over && _strolls != null;
        (float toX, float toY) = over ? (_toX, _toY) : _strolls ?? (0f, 0f);
        Follow(ref _lift, ref _ls, over || strolls ? 1f : 0f, over ? LiftRate : SettleRate, dt);
        Follow(ref _x, ref _xs, toX, strolls ? StrollRate : MoveRate, dt);
        Follow(ref _y, ref _ys, toY, strolls ? StrollRate : MoveRate, dt);

        bool there = _lift > 0.86f && (_x - toX) * (_x - toX) + (_y - toY) * (_y - toY) < Near * Near;
        float push = _pressing && (there || _down) ? 1f : 0f;
        Follow(ref _push, ref _ps, push, push > _push ? DownRate : UpRate, dt);

        if (_pressing && !_down && _push >= Arrived)
        {
            _down = arrived = true;
            _held = 0f;
        }
        else if (_down)
        {
            _held += dt;
            if (!keep && _held >= HoldFor) _pressing = _down = false;
        }
        if (!_pressing) _idle += dt;
        return arrived;
    }

    /// <summary>A spring that never swings past its goal.</summary>
    private static void Follow(ref float value, ref float speed, float goal, float rate, float dt)
    {
        float off = value - goal, change = (speed + rate * off) * dt, left = MathF.Exp(-rate * dt);
        speed = (speed - rate * change) * left;
        value = goal + (off + change) * left;
    }
}
