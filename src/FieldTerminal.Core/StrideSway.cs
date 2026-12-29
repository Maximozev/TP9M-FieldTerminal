using System;

namespace FieldTerminal.Core;

/// <summary>
/// The sway of something held in both hands while moving: once to each side and a small drop with each step.
/// It is a smooth curve of its own, so no jerk of the game's body can come through; the legs set its beat. In time with them
/// the player walks. Out of time, the same movement looks as if the player glides.
/// </summary>
public sealed class StrideSway
{
    public const float Side = 0.0110f, Height = 0.0068f; // metres at a full sprint
    const float Tau = MathF.PI * 2f, SprintBeat = 1.40f, WalkBeat = 0.85f; // two steps per beat, in beats a second. Only until the legs have shown theirs
    const float LeastStride = 0.025f; // legs that are apart by less, in metres, do not walk

    private float _time, _phase, _amount, _before, _widest, _since = 10f, _beat, _nudge;

    public float X { get; private set; }
    public float Y { get; private set; }
    /// <summary>Degrees. The wrists give a moment after the arms.</summary>
    public float Pitch { get; private set; }
    public float Yaw { get; private set; }
    public float Roll { get; private set; }
    /// <summary>For the log: steps in a second, and how far the sway was from the legs at the last one, in parts of a step.</summary>
    public float Steps => _beat * 2f;
    public float Off { get; private set; }

    /// <param name="effort">0 standing, 1 sprinting.</param>
    /// <param name="legs">How far the left leg is in front of the right one, in metres. 0: not known.</param>
    public void Update(float effort, float legs, float seconds)
    {
        effort = Math.Clamp(effort, 0f, 1f);
        _amount += (effort - _amount) * (1f - MathF.Exp(-5f * seconds));
        float usual = WalkBeat + (SprintBeat - WalkBeat) * Math.Clamp((effort - 0.4f) / 0.6f, 0f, 1f);
        if (_beat <= 0f || _since > 0.9f) _beat += (usual - _beat) * (_beat <= 0f ? 1f : 1f - MathF.Exp(-3f * seconds));
        _since += seconds;
        _widest = MathF.Max(_widest, MathF.Abs(legs));

        // The legs pass each other, once in every step. The left one goes ahead: the body is over the right foot then, and at its highest.
        if (effort > 0.1f && _widest > LeastStride && (_before < 0f && legs >= 0f || _before > 0f && legs <= 0f))
        {
            float part = seconds > 0f && legs != _before ? seconds * MathF.Abs(legs / (legs - _before)) : 0f, step = _since - part; // that much of this frame was after it
            if (step is > 0.2f and < 0.9f) _beat += (0.5f / step - _beat) * 0.6f;
            float off = ((_before < 0f ? 0.25f : 0.75f) * Tau - (_phase + Tau * _beat * (seconds - part))) % Tau;
            if (off > MathF.PI) off -= Tau; else if (off < -MathF.PI) off += Tau;
            Off = off / MathF.PI;
            // Nothing is seen of it yet, so it can begin in time.
            if (_amount < 0.12f) (_phase, _nudge) = (_phase + off, 0f);
            else _nudge = off * 0.8f;
            (_since, _widest) = (part, 0f);
        }
        if (legs != 0f) _before = legs;

        // It catches up or waits a little, and never goes backwards.
        float goes = Tau * _beat * seconds, more = Math.Clamp(_nudge * (1f - MathF.Exp(-8f * seconds)), -0.6f * goes, 0.8f * goes);
        _nudge -= more;
        _phase = ((_phase + goes + more) % Tau + Tau) % Tau;

        // No two steps are the same, or it looks like a machine.
        _time += seconds;
        float size = _amount * (1f + 0.14f * MathF.Sin(1.3f * _time) + 0.08f * MathF.Sin(2.9f * _time));
        X = MathF.Sin(_phase) * Side * size;
        // It drops a little quicker when a foot lands and floats longer at the top. Only a little: legs go up to three steps a second, and any more of it bounces.
        Y = -(MathF.Cos(2f * _phase) + 0.08f * MathF.Cos(4f * _phase)) / 1.08f * Height * size;
        Pitch = MathF.Cos(2f * _phase - 0.9f) * 0.9f * size;
        Yaw = MathF.Sin(_phase - 0.5f) * 1.7f * size;
        Roll = -MathF.Sin(_phase - 0.35f) * 2.2f * size;
    }

    public void Reset() => (_time, _phase, _amount, _before, _widest, _since, _beat, _nudge, X, Y, Pitch, Yaw, Roll, Off) = (0f, 0f, 0f, 0f, 0f, 10f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
}
