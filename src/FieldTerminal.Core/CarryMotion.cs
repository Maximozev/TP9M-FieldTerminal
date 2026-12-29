using System;

namespace FieldTerminal.Core;

/// <summary>
/// Everything the player's body does to a PDA held in front of it: steps, starting and stopping, stepping aside, turning,
/// jumping, landing, crouching, running and breathing. One small pose, to be added to the way it is held.
/// </summary>
public sealed class CarryMotion
{
    /// <summary>What the body does right now, as the player sees it: metres and degrees a second.</summary>
    /// <param name="Effort">0 standing, 1 sprinting. Only with both hands: a gun arm brings its own steps.</param>
    /// <param name="Run">0 to 1: how far into a sprint, with both hands on it.</param>
    /// <param name="Legs">How far the left leg is in front of the right one, in metres. They set the beat.</param>
    public readonly record struct Body(float Turn, float Raise, float Side, float Ahead, float Rise, float Effort, float Run, float Legs);

    private const float Calms = 3.5f; // how soon a steady walk no longer pushes the PDA back
    private readonly StrideSway _steps = new();
    private readonly TurnSway _heft = new();
    private Spring _ahead, _rise;
    private float _aheadUsual, _riseUsual, _time;

    public Pose Now { get; private set; }
    public StrideSway Steps => _steps;

    public void Update(in Body body, float seconds)
    {
        seconds = Math.Clamp(seconds, 0f, 0.1f);
        _steps.Update(body.Effort, body.Legs, seconds);
        _heft.Update(body.Turn, body.Raise, body.Side, seconds);

        // Setting off leaves it behind, stopping lets it swing on. The same up and down, for jumps, crouching and stairs.
        float usual = 1f - MathF.Exp(-Calms * seconds), rise = MathF.Abs(body.Rise) > 12f ? 0f : body.Rise;
        _aheadUsual += (body.Ahead - _aheadUsual) * usual;
        _riseUsual += (rise - _riseUsual) * usual;
        _ahead.Update(-MathF.Tanh((body.Ahead - _aheadUsual) / 2f), 9f, 0.5f, seconds);
        _rise.Update(-MathF.Tanh((rise - _riseUsual) / 1.8f), 11f, 0.45f, seconds);

        // Breathing, and hands that are never quite still.
        _time += seconds;
        float breath = MathF.Sin(1.7f * _time), drift = MathF.Sin(0.83f * _time) + 0.5f * MathF.Sin(1.37f * _time + 1f), run = body.Run;
        Now = new Pose(
            X: _steps.X + _heft.X + 0.0010f * drift,
            Y: _steps.Y + _heft.Y + 0.030f * _rise.At + 0.0018f * breath - 0.034f * run,
            Z: 0.020f * _ahead.At + 0.0008f * drift - 0.010f * run,
            Pitch: _steps.Pitch + _heft.Pitch - 5f * _ahead.At + 7f * _rise.At + 0.35f * MathF.Sin(1.7f * _time - 0.7f) + 9f * run,
            Yaw: _steps.Yaw + _heft.Yaw + 0.30f * drift,
            Roll: _steps.Roll + _heft.Roll + 0.35f * MathF.Sin(0.71f * _time) - 4f * run,
            HandAngle: 0f, Grip: 0f, Weight: 0f, Away: 0f);
    }

    public void Reset()
    {
        _steps.Reset();
        _heft.Reset();
        (_ahead, _rise, _aheadUsual, _riseUsual, _time, Now) = (default, default, 0f, 0f, 0f, default);
    }
}

/// <summary>Something with weight on a spring, the same at every frame rate.</summary>
internal struct Spring
{
    private float _speed;
    public float At { get; private set; }

    /// <param name="rate">How stiffly it is held.</param>
    /// <param name="calm">How soon it stops swinging: 1 would never go past the middle.</param>
    public void Update(float to, float rate, float calm, float seconds)
    {
        for (float left = seconds; left > 0f; left -= 0.004f)
        {
            float dt = Math.Min(left, 0.004f);
            _speed += (rate * rate * (to - At) - 2f * calm * rate * _speed) * dt;
            At += _speed * dt;
        }
    }
}
