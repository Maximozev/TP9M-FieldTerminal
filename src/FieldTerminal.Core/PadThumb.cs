using System;

namespace FieldTerminal.Core;

/// <summary>
/// The right thumb on the pad. It has a place on the pad, a height above it and a push, and all three follow what is
/// wanted like a heavy thing on a spring: nothing starts or stops at once. Keys send it to a side of the pad, and the
/// mouse moves it around with the pointer. On a touch pad it also swipes. It also goes to the keys beside the pad: how much it is at each of them follows the same way.
/// </summary>
public sealed class PadThumb
{
    // How eagerly it follows. A spring like this is nine tenths there after 3.9 divided by the number, in seconds.
    private const float KeyRate = 24f, LiftRate = 19f, SettleRate = 9f, MoveRate = 20f, DownRate = 34f, UpRate = 25f, StrollRate = 6f;
    // For a key of the player: what it does waits for the thumb, so nothing of the way may be felt.
    private const float QuickRate = 62f, QuickDown = 95f, QuickUp = 45f, QuickNear = 0.3f, QuickLift = 0.7f, QuickArrived = 0.88f;
    private const float Arrived = 0.94f, Near = 0.16f, HoldFor = 0.05f, Linger = 1.1f;
    // A swipe over the touch pad: so far from its middle it begins, and so long it takes.
    private const float SwipeFrom = 0.75f, SwipeFor = 0.17f;

    /// <summary>The last part of the way down, where the pad moves with the thumb.</summary>
    private const float Touch = 0.80f;

    private float _x, _y, _lift, _push, _xs, _ys, _ls, _ps;
    private float _toX, _toY, _idle = Linger, _held;
    private float _mouseX, _mouseY, _slideX, _slideY;
    private bool _pressing, _down;
    private (float X, float Y)? _strolls;
    private float[] _at = [], _atSpeed = [];
    private int _key = -1, _steers = -1, _glass = -1;
    private (float X, float Y)? _swipe;
    private bool _drags, _hurries, _quick, _stays;

    /// <summary>Where it is on the pad: 0, 0 is OK, 1 the right or upper arrow.</summary>
    public float X => _x;
    public float Y => _y;
    /// <summary>0: on its rest on the case, 1: over the pad.</summary>
    public float Lift => Math.Clamp(_lift, 0f, 1f);
    /// <summary>0: over the pad, 1: the pad is all the way down.</summary>
    public float Push => Math.Clamp(_push, 0f, 1f);
    /// <summary>How far the pad itself is down.</summary>
    public float Depth => Math.Clamp((Push - Touch) / (1f - Touch), 0f, 1f);

    /// <summary>How much of the way to that key beside the pad it is, 0 to 1.</summary>
    public float At(int key) => key < _at.Length ? Math.Clamp(_at[key], 0f, 1f) : 0f;
    /// <summary>The same for the pad. All of them together are 1.</summary>
    public float AtPad
    {
        get { float left = 1f; foreach (float at in _at) left -= Math.Clamp(at, 0f, 1f); return Math.Max(0f, left); }
    }
    /// <summary>The key it goes to or is at, -1 for the pad.</summary>
    public int Key => _key;

    /// <summary>Another device: so many keys beside the pad, and the one that the pointer is steered on (-1: the pad).</summary>
    /// <param name="glass">The key that is a touch pad which the thumb swipes over, -1: none.</param>
    public void Use(int keys, int steers, int glass = -1)
    {
        (_at, _atSpeed, _steers, _glass) = (new float[keys], new float[keys], steers, glass);
        Reset();
    }

    /// <summary>The pad is down and is kept down.</summary>
    public bool IsDown => _down;
    /// <summary>A press was asked for and has not arrived yet.</summary>
    public bool IsOnItsWay => _pressing && !_down;
    public bool IsIdle => !_pressing && _lift < 0.01f && _push < 0.01f;
    /// <summary>On its last bit of the way home: whatever the hand begins gently can begin.</summary>
    public bool IsNearlyHome => !_pressing && _lift < 0.35f && _push < 0.05f;

    /// <param name="key">A key beside the pad, and the spot is on that one. -1: on the pad.</param>
    /// <param name="quick">The player waits for it. False: something has happened already and the thumb only follows.</param>
    public void Start(ThumbSpot spot, int key = -1, bool quick = false)
    {
        GoTo(key);
        _quick = quick;
        (_toX, _toY) = spot switch
        {
            ThumbSpot.Up => (0f, 1f), ThumbSpot.Down => (0f, -1f), ThumbSpot.Left => (-1f, 0f), ThumbSpot.Right => (1f, 0f), _ => (0f, 0f),
        };
        // Over the touch pad it comes down on the other side, and goes there with a swipe.
        _swipe = _key >= 0 && _key == _glass && spot != ThumbSpot.Ok ? (_toX, _toY) : null;
        if (_swipe != null) (_toX, _toY) = (-SwipeFrom * _toX, -SwipeFrom * _toY);
        _pressing = true;
        _stays = quick && _swipe == null; // the next press is often the same one
        _down = _drags = _hurries = false;
        _idle = 0f;
    }

    /// <summary>Presses where the thumb is, for a click of the mouse.</summary>
    public void StartHere()
    {
        Start(ThumbSpot.Ok, _steers, true);
        _stays = false;
        (_toX, _toY) = (_x, _y);
    }

    private void GoTo(int key)
    {
        _key = key < _at.Length ? key : -1;
        if (_lift > 0.02f) return;
        // From its rest it goes straight there, and not by way of the pad.
        for (int i = 0; i < _at.Length; i++) (_at[i], _atSpeed[i]) = (i == _key ? 1f : 0f, 0f);
    }

    /// <summary>The pointer moved: the thumb leans the same way, and further the faster it goes. In pads per second.</summary>
    public void Steer(float x, float y)
    {
        _mouseX = x;
        _mouseY = y;
        if (x == 0f && y == 0f) return;
        _idle = 0f;
        _stays = false;
        if (!_pressing) GoTo(_steers);
    }

    /// <summary>With nothing to do it goes here on the pad, slowly and without pressing. Null: it rests on the case.</summary>
    public void Stroll((float X, float Y)? to) => _strolls = to;

    /// <summary>Back to its rest. A press that has not arrived is not made.</summary>
    /// <param name="quick">The hand is asked for something else: as quickly as it goes to the pad.</param>
    public void Cancel(bool quick = false)
    {
        _hurries = quick;
        _pressing = _down = _drags = _quick = _stays = false;
        _swipe = null;
        _idle = Linger;
        _mouseX = _mouseY = 0f;
    }

    public void Reset()
    {
        _x = _y = _lift = _push = _xs = _ys = _ls = _ps = _slideX = _slideY = 0f;
        _strolls = null;
        _key = -1;
        Array.Clear(_at, 0, _at.Length);
        Array.Clear(_atSpeed, 0, _atSpeed.Length);
        Cancel();
    }

    /// <param name="keep">The key or mouse button is still held, so the thumb stays down.</param>
    /// <returns>True in the one frame in which the pad arrives at the bottom.</returns>
    public bool Update(float seconds, bool keep = false)
    {
        bool arrived = false;
        // Small steps, so that a slow frame ends in the same place as several quick ones.
        for (float left = Math.Clamp(seconds, 0f, 0.25f); left > 0f; left -= 0.004f) arrived |= Step(Math.Min(left, 0.004f), keep);
        return arrived;
    }

    private bool Step(float dt, bool keep)
    {
        bool arrived = false;
        // How far the mouse has pushed it to one side. It comes back to the middle when the mouse rests.
        float ease = 1f - MathF.Exp(-10f * dt), speed = MathF.Sqrt(_mouseX * _mouseX + _mouseY * _mouseY), lean = speed < 0.001f ? 0f : 0.85f * MathF.Tanh(speed) / speed;
        _slideX += (_mouseX * lean - _slideX) * ease;
        _slideY += (_mouseY * lean - _slideY) * ease;
        bool moved = _slideX * _slideX + _slideY * _slideY > 0.0004f, steered = !_pressing && moved;
        // Held down on the touch pad it goes along with the mouse, as when the map is dragged.
        if (_down && _swipe == null && _key >= 0 && _key == _glass && (_drags |= speed > 0.001f)) (_toX, _toY) = (_slideX, _slideY);

        bool goal = _pressing || _stays;
        float toX = goal ? _toX : _slideX, toY = goal ? _toY : _slideY;
        bool over = _pressing || _idle < Linger, strolls = !over && _strolls != null;
        if (!over) (toX, toY) = _strolls ?? (0f, 0f);
        if (strolls && _key != _glass) GoTo(_glass);
        bool quick = _quick && _pressing;
        float move = strolls ? StrollRate : quick ? QuickRate : MoveRate, near = quick ? QuickNear : Near;
        for (int i = 0; i < _at.Length; i++) Follow(ref _at[i], ref _atSpeed[i], i == _key ? 1f : 0f, quick ? QuickRate : KeyRate, dt);
        Follow(ref _lift, ref _ls, over || strolls ? 1f : 0f, quick ? QuickRate : over || _hurries && !strolls ? LiftRate : SettleRate, dt);
        Follow(ref _x, ref _xs, toX, move, dt);
        Follow(ref _y, ref _ys, toY, move, dt);

        bool there = _lift > (quick ? QuickLift : 0.86f) && (_key < 0 ? AtPad : _at[_key]) > (quick ? 0.8f : 0.95f) && (_x - toX) * (_x - toX) + (_y - toY) * (_y - toY) < near * near;
        // Steering, it lies on the pad without pressing it in.
        float push = _pressing ? there || _down ? 1f : 0f : steered && _lift > 0.86f ? 0.72f : 0f;
        Follow(ref _push, ref _ps, push, push > _push ? quick ? QuickDown : DownRate : _quick ? QuickUp : UpRate, dt);

        if (_pressing && !_down && there && _push >= (quick ? QuickArrived : Arrived)) // and not still down from the button before
        {
            _down = arrived = true;
            _held = 0f;
            if (_swipe is { } end) (_toX, _toY) = end;
        }
        else if (_down)
        {
            _held += dt;
            if (!keep && _held >= (_swipe != null ? SwipeFor : HoldFor)) _pressing = _down = false;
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
