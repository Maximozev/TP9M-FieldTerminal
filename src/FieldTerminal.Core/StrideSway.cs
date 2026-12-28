using System;

namespace FieldTerminal.Core;

/// <summary>
/// The sway of something held in both hands while moving: once to each side and a small drop with each step.
/// It is a smooth curve of its own, so the jerks of the game's arms cannot come through; the arms only set its beat.
/// How the wrists turn with it, and its size, are JoelHauser's.
/// </summary>
public sealed class StrideSway
{
    public const float Side = 0.0115f, Height = 0.0105f; // metres at a full sprint
    const float Tau = MathF.PI * 2f, SprintBeat = 1.10f, WalkBeat = 0.80f; // two steps per beat, in beats a second

    private float _time, _phase, _amount, _middle, _before;

    public float X { get; private set; }
    public float Y { get; private set; }
    /// <summary>Degrees. The wrists give a moment after the arms.</summary>
    public float Pitch { get; private set; }
    public float Yaw { get; private set; }
    public float Roll { get; private set; }

    /// <param name="effort">0 standing, 1 sprinting.</param>
    /// <param name="arms">How far one of the game's arms is in front of the other, in metres.</param>
    public void Update(float effort, float arms, float seconds)
    {
        effort = Math.Clamp(effort, 0f, 1f);
        _amount += (effort - _amount) * (1f - MathF.Exp(-5f * seconds));
        _phase = (_phase + Tau * (WalkBeat + (SprintBeat - WalkBeat) * effort) * seconds) % Tau;

        // Each time the arms pass each other in the same direction, move a little towards their beat.
        _middle += (arms - _middle) * (1f - MathF.Exp(-1.5f * seconds));
        float swing = arms - _middle;
        if (_before < 0f && swing >= 0f && effort > 0.2f)
        {
            float off = _phase > MathF.PI ? _phase - Tau : _phase;
            _nudge = -off * 0.35f;
        }
        _before = swing;
        float step = _nudge * (1f - MathF.Exp(-6f * seconds));
        _nudge -= step;
        _phase = (_phase + step + Tau) % Tau;

        // No two steps are the same, or it looks like a machine.
        _time += seconds;
        float size = _amount * (1f + 0.20f * MathF.Sin(1.3f * _time) + 0.12f * MathF.Sin(2.9f * _time));
        X = MathF.Sin(_phase) * Side * size;
        // It drops quickly when a foot lands and floats longer at the top.
        Y = -(MathF.Cos(2f * _phase) + 0.25f * MathF.Cos(4f * _phase)) / 1.25f * Height * size;
        Pitch = MathF.Cos(2f * _phase - 0.9f) * 1.7f * size;
        Yaw = MathF.Sin(_phase - 0.5f) * 2.0f * size;
        Roll = -MathF.Sin(_phase - 0.35f) * 2.6f * size;
    }

    private float _nudge;

    public void Reset() => _time = _phase = _amount = _middle = _before = _nudge = X = Y = Pitch = Yaw = Roll = 0f;
}
