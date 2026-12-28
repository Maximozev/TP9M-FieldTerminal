using System;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>
/// The stabilizer for videos. The camera follows the view like one on a gimbal: what the hands, the breath and the steps do is held back, and a turn is followed the
/// quicker the farther it has got ahead, so the picture never lags far behind and comes to rest softly.
/// By JoelHauser.</summary>
public sealed class SteadyView
{
    // How quickly it follows when it is nearly there, per second, and from which distance on it hurries: degrees and metres.
    private const float SoftHeight = 0.04f, MostHeight = 0.06f, Eases = 0.35f;
    private static (float Rate, float Soft) Strength(PdaSteady how) => how == PdaSteady.Strong ? (1.3f, 2.4f) : (2.6f, 1.5f);

    private Quaternion _firstWay, _way;
    private Vector3 _hand;
    private float _firstHeight, _height, _part;
    private PdaSteady _last = PdaSteady.On;
    private bool _known;

    /// <summary>The next picture begins where the view is.</summary>
    public void Reset() => (_known, _part) = (false, 0f);

    /// <param name="eyes">Where the player's eyes are.</param>
    /// <param name="at">Where the lens is.</param>
    /// <param name="way">Where it looks.</param>
    /// <param name="zoom">The closer the picture, the less it may lag behind.</param>
    /// <returns>Where the camera is and where it looks.</returns>
    public (Vector3 At, Quaternion Way) Update(PdaSteady how, Vector3 eyes, Vector3 at, Quaternion way, float zoom, float seconds)
    {
        way = Quaternion.Normalize(way);
        Vector3 hand = Vector3.Transform(at - eyes, Quaternion.Conjugate(way));
        // At the beginning, or the player was moved to another place.
        if (!_known || MathF.Abs(eyes.Y - _height) > 1.5f) (_known, _firstWay, _way, _hand, _firstHeight, _height) = (true, way, way, hand, eyes.Y, eyes.Y);
        // Switched on or off in the middle of a video it does not jump.
        _part = Math.Clamp(_part + (how == PdaSteady.Off ? -seconds : seconds) / Eases, 0f, 1f);
        if (how != PdaSteady.Off) _last = how;
        if (_part <= 0f) { Reset(); return (at, way); }
        (float rate, float soft) = Strength(_last);
        soft /= MathF.Sqrt(Math.Max(1f, zoom));
        // Twice, one after the other: that takes far more of a shake away than once. In small steps, or it would depend on the frame rate.
        int steps = Math.Clamp((int)MathF.Ceiling(seconds * 240f), 1, 60);
        float step = seconds / steps;
        for (int i = 0; i < steps; i++)
        {
            float share = Share(rate, Angle(_way, way) / soft, step);
            _firstWay = Quaternion.Normalize(Quaternion.Slerp(_firstWay, way, share));
            _way = Quaternion.Normalize(Quaternion.Slerp(_way, _firstWay, share));
            share = Share(rate, (_height - eyes.Y) / SoftHeight, step);
            _firstHeight += (eyes.Y - _firstHeight) * share;
            _height += (_firstHeight - _height) * share;
            _hand += (hand - _hand) * (1f - MathF.Exp(-rate * step));
        }
        // Not any farther up or down, or the case would be in the picture.
        _height = eyes.Y + Math.Clamp(_height - eyes.Y, -MostHeight, MostHeight);
        float part = _part * _part * (3f - 2f * _part);
        Quaternion steady = Quaternion.Normalize(Quaternion.Slerp(way, _way, part));
        return (eyes + Vector3.Transform(Vector3.Lerp(hand, _hand, part), steady) + Vector3.UnitY * ((_height - eyes.Y) * part), steady);
    }

    private static float Share(float rate, float off, float seconds) => 1f - MathF.Exp(-rate * (1f + MathF.Pow(MathF.Abs(off), 1.2f)) * seconds);

    /// <summary>In degrees. By the sine, because the cosine cannot tell small angles apart.</summary>
    public static float Angle(Quaternion a, Quaternion b)
    {
        Quaternion between = Quaternion.Conjugate(a) * b;
        return 2f * (float)Math.Asin(Math.Min(1f, new Vector3(between.X, between.Y, between.Z).Length())) * 57.29578f;
    }
}
