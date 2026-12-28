using System;

namespace FieldTerminal.Core;

/// <summary>
/// The game moves the player's left hand itself: to a door, a key, a container, something on the ground, or for a gesture.
/// This says for how long that hand is needed. It ends as soon as the hand is on its way back, so that it goes straight to
/// the PDA, and after a while in any case, so that the PDA can never stay away because the game got stuck.
/// </summary>
public sealed class Reach
{
    /// <summary>The longest one of the game, a key in a lock, takes 2.9 s.</summary>
    public const float Longest = 5f;
    // How much of the game's arm shows, 0 to 1: it really is out, and it is so far on its way back.
    private const float Out = 0.5f, Returns = 0.62f;

    private enum Step { Idle, Out, Back, GivenUp }

    private Step _step;
    private float _most, _least;

    /// <summary>The left hand is needed.</summary>
    public bool IsOn => _step == Step.Out;
    /// <summary>It never ended, so the PDA does not wait for it any longer.</summary>
    public bool GaveUp => _step == Step.GivenUp;
    /// <summary>How long it has been needed, or was the last time.</summary>
    public float Seconds { get; private set; }

    /// <param name="playing">The game plays such a movement.</param>
    /// <param name="shown">How much of the game's own left arm is to be seen, 0 to 1.</param>
    /// <returns>True in the frame in which it begins or ends.</returns>
    public bool Update(float seconds, bool playing, float shown)
    {
        bool before = IsOn;
        if (!playing) _step = Step.Idle;
        else switch (_step)
        {
            case Step.Idle: Begin(); break;
            case Step.Out:
                Seconds += seconds;
                _most = Math.Max(_most, shown);
                if (Seconds >= Longest) _step = Step.GivenUp;
                else if (_most > Out && shown < _most * Returns) (_step, _least) = (Step.Back, shown);
                break;
            case Step.Back:
                _least = Math.Min(_least, shown);
                if (shown > Out && shown > _least + 0.3f) Begin(); // the next one, before the last one has ended
                break;
        }
        return before != IsOn;
    }

    public void Reset() => _step = Step.Idle;

    private void Begin()
    {
        _step = Step.Out;
        Seconds = _most = 0f;
    }
}
