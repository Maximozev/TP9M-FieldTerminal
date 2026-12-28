using System;

namespace FieldTerminal.Core;

/// <summary>
/// The PDA and the arms have weight: when the view turns they stay behind, tilt, and swing a little past the middle
/// once it stops. Stepping sideways does the same, only less. By JoelHauser.
/// </summary>
public sealed class TurnSway
{
    private const float Rate = 10f, Calm = 0.5f;
    private Spring _side, _up;

    /// <summary>Metres to the right and up, and degrees.</summary>
    public float X => _side.At * 0.026f;
    public float Y => _up.At * 0.018f;
    public float Yaw => _side.At * 6f;
    public float Roll => _side.At * 6.5f;
    public float Pitch => -_up.At * 4.5f;

    /// <param name="turn">How fast the view turns to the right, in degrees a second.</param>
    /// <param name="raise">How fast it turns up.</param>
    /// <param name="stride">How fast the player moves to the right, in metres a second.</param>
    public void Update(float turn, float raise, float stride, float seconds)
    {
        // The faster, the further, but never out of the hands.
        _side.Update(-MathF.Tanh(turn / 150f + stride / 5f), Rate, Calm, seconds);
        _up.Update(-MathF.Tanh(raise / 150f), Rate, Calm, seconds);
    }

    public void Reset() => _side = _up = default;
}
