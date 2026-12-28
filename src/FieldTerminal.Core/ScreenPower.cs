using System;

namespace FieldTerminal.Core;

public enum ScreenShows { Dark, WhyDark, Starting, Page }

/// <summary>
/// The power button under the left thumb, and what the screen does after it. The thumb turns the PDA on while it comes
/// up. It starts slowly the first time in a raid and after it was without power, and is there at once otherwise.
/// </summary>
public sealed class ScreenPower
{
    public const float PressSeconds = 0.65f, Down = 0.50f, StartSeconds = 2.2f, MostStartSeconds = 10f, WhySeconds = 1.8f;

    private const float OffFaster = 1.7f;

    private bool _asked = true, _wasWithout = true;
    private float _since, _starts = StartSeconds;

    public ScreenShows Shows { get; private set; }

    /// <summary>0: the thumb rests. Up to 1 through one press.</summary>
    public float Press { get; private set; }

    /// <summary>How far starting has come, 0 to 1.</summary>
    public float Started => Shows == ScreenShows.Starting ? Math.Clamp(_since / _starts, 0f, 1f) : 0f;

    /// <summary>The battery is only used while there is a picture that needs it.</summary>
    public bool Uses => Shows is ScreenShows.Starting or ScreenShows.Page;

    /// <summary>The thumb presses the button to switch it off, before the PDA goes away.</summary>
    public bool IsSwitchingOff { get; private set; }

    /// <summary>One more press, a quick one. The screen goes dark when the button is down. By JoelHauser.</summary>
    public void SwitchOff() => (IsSwitchingOff, Press) = (true, 0.0001f);

    /// <summary>The PDA went back to the belt: dark, and the button is pressed again next time.</summary>
    public void Off()
    {
        Enter(ScreenShows.Dark);
        Press = 0f;
        _asked = true;
        IsSwitchingOff = false;
    }

    /// <summary>Another raid.</summary>
    public void Reset()
    {
        Off();
        _wasWithout = true;
    }

    /// <summary>Another battery is inside: the PDA starts again.</summary>
    public void Restart()
    {
        if (Uses) Off();
        _wasWithout = true;
    }

    /// <summary>A key was pressed while the screen is dark.</summary>
    public void Ask() { if (Shows == ScreenShows.Dark) _asked = true; }

    /// <param name="startSeconds">How long the first start in a raid takes. 0: the page is there at once.</param>
    /// <param name="inReach">The left hand holds the PDA, and it can be seen.</param>
    /// <returns>True in the frame in which the button goes down.</returns>
    public bool Step(float seconds, bool inReach, bool hasPower, float startSeconds)
    {
        _since += seconds;
        if (IsSwitchingOff)
        {
            float was = Press;
            Press += seconds * OffFaster / PressSeconds;
            if (!inReach || Press >= 1f) (Press, IsSwitchingOff) = (0f, false);
            if (Shows == ScreenShows.Dark || was >= Down || IsSwitchingOff && Press < Down) return false;
            Enter(ScreenShows.Dark);
            _asked = false;
            return true;
        }
        if (!hasPower)
        {
            _wasWithout = true;
            if (Uses) Enter(ScreenShows.WhyDark);
        }
        if (Shows == ScreenShows.WhyDark && _since >= WhySeconds) Enter(ScreenShows.Dark);
        if (Shows == ScreenShows.Starting && _since >= _starts) Enter(ScreenShows.Page);
        if (hasPower && _wasWithout && !Uses) _asked = true; // a new battery

        if (Press <= 0f && _asked && inReach && !Uses) Press = 0.0001f;
        if (Press <= 0f) return false;
        if (!inReach) { Press = 0f; return false; }
        float before = Press;
        Press += seconds / PressSeconds;
        bool down = before < Down && Press >= Down;
        if (Press >= 1f) Press = 0f;
        if (!down) return false;

        _asked = false;
        if (!hasPower) Enter(ScreenShows.WhyDark);
        else
        {
            _starts = Math.Min(startSeconds, MostStartSeconds);
            Enter(_wasWithout && startSeconds > 0f ? ScreenShows.Starting : ScreenShows.Page);
            _wasWithout = false;
        }
        return true;
    }

    private void Enter(ScreenShows shows)
    {
        Shows = shows;
        _since = 0f;
    }
}
