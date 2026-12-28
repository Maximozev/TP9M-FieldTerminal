using System;

namespace FieldTerminal.Core;

/// <summary>
/// When the screen has to be drawn again. Drawing it costs the game time, so a page on which nothing happens is left
/// as it is, a live map moves on 30 times a second, and only what the player does is drawn as quickly as the eye can follow.
/// </summary>
public sealed class ScreenRefresh
{
    public const float Quick = 1f / 75f, Live = 1f / 30f, Idle = 0.5f;
    private float _since = Idle;
    private bool _changed = true;
    private int _fresh;

    /// <summary>The picture is new, or was a moment ago.</summary>
    public bool IsFresh => _fresh > 0;

    /// <summary>The next step draws in any case.</summary>
    public void Reset() => (_since, _changed) = (Idle, true);

    /// <summary>Every frame. True: draw it in this one.</summary>
    /// <param name="changed">Something on the page moves. It is remembered until it has been drawn.</param>
    /// <param name="live">The page shows something that goes on by itself.</param>
    public bool Step(bool changed, bool live, float seconds)
    {
        _changed |= changed;
        _since += seconds;
        if (_fresh > 0) _fresh--;
        float wait = _changed ? Quick : live ? Live : Idle;
        if (_since < wait) return false;
        // What is left over counts for the next picture, so the rate is right on average.
        _since = _since < 2f * wait ? _since - wait : 0f;
        if (_changed) _fresh = 3;
        _changed = false;
        return true;
    }
}
