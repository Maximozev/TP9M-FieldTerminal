using System;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>
/// A video filmed with the PDA in the left hand and the pistol in the right one. One hand alone cannot keep the case still: it hangs from the wrist like
/// a weight from a spring, so it trails when the view turns and swings past it, every step goes through it, and a shot knocks it up and aside.
/// </summary>
public sealed class ShakyHand
{
    // Of the swing: how often in a second, how soon it dies away, and how far it goes at most, in degrees.
    private const float Swings = 3.1f, Dies = 0.30f, Most = 11f;
    /// <summary>How fast a shot throws the case up, in degrees a second, and how much of that goes to a side.</summary>
    private const float Kick = 95f, Aside = 0.55f;

    private Vector3 _off, _speed; // degrees around the case's own axes: down, to the right, over to the left
    private Quaternion _last;
    private float _time, _step, _stride;
    private int _shots;
    private bool _known;

    /// <summary>How far it is from where the hand would like it, in degrees.</summary>
    public float Off => _off.Length();

    public void Reset() => (_known, _off, _speed, _stride) = (false, default, default, 0f);

    /// <summary>A shot from the other hand. Each goes to another side, and quick ones add up.</summary>
    public void Shot()
    {
        float side = MathF.Sin(12.9898f * ++_shots) * Aside;
        _speed += new Vector3(-Kick, Kick * side, -Kick * 0.8f * side);
    }

    /// <param name="way">Where the lens looks, without all this.</param>
    /// <param name="pace">How fast the player moves, in metres a second.</param>
    /// <returns>Where it looks.</returns>
    public Quaternion Update(Quaternion way, float pace, float seconds)
    {
        way = Quaternion.Normalize(way);
        if (!_known) (_known, _last) = (true, way);
        // What the view turned stays behind for a part.
        Quaternion turned = Quaternion.Conjugate(way) * _last;
        _last = way;
        if (turned.W < 0f) turned = Quaternion.Negate(turned);
        Vector3 left = new Vector3(turned.X, turned.Y, turned.Z) * (2f * 57.29578f);
        // More than that is not a turn, but the player was moved.
        if (left.Length() < 40f) _off += left * 0.45f;
        const float w = 2f * MathF.PI * Swings;
        int steps = Math.Clamp((int)MathF.Ceiling(seconds * 240f), 1, 60);
        float step = seconds / steps;
        for (int i = 0; i < steps; i++)
        {
            _speed += (-w * w * _off - 2f * Dies * w * _speed) * step;
            _off += _speed * step;
        }
        float far = _off.Length();
        if (far > Most) (_off, _speed) = (_off * (Most / far), _speed * 0.6f);
        // The steps: each foot knocks once, and from side to side it takes two of them. Nobody runs twice the same way.
        _time += seconds;
        _stride += (Math.Clamp(pace / 5.2f, 0f, 1.15f) - _stride) * (1f - MathF.Exp(-6f * seconds));
        _step += seconds * (1.5f + 1.6f * _stride) * 2f * MathF.PI;
        float uneven = 1f + 0.35f * MathF.Sin(1.7f * _time) * MathF.Sin(0.73f * _time + 1f), hard = _stride * (0.45f + 0.55f * _stride) * uneven;
        float knock = MathF.Sin(_step) + 0.35f * MathF.Sin(2f * _step + 0.6f);
        // And a hand that holds a thing out trembles a little.
        float a = 0.30f * (MathF.Sin(6.1f * _time) + 0.6f * MathF.Sin(14.3f * _time + 2f)), b = 0.28f * (MathF.Sin(4.7f * _time + 1f) + 0.6f * MathF.Sin(11.9f * _time));
        Vector3 all = _off + new Vector3(3.4f * hard * knock + a, 2.6f * hard * MathF.Sin(0.5f * _step + 0.8f) + b, 4.2f * hard * MathF.Sin(0.5f * _step) + 0.5f * b);
        float angle = all.Length();
        return angle < 0.0001f ? way : Quaternion.Normalize(way * Quaternion.CreateFromAxisAngle(all / angle, angle / 57.29578f));
    }
}
