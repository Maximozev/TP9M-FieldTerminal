using System;

namespace FieldTerminal.Core;

/// <summary>Where the glove lies on the glass: a line from the heel of the hand to the fingertips, and how far it reaches to each side of it.</summary>
public readonly record struct Glove(float HeelX, float HeelY, float TipX, float TipY, float Reach)
{
    public bool Covers(float x, float y)
    {
        float wide = TipX - HeelX, high = TipY - HeelY, along = Math.Clamp(((x - HeelX) * wide + (y - HeelY) * high) / Math.Max(1e-9f, wide * wide + high * high), 0f, 1f);
        float dx = x - HeelX - wide * along, dy = y - HeelY - high * along;
        return dx * dx + dy * dy <= Reach * Reach;
    }

    /// <summary>It is behind the front edge of a hand that goes to the left. The edge is thought to go on past the heel and the fingertips.</summary>
    public bool HasPassed(float x, float y)
    {
        float wide = TipX - HeelX, high = MathF.Max(0.01f, TipY - HeelY);
        return x > HeelX + (y - HeelY) * wide / high - Reach * MathF.Sqrt(1f + wide * wide / (high * high));
    }

    public Glove Moved(float x, float y) => new(HeelX + x, HeelY + y, TipX + x, TipY + y, Reach);
}

/// <summary>The ways to wipe. Each is one sweep from right to left.</summary>
public enum WipeStyle
{
    /// <summary>The whole palm, straight across.</summary>
    Sweep,
    /// <summary>In an arc, from the upper right to the lower left.</summary>
    Slant,
    /// <summary>Quicker, with less weight on it and the fingers ahead: for a few drops.</summary>
    Light,
}

/// <summary>
/// The right hand lets go and sinks out of view, turns there, comes up from below with the palm to the glass and wipes it once, from right
/// to left, like a windscreen wiper. Then it sinks again and takes hold. It is one movement: nothing in it starts, stops or turns with a
/// jerk. The places are the wrist's, in metres from the PDA's middle as the player sees it, and were fitted on the game's arm rig
/// (.work/wipefit.py): nothing bends further than a real arm, and neither fingers nor sleeve go through the case or the left hand.
/// </summary>
/// <param name="seed">0: another choice every time.</param>
public sealed class WipeMotion(int seed = 0)
{
    /// <summary>One way to wipe.</summary>
    /// <param name="From">How far the fingers lean to the left of straight up where it starts, in degrees.</param>
    /// <param name="To">And where it ends.</param>
    /// <param name="Trails">So many seconds the fingers are behind the wrist. Below 0: ahead of it.</param>
    /// <param name="Weight">How hard it presses, 0 to 1.</param>
    /// <param name="Turns">When the hand starts to turn to the glass, has done so, starts to turn back, and has done so.</param>
    /// <param name="Path">Time and wrist. It is on the glass from the sixth to the eighth.</param>
    internal sealed record Way(float From, float To, float Trails, float Weight, float[] Turns, float[][] Path)
    {
        public float[][] Slopes { get; } = Smooth(Path);
        public float End => Path[^1][0];
        public float Length => End + Settle;
        public float Lands => Path[5][0] + Settle / 2f;
        public float Lifts => Path[7][0] + Settle / 2f;
    }

    // It gathers speed this long at the start and loses it this long at the end.
    private const float Settle = 0.2f, Bent = 0.28f;
    private const float OfferZ = 0.0130f, OfferPitch = 2.5f, OfferYaw = -8.8f, OfferRoll = 3.0f;

    private static readonly Way[] Ways =
    [
        // WipeStyle.Sweep
        new(6.7f, 43.4f, 0.04f, 1.0f, [0.31f, 1.35f, 1.79f, 2.47f],
        [
            [0.00f, 0.1782f, -0.0839f, 0.0410f],
            [0.19f, 0.1714f, -0.1696f, 0.0554f],
            [0.50f, 0.0675f, -0.2230f, 0.0519f],
            [0.73f, 0.0634f, -0.2133f, -0.0369f],
            [0.91f, 0.1106f, -0.2354f, -0.0930f],
            [1.24f, 0.0972f, -0.0948f, -0.0657f],
            [1.42f, 0.0653f, -0.0495f, -0.0662f],
            [1.70f, 0.0300f, -0.0581f, -0.0689f],
            [2.00f, 0.0541f, -0.2003f, -0.1002f],
            [2.27f, 0.1525f, -0.2517f, 0.0304f],
            [2.58f, 0.1782f, -0.0839f, 0.0410f],
        ]),
        // WipeStyle.Slant
        new(6.7f, 41.4f, 0.04f, 1.0f, [0.32f, 1.39f, 1.79f, 2.62f],
        [
            [0.00f, 0.1782f, -0.0839f, 0.0410f],
            [0.14f, 0.1921f, -0.1461f, 0.1037f],
            [0.47f, 0.0891f, -0.2382f, 0.0033f],
            [0.65f, 0.0596f, -0.2490f, -0.0909f],
            [0.96f, 0.1020f, -0.2473f, -0.1179f],
            [1.25f, 0.0943f, -0.0848f, -0.0657f],
            [1.46f, 0.0576f, -0.0428f, -0.0662f],
            [1.73f, 0.0179f, -0.0656f, -0.0689f],
            [1.90f, 0.0191f, -0.1286f, -0.1039f],
            [2.36f, 0.1616f, -0.2196f, 0.0670f],
            [2.76f, 0.1782f, -0.0839f, 0.0410f],
        ]),
        // WipeStyle.Light
        new(9.9f, 42.8f, -0.05f, 0.5f, [0.31f, 1.26f, 1.56f, 2.34f],
        [
            [0.00f, 0.1782f, -0.0839f, 0.0410f],
            [0.22f, 0.1735f, -0.1628f, 0.0660f],
            [0.40f, 0.0966f, -0.2312f, 0.0470f],
            [0.72f, 0.0435f, -0.2388f, -0.0925f],
            [1.00f, 0.0796f, -0.1571f, -0.0821f],
            [1.13f, 0.0950f, -0.0870f, -0.0657f],
            [1.34f, 0.0663f, -0.0391f, -0.0662f],
            [1.50f, 0.0346f, -0.0525f, -0.0689f],
            [1.84f, 0.0442f, -0.2276f, -0.1028f],
            [2.11f, 0.1540f, -0.2225f, 0.0455f],
            [2.42f, 0.1782f, -0.0839f, 0.0410f],
        ]),
    ];

    private readonly Random _random = seed == 0 ? new() : new(seed);
    private float _time, _whole = 1f, _pace = 1f, _higher; // _whole 1: nothing has interrupted it
    private WipeStyle? _last;
    private Way[] _ways = Ways;
    private Way _way = Ways[0];

    public bool IsOn { get; private set; }
    public WipeStyle Style { get; private set; }
    /// <summary>X, Y, Z: the wrist. HandAngle: from the hold (0) to flat on the glass (1). Away: how far the fingers lean to the left of straight up, in degrees. Grip: the fingers.</summary>
    public Pose Now { get; private set; } = At(Ways[0], 0f, 0f);
    /// <summary>Seconds since it started.</summary>
    public float Seconds => _time / _pace;
    /// <summary>When the glove comes onto the glass, leaves it, and has hold of the PDA again, in seconds from the start.</summary>
    public float Lands => _way.Lands / _pace;
    public float Lifts => _way.Lifts / _pace;
    public float Length => _way.Length / _pace;
    /// <summary>What the glove is wiping now, in metres from the PDA's middle. Null: it is not on the glass.</summary>
    public Glove? Wiped => IsOn && _time >= _way.Lands && _time <= _way.Lifts ? Under(Now) : null;
    /// <summary>0 to 1 and back: how far the left hand has brought the PDA towards the one that wipes, and away from the face.</summary>
    public float Offered => IsOn ? Ease(_whole) * Ease((_time - _way.Lands + 0.75f) / 0.70f) * (1f - Ease((_time - _way.Lifts + 0.10f) / 0.75f)) : 0f;

    /// <summary>What that moves the PDA. It gives a little under the glove too, on the side where the palm is, and is drawn along with it.</summary>
    public Pose Give
    {
        get
        {
            float by = Offered, press = IsOn ? _way.Weight * Ease(_whole) * Ease((_time - _way.Lands + 0.05f) / 0.35f) * (1f - Ease((_time - _way.Lifts + 0.25f) / 0.40f)) : 0f;
            float lean = Now.Away * MathF.PI / 180f, palm = Now.X - 0.075f * MathF.Sin(lean);
            return new(-0.0030f * press, -0.0010f * press, OfferZ * by + 0.0025f * press, OfferPitch * by, OfferYaw * by - 14f * palm * press, OfferRoll * by + 0.5f * press, 0f, 0f, 0f, 0f);
        }
    }

    private Pose Rest => At(_ways[0], 0f, 0f);

    /// <summary>From here on it wipes the screen of this device.</summary>
    public void Use(PdaUnit unit)
    {
        _ways = unit switch { PdaUnit.RuggedTablet => WipeWays.Rugged, PdaUnit.HandheldConsole => WipeWays.Console, _ => Ways };
        _way = _ways[0];
        Reset();
    }

    /// <param name="cover">How much is on the glass, 0 to 1. The light way is only for a little, and never the same way comes twice in a row.</param>
    public void Start(float cover = 1f)
    {
        if (IsOn) return;
        WipeStyle style;
        do style = (WipeStyle)_random.Next(cover < 0.55f ? 3 : 2); while (style == _last);
        // No hand does it twice at the same speed and the same height.
        Start(style, 0.95f + 0.10f * _random.NextSingle(), 0.006f * _random.NextSingle() - 0.003f);
    }

    /// <param name="pace">1: as it was made.</param>
    /// <param name="higher">So much higher on the glass, in metres.</param>
    public void Start(WipeStyle style, float pace = 1f, float higher = 0f)
    {
        if (IsOn) return;
        (IsOn, _time, _whole, _pace, _higher, _way, Style, _last) = (true, 0f, 1f, pace, higher, _ways[(int)style], style, style);
        Now = At(_way, 0f, 0f);
    }

    public void Reset() => (IsOn, _time, Now) = (false, 0f, Rest);

    public void Update(float seconds)
    {
        if (!IsOn) return;
        _whole = Math.Min(1f, _whole + seconds / 0.35f);
        _time += seconds * _pace;
        if (_time >= _way.Length) { Reset(); return; }
        Now = At(_way, _time, _higher);
    }

    /// <summary>Something came in between: the hand stays where it is on its way out, and the PDA goes back to the left hand's own place.</summary>
    public void Interrupt(float seconds) => _whole = Math.Max(0f, _whole - seconds / 0.35f);

    /// <summary>When the player would wipe it: enough is on it, and the hands have been idle for a moment. Very wet, sooner. A light rain, after a while.</summary>
    /// <param name="cover">How much is on the glass, 0 to 1.</param>
    /// <param name="idle">Seconds since the player last did something with the PDA.</param>
    /// <param name="since">Seconds since the last wipe.</param>
    /// <param name="at">The player's choice: so much may be on it, 0 to 1.</param>
    /// <param name="pause">The player's choice: so many seconds lie between two wipes at least.</param>
    public static bool IsDue(float cover, float idle, float since, float at = UsualAt, float pause = UsualPause) =>
        since > pause && (cover >= at && idle > 1.5f || cover > at + 0.7f * (1f - at) && idle > 0.6f || cover > 0.76f * at && idle > 1.5f && since > 4.5f * pause);
    public const float UsualAt = 0.2f, UsualPause = 20f;

    private static float Ease(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * t * (10f + t * (-15f + 6f * t)); }

    private static Glove Under(Pose hand)
    {
        float lean = hand.Away * MathF.PI / 180f, x = -MathF.Sin(lean), y = MathF.Cos(lean);
        return new(hand.X + 0.045f * x, hand.Y + 0.045f * y, hand.X + 0.185f * x, hand.Y + 0.185f * y, 0.036f);
    }

    /// <summary>Where on its path it is: it starts and ends without a jolt, and goes evenly in between.</summary>
    private static float Along(float time)
    {
        if (time >= Settle) return time - Settle / 2f;
        float t = Math.Max(0f, time) / Settle;
        return Settle * t * t * t * (1f - t / 2f);
    }

    private static Pose At(Way way, float time, float higher)
    {
        float[][] path = way.Path;
        float along = time < way.Length / 2f ? Along(time) : way.End - Along(way.Length - time);
        int i = 0;
        while (i < path.Length - 2 && along >= path[i + 1][0]) i++;
        float length = path[i + 1][0] - path[i][0], t = Math.Clamp((along - path[i][0]) / length, 0f, 1f), t2 = t * t, t3 = t2 * t;
        float Of(int k) => (2f * t3 - 3f * t2 + 1f) * path[i][k] + (t3 - 2f * t2 + t) * length * way.Slopes[i][k] + (3f * t2 - 2f * t3) * path[i + 1][k] + (t3 - t2) * length * way.Slopes[i + 1][k];
        float flat = Ease((time - way.Turns[0]) / (way.Turns[1] - way.Turns[0])) * (1f - Ease((time - way.Turns[2]) / (way.Turns[3] - way.Turns[2])));
        float leans = way.From + (way.To - way.From) * Ease((time - way.Lands + 0.18f - way.Trails) / (way.Lifts - way.Lands + 0.36f));
        // Off the glass the fingers hang a little bent. They open when they come to it and bend again below it, past the left hand.
        float bent = Ease((time - 0.15f) / 0.40f) * (1f - Ease((time - way.Lands + 0.25f) / 0.25f)) + Ease((time - way.Lifts - 0.12f) / 0.40f) * (1f - Ease((time - way.Length + 0.32f) / 0.32f));
        float grip = 1f - Ease(time / 0.28f) + Bent * bent + Ease((time - way.Length + 0.32f) / 0.32f);
        higher *= Ease((time - way.Lands + 0.40f) / 0.40f) * (1f - Ease((time - way.Lifts) / 0.30f));
        return new(Of(1), Of(2) + higher, Of(3), 0f, 0f, 0f, flat, grip, 1f, leans);
    }

    /// <summary>How fast it goes through each place, so that neither speed nor push ever jumps, and it is at rest at both ends (a cubic spline).</summary>
    private static float[][] Smooth(float[][] keys)
    {
        int last = keys.Length - 1;
        var slopes = new float[keys.Length][];
        for (int i = 0; i <= last; i++) slopes[i] = new float[4];
        var over = new float[keys.Length];
        for (int k = 1; k < 4; k++)
        {
            for (int i = 1; i < last; i++)
            {
                float before = keys[i][0] - keys[i - 1][0], after = keys[i + 1][0] - keys[i][0], by = 2f * (before + after) - after * over[i - 1];
                over[i] = before / by;
                slopes[i][k] = (3f * (after * (keys[i][k] - keys[i - 1][k]) / before + before * (keys[i + 1][k] - keys[i][k]) / after) - after * slopes[i - 1][k]) / by;
            }
            for (int i = last - 1; i > 0; i--) slopes[i][k] -= over[i] * slopes[i + 1][k];
        }
        return slopes;
    }
}
