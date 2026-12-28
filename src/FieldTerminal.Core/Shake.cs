using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>
/// What the water on the PDA feels: its weight, and every jolt of the hands, a step or a sudden turn. Without a jolt it is
/// a vector of length 1 straight down.
/// </summary>
public sealed class Shake
{
    private const float Weight = 9.81f, Most = 1.4f;
    private Vector3 _at, _speed, _jolt;
    private bool _known;

    /// <param name="at">Where the PDA is in the world.</param>
    public Vector3 Update(Vector3 at, float seconds)
    {
        if (seconds <= 0.0001f) return -Vector3.UnitY - _jolt;
        Vector3 way = at - _at;
        _at = at;
        // The first time, or the player was moved to another place.
        if (!_known || way.LengthSquared() > 1f) { (_known, _speed, _jolt) = (true, default, default); return -Vector3.UnitY; }
        Vector3 speed = Vector3.Lerp(_speed, way / seconds, 1f - MathF.Exp(-seconds / 0.06f)), jolt = (speed - _speed) / (seconds * Weight);
        _speed = speed;
        _jolt = Vector3.Lerp(_jolt, jolt, 1f - MathF.Exp(-seconds / 0.05f));
        if (_jolt.Length() is > Most and var far) _jolt *= Most / far;
        return -Vector3.UnitY - _jolt;
    }

    public void Reset() => (_known, _speed, _jolt) = (false, default, default);
}
