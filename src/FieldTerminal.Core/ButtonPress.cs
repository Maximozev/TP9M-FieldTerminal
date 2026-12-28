using System;

namespace FieldTerminal.Core;

/// <summary>What a thumb can press: the power button on the left, the pad and its middle on the right.</summary>
public enum ThumbSpot { Power, Ok, Up, Down, Left, Right }

/// <summary>
/// One thumb pressing buttons: it lifts off its rest and moves over the button, goes down, and comes back. When the
/// next press comes soon it stays over the pad instead of travelling back each time.
/// </summary>
public sealed class ButtonPress
{
    // Seconds at normal speed.
    public const float Reach = 0.18f, Down = 0.07f, Hold = 0.06f, Up = 0.08f, Linger = 0.35f, Leave = 0.26f;

    /// <summary>The last part of the way down, where the button moves with the thumb.</summary>
    private const float Touch = 0.88f;

    private enum Step { Idle, Reaching, Pressing, Holding, Rising, Lingering, Leaving }

    private Step _step;
    private float _hover, _press, _wait;
    private ThumbSpot? _next;

    public ThumbSpot Spot { get; private set; }

    /// <summary>0: the thumb rests on the case, 1: it is over the button.</summary>
    public float Hover => Smooth(_hover);
    /// <summary>0: over the button, 1: the button is all the way down.</summary>
    public float Press => Smooth(_press);
    /// <summary>How far the button itself is down, 0 to 1.</summary>
    public float Depth => Math.Clamp((Press - Touch) / (1f - Touch), 0f, 1f);

    public bool IsIdle => _step == Step.Idle;
    /// <summary>The button is down right now.</summary>
    public bool IsDown => _step == Step.Holding;
    /// <summary>A press was asked for and has not arrived yet.</summary>
    public bool IsOnItsWay => _step is Step.Reaching or Step.Pressing || _next != null;

    public void Start(ThumbSpot spot)
    {
        // Another button only once the thumb is up: otherwise it would jump there.
        if (_press > 0f) { _next = spot; return; }
        _next = null;
        Spot = spot;
        _step = Step.Reaching;
    }

    /// <summary>Not needed any more. A button that is not down yet stays untouched.</summary>
    public void Cancel()
    {
        _next = null;
        if (_step is Step.Idle or Step.Leaving) return;
        _wait = Linger; // straight back, no waiting for more
        _step = _press > 0f ? Step.Rising : Step.Leaving;
    }

    public void Reset()
    {
        _step = Step.Idle;
        _hover = _press = _wait = 0f;
        _next = null;
    }

    /// <param name="keep">The key is still held, so the thumb stays down.</param>
    /// <param name="speed">1 is calm.</param>
    /// <returns>True in the one frame in which the button arrives at the bottom.</returns>
    public bool Update(float seconds, bool keep = false, float speed = 1f)
    {
        float dt = Math.Max(0f, seconds) * speed;
        switch (_step)
        {
            case Step.Reaching:
                _hover = Math.Min(1f, _hover + dt / Reach);
                if (_hover >= 1f) _step = Step.Pressing;
                break;
            case Step.Pressing:
                _press = Math.Min(1f, _press + dt / Down);
                if (_press < 1f) break;
                _step = Step.Holding;
                _wait = 0f;
                return true;
            case Step.Holding:
                _wait += dt;
                if (_next == null && (keep || _wait < Hold)) break;
                _step = Step.Rising;
                _wait = 0f;
                break;
            case Step.Rising:
                _press = Math.Max(0f, _press - dt / Up);
                if (_press > 0f) break;
                if (_next is { } next) Start(next); else _step = Step.Lingering;
                break;
            case Step.Lingering:
                _wait += dt;
                if (_wait >= Linger) _step = Step.Leaving;
                break;
            case Step.Leaving:
                _hover = Math.Max(0f, _hover - dt / Leave);
                if (_hover <= 0f) { _step = Step.Idle; _wait = 0f; }
                break;
        }
        return false;
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
