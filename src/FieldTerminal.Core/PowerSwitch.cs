using System;

namespace FieldTerminal.Core;

public enum ScreenState { Dark, Starting, On, Stopping }

/// <summary>
/// The power button under the left thumb, and what the screen does after it. The thumb turns the PDA on while it
/// comes up and off before it goes down. It only ever changes at the moment the button is really down, so turning
/// back half way neither skips a press nor leaves the screen lit when it is put away.
/// </summary>
public sealed class PowerSwitch
{
    /// <summary>It only unlocks: the page is there as soon as the light behind it is on.</summary>
    public const float StartSeconds = 0.12f, StopSeconds = 0.14f;

    private readonly ButtonPress _thumb = new();

    public ButtonPress Thumb => _thumb;
    public ScreenState State { get; private set; }
    /// <summary>Seconds since the state changed.</summary>
    public float Since { get; private set; }
    /// <summary>How far starting or stopping has come, 0 to 1.</summary>
    public float Progress => State switch
    {
        ScreenState.Starting => Math.Clamp(Since / StartSeconds, 0f, 1f),
        ScreenState.Stopping => Math.Clamp(Since / StopSeconds, 0f, 1f),
        ScreenState.On => 1f,
        _ => 0f,
    };
    public bool IsLit => State is ScreenState.Starting or ScreenState.On;

    /// <param name="wanted">The PDA is out or on its way out.</param>
    /// <param name="inReach">The left hand holds the PDA, and it is high enough to be seen.</param>
    /// <returns>True in the frame in which the button goes down.</returns>
    public bool Update(float seconds, bool wanted, bool inReach, float speed = 1f)
    {
        Since += seconds;
        if (State == ScreenState.Starting && Since >= StartSeconds) Enter(ScreenState.On);
        else if (State == ScreenState.Stopping && Since >= StopSeconds) Enter(ScreenState.Dark);

        if (wanted == IsLit) { if (_thumb.IsOnItsWay) _thumb.Cancel(); }
        else if (!inReach) _thumb.Cancel();
        else if (!_thumb.IsOnItsWay && !_thumb.IsDown) _thumb.Start(ThumbSpot.Power);

        if (!_thumb.Update(seconds, false, speed)) return false;
        Enter(IsLit ? ScreenState.Stopping : ScreenState.Starting);
        return true;
    }

    public void Reset()
    {
        _thumb.Reset();
        Enter(ScreenState.Dark);
    }

    /// <summary>It was never switched off, and is on when it comes out again.</summary>
    public void StayOn()
    {
        _thumb.Reset();
        Enter(ScreenState.On);
    }

    /// <summary>Dark at once: there is nothing left to run on.</summary>
    public void Cut() => Enter(ScreenState.Dark);

    private void Enter(ScreenState state)
    {
        State = state;
        Since = 0f;
    }
}
