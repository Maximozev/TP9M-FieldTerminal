using System;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>
/// Keeps the PDA out of the way of the handgun and the hand and arm that hold it, wherever this gun is held and wherever it swings. It moves to the left by
/// what is really missing, stays there between two steps instead of swinging along, and comes back calmly when there is room again.
/// </summary>
public sealed class GunClearance
{
    /// <summary>So much air is left between the two.</summary>
    public const float Gap = 0.025f;
    /// <summary>The furthest it ever moves, in metres.</summary>
    public const float Most = 0.15f;
    /// <summary>The same on its way down past the gun, where nothing has to be read any more.</summary>
    public const float MostDown = 0.24f;
    private static readonly Vector3 Spare = new(0.02f); // the way down is not quite a straight one
    private const float Soft = 0.03f; // what passes above or below by less than this already counts a little
    private const float Small = 0.07f, Waits = 0.8f; // so much is kept from one step to the next, and for so long after the last one

    private float _room, _speed, _since;

    /// <summary>How far to move the PDA to the right, so 0 or less.</summary>
    public float Now { get; private set; }
    /// <summary>What was missing in the last frame, without the smoothing.</summary>
    public float Needed { get; private set; }

    /// <summary>One ball of the gun or the arm, in the player's view: metres to the right, up and forward.</summary>
    public readonly record struct Ball(Vector3 At, float Radius);

    /// <summary>How far the case has to go to the left for this ball not to touch it.</summary>
    /// <param name="size">Width, height and depth of the case.</param>
    public static float Missing(Ball ball, Vector3 device, Quaternion turned, Vector3 size)
    {
        Vector3 p = Vector3.Transform(ball.At - device, Quaternion.Conjugate(turned));
        float up = MathF.Max(0f, MathF.Abs(p.Y) - size.Y / 2f), deep = MathF.Max(0f, MathF.Abs(p.Z) - size.Z / 2f);
        float past = MathF.Sqrt(up * up + deep * deep), reach = ball.Radius + Gap;
        if (past >= reach + Soft) return 0f;
        float near = Math.Clamp((reach + Soft - past) / Soft, 0f, 1f);
        return MathF.Max(0f, size.X / 2f + MathF.Sqrt(MathF.Max(0f, reach * reach - past * past)) - p.X) * near * near * (3f - 2f * near);
    }

    /// <param name="device">Where the middle of the case would be without this.</param>
    /// <param name="walks">The next step brings the gun back, so what was needed stays.</param>
    /// <param name="counts">0: the gun is on its way somewhere and does not count, 1: it does.</param>
    /// <param name="to">It is about to go there, so all of that way has to be free. Null: it stays.</param>
    /// <param name="lies">How it is turned there.</param>
    public float Update(Ball[] gun, int balls, Vector3 device, Quaternion turned, Vector3 size, bool walks, float counts, float seconds, Vector3? to = null, Quaternion lies = default)
    {
        seconds = Math.Clamp(seconds, 0f, 0.1f);
        float missing = 0f;
        int steps = to == null ? 0 : 6;
        for (int s = 0; s <= steps; s++)
        {
            Vector3 at = to is { } end ? Vector3.Lerp(device, end, (float)s / steps) : device;
            Quaternion turns = to == null ? turned : Quaternion.Slerp(turned, lies, (float)s / steps);
            for (int i = 0; i < balls; i++) missing = MathF.Max(missing, Missing(gun[i], at, turns, s == 0 ? size : size + Spare));
        }
        Needed = -MathF.Min(missing, to == null ? Most : MostDown) * counts;
        if (to != null) _since = 0f; // it does not come back on its way

        if (Needed <= _room + 0.002f) { _room = MathF.Min(_room, Needed); _since = 0f; }
        else
        {
            // A step takes it away for a moment and brings it back, so a little room is kept. After a wide swing it comes back soon.
            if (!walks) _since += seconds;
            float wide = Math.Clamp((-_room - Small) / 0.05f, 0f, 1f);
            if (_since > Waits || wide > 0f) _room += (Needed - _room) * (1f - MathF.Exp(-(0.8f + 3.2f * wide) * seconds));
        }

        // As something with weight: the more is missing right now the quicker, but never in a jump.
        float behind = Math.Clamp((Now - _room) / 0.05f, 0f, 1f), rate = _room > Now ? 4.5f : 8f + 12f * behind;
        for (float left = seconds; left > 0f; left -= 0.004f)
        {
            float dt = MathF.Min(left, 0.004f);
            _speed += (rate * rate * (_room - Now) - 2f * rate * _speed) * dt;
            Now += _speed * dt;
        }
        return Now;
    }

    public void Reset() => (_room, _speed, _since, Now, Needed) = (0f, 0f, 0f, 0f, 0f);
}

/// <summary>
/// Says when a gun has come to rest in the hand, wherever this one is held. While it is drawn, reloaded or looked at it goes all over the view, and the PDA must not follow.
/// </summary>
public sealed class GunRest
{
    private const float Still = 0.025f, For = 0.25f, AtLast = 1.3f, Fades = 0.35f;
    private Vector3 _calm;
    private float _quiet, _time;
    private bool _known, _rests;

    /// <summary>0: on its way, 1: at rest. Once there, walking and turning do not change it.</summary>
    public float Now { get; private set; }

    /// <param name="held">It is up beside the PDA, and nothing is being done with it.</param>
    public void Update(Vector3 wrist, bool held, float seconds)
    {
        if (!_known || !held) { (_known, _calm) = (true, wrist); _quiet = _time = 0f; _rests = false; }
        if (held && !_rests)
        {
            _time += seconds;
            _calm += (wrist - _calm) * (1f - MathF.Exp(-7f * seconds));
            _quiet = Vector3.Distance(wrist, _calm) < Still ? _quiet + seconds : 0f;
            _rests = _quiet >= For || _time >= AtLast;
        }
        Now = Math.Clamp(Now + (_rests ? seconds : -seconds) / Fades, 0f, 1f);
    }

    public void Reset() => (_known, _rests, _quiet, _time, Now) = (false, false, 0f, 0f, 0f);
}
