using EFT;
using FieldTerminal.Core;
using UnityEngine;
using Pose = FieldTerminal.Core.Pose;

namespace FieldTerminal;

/// <summary>
/// Puts one hand on the edge of the tablet after the game has posed the arm. The numbers come from
/// tools/pose_preview/preview.py, which closes each finger on the case and draws the same math offline.
/// Hand bones: fingers point to -X, the palm faces -Y, fingers close around +Z. The thumb is on +Z (left)
/// or -Z (right); the right hand is the left one mirrored.
/// </summary>
internal sealed class ArmPoser
{
    public const float DeviceWidth = 0.235f, DeviceHeight = 0.146f, DeviceDepth = 0.022f;

    // Palm centre from the middle of the tablet, wrist to palm centre, and how far the fingers lean from straight up.
    private const float PalmToSide = 0.116f, PalmBelow = 0.042f, PalmGap = 0.030f, WristToPalmCentre = 0.075f;
    private const float FingerAngle = 56f * Mathf.Deg2Rad;

    private static readonly float[,] Closed = { { 4f, 10f, 8f }, { 8f, 13f, 8f }, { 8f, 13f, 8f }, { 8f, 10f, 8f } };
    private static readonly float[] Open = [6f, 14f, 10f];

    private readonly record struct ThumbPose(Quaternion Root, float Curl1, float Curl2)
    {
        public static ThumbPose Blend(in ThumbPose a, in ThumbPose b, float t) =>
            new(Quaternion.Slerp(a.Root, b.Root, t), Mathf.Lerp(a.Curl1, b.Curl1, t), Mathf.Lerp(a.Curl2, b.Curl2, t));
    }
    // The thumbs on this case are JoelHauser's, made for his PDA (DeviceUnit.Pda in his mod): on their rests, over the
    // buttons, and on them when they are all the way down. The right hand's are written the way the left hand would have them.
    private static readonly ThumbPose
        LeftRest = new(new Quaternion(0.934f, 0.3456f, -0.089f, 0.0185f).normalized, 8.6f, 41.1f),
        OverPower = new(new Quaternion(0.7495f, 0.407f, 0.1036f, 0.5118f).normalized, 18.3f, 40.8f),
        OnPower = new(new Quaternion(0.8098f, 0.4918f, 0.0253f, 0.3188f).normalized, 41.4f, 41.2f),
        RightRest = new(new Quaternion(0.9015f, 0.3998f, -0.0681f, 0.1512f).normalized, 22.1f, 25.4f),
        OverOk = new(new Quaternion(0.7421f, 0.4055f, 0.0742f, 0.5286f).normalized, 32.6f, 32.1f),
        OverUp = new(new Quaternion(0.8354f, 0.4251f, 0.0292f, 0.3471f).normalized, 28.8f, 22.0f),
        OverDown = new(new Quaternion(0.7991f, 0.4214f, 0.1061f, 0.4154f).normalized, 28.5f, 43.4f),
        OverLeft = new(new Quaternion(0.7872f, 0.3802f, 0.0997f, 0.4753f).normalized, 23.6f, 38.9f),
        OverRight = new(new Quaternion(0.7126f, 0.4861f, 0.0271f, 0.5051f).normalized, 44.7f, 36.3f),
        OnOk = new(new Quaternion(0.8047f, 0.3579f, 0.0829f, 0.4663f).normalized, 15.4f, 59.1f),
        OnUp = new(new Quaternion(0.8579f, 0.3635f, 0.0379f, 0.3611f).normalized, 14.3f, 47.0f),
        OnDown = new(new Quaternion(0.8673f, 0.4737f, 0.073f, 0.1341f).normalized, 33.7f, 45.0f),
        OnLeft = new(new Quaternion(0.8457f, 0.3685f, 0.078f, 0.3781f).normalized, 16.0f, 56.4f),
        OnRight = new(new Quaternion(0.7672f, 0.4633f, 0.0176f, 0.4433f).normalized, 36.9f, 53.1f);
    private ThumbPose Rest => _side > 0f ? LeftRest : RightRest;
    private static readonly Quaternion WristRest = new Quaternion(-0.718f, -0.013f, -0.038f, 0.695f).normalized;

    /// <summary>
    /// A whole hand, written for the left one: the wrist from the middle of the tablet, its turn, the bend of three joints for
    /// each finger, and the thumb.
    /// </summary>
    private readonly record struct Shape(Vector3 Wrist, Quaternion Hand, float[] Fingers, ThumbPose Thumb)
    {
        /// <summary>Goes past b when t is more than 1.</summary>
        public static Shape Blend(in Shape a, in Shape b, float t)
        {
            if (t == 0f) return a;
            var fingers = new float[12];
            for (int i = 0; i < 12; i++) fingers[i] = Mathf.LerpUnclamped(a.Fingers[i], b.Fingers[i], t);
            return new(Vector3.LerpUnclamped(a.Wrist, b.Wrist, t), Quaternion.SlerpUnclamped(a.Hand, b.Hand, t), fingers, new(Quaternion.SlerpUnclamped(a.Thumb.Root, b.Thumb.Root, t),
                Mathf.LerpUnclamped(a.Thumb.Curl1, b.Thumb.Curl1, t), Mathf.LerpUnclamped(a.Thumb.Curl2, b.Thumb.Curl2, t)));
        }
    }

    // For the battery change, also from the preview: the fingertips around something thin, around something wide, and on the
    // cover. The wrists are from where the fingertips meet.
    private static readonly Shape
        Thin = new(new(-0.0925f, -0.1124f, -0.0856f), new Quaternion(-0.3434f, 0.5101f, -0.7012f, 0.3608f).normalized,
            [40.5f, 37.6f, 24.4f, 39.6f, 30.6f, 19.9f, 37.2f, 30.3f, 19.7f, 37.2f, 30.3f, 19.7f], new(new Quaternion(0.4859f, 0.2751f, 0.1257f, 0.8200f).normalized, 16.2f, 15.8f)),
        Wide = new(new(-0.1051f, -0.1152f, -0.0828f), new Quaternion(-0.3360f, 0.5147f, -0.7054f, 0.3531f).normalized,
            [37.3f, 26.3f, 17.1f, 35.4f, 25.8f, 16.8f, 35.3f, 25.8f, 16.8f, 35.3f, 25.8f, 16.8f], new(new Quaternion(0.5502f, 0.3023f, 0.0530f, 0.7766f).normalized, 15.4f, 14.5f)),
        OnCover = new(new(-0.0970f, -0.1149f, -0.0836f), new Quaternion(-0.3602f, 0.5177f, -0.6906f, 0.3539f).normalized,
            [39.5f, 34.0f, 22.1f, 39.3f, 27.8f, 18.0f, 36.8f, 27.7f, 18.0f, 36.8f, 27.7f, 18.0f], new(new Quaternion(0.5174f, 0.2923f, 0.1023f, 0.7977f).normalized, 17.2f, 14.3f));

    /// <summary>The middle of the battery in the PDA.</summary>
    public static readonly Vector3 Slot = new(0f, -0.030f, 0.003f);

    // How the right hand lies at the battery, by JoelHauser: there its wrist is straight.
    private static readonly Quaternion AtWork = Quaternion.Euler(12.8f, -7.2f, -6.6f);
    private static readonly float[] ClosedAll = [.. Closed.Cast<float>()];

    /// <summary>From the case to the hands that hold it, when it lies the other way round in them, 0 to 1: its upper edge came towards the player.</summary>
    private static Quaternion TurnedOver(float over) => Quaternion.AngleAxis(180f * over, Vector3.right);

    private Shape Grip() => new(WristFromDevice(), HandInDevice(), ClosedAll, Rest);

    /// <summary>The hand that reaches for something: open, then closed around it.</summary>
    private static Shape Reaching(float grasp) => Shape.Blend(new(default, Quaternion.identity, [6f, 16f, 11f, 8f, 18f, 12f, 9f, 20f, 13f, 10f, 22f, 14f], Wide.Thumb with { Curl1 = 6f, Curl2 = 6f }),
        Thin, Mathf.SmoothStep(0f, 1f, grasp));

    // Wiping the glass with the right hand. How it lies there, and the way it turns between the case and the glass, are JoelHauser's.
    private static readonly ThumbPose Beside = new(new Quaternion(0.5809f, 0.3853f, -0.047f, 0.7155f).normalized, 0f, 0f);
    private static readonly Quaternion HalfTurned = Quaternion.AngleAxis(-46.9f, Vector3.right) * Quaternion.AngleAxis(33.1f, Vector3.forward) * Quaternion.AngleAxis(-5.1f, Vector3.up);

    /// <summary>The palm to the glass, the fingers up and so many degrees to the left.</summary>
    private static Quaternion OnGlass(float lean)
    {
        lean *= Mathf.Deg2Rad;
        var wrist = new Vector3(Mathf.Sin(lean), -Mathf.Cos(lean), 0f);
        return Quaternion.LookRotation(Vector3.Cross(wrist, Vector3.back), Vector3.back) * Quaternion.AngleAxis(19.8f, Vector3.right) * Quaternion.AngleAxis(8.3f, Vector3.forward);
    }

    /// <summary>From one way to lie to another past a third, in one curve. Two Slerps would change their mind in the middle.</summary>
    private static Quaternion Turned(Quaternion from, Quaternion past, Quaternion to, float t)
    {
        float one = Quaternion.Dot(from, past) < 0f ? -1f : 1f, other = Quaternion.Dot(past, to) < 0f ? -one : one, a = (1f - t) * (1f - t), b = 2f * t * (1f - t) * one, c = t * t * other;
        return new Quaternion(a * from.x + b * past.x + c * to.x, a * from.y + b * past.y + c * to.y, a * from.z + b * past.z + c * to.z, a * from.w + b * past.w + c * to.w).normalized;
    }

    /// <summary>Which way the right elbow points while the hand turns from the case to the glass, 0 to 1.</summary>
    public static Vector3 WipingElbow(Vector3 rest, float flat)
    {
        Vector3 turn = new(-0.41f, -2.13f, 0.47f);
        return Vector3.Lerp(Vector3.Lerp(rest, turn, flat), Vector3.Lerp(turn, new Vector3(-2.09f, -2.08f, 1.38f), flat), flat);
    }

    /// <summary>
    /// The game makes the arms a fifth shorter in one direction only, and what they hold too. One average size for the way from the
    /// PDA to the wrist left the right hand so far off that its thumb missed the buttons.
    /// </summary>
    private Vector3 Sized(Vector3 way) => _palm.TransformVector(Quaternion.Inverse(_palm.rotation) * way);

    private readonly float _side;
    private readonly Transform _upper, _fore1, _fore2, _fore3, _palm;
    private readonly Transform[,] _fingers = new Transform[5, 3];
    private readonly Transform[] _all;
    private readonly Quaternion[] _game, _before;
    private readonly Quaternion[] _held;
    private readonly float _upperLength, _foreLength;
    private Vector3 _shoulderRest, _shoulderSet, _shoulderFree;

    // A calm copy of the game's arm, as seen from the head: see Steady.
    private Vector3 _head, _calmShoulder;
    private Quaternion _heading, _calmUpper, _calmFore;
    private float _calm, _calmBlend;
    private bool _calmKnown;

    public ArmPoser(Player player, bool left)
    {
        _side = left ? 1f : -1f;
        string s = left ? "L" : "R";
        _upper = player.PlayerBones.Upperarms[left ? 0 : 1];
        _fore1 = Find(s + "Forearm1");
        _fore2 = Find(s + "Forearm2");
        _fore3 = Find(s + "Forearm3");
        _palm = Find(s + "Palm");
        for (int f = 0; f < 5; f++)
            for (int j = 0; j < 3; j++) _fingers[f, j] = Find($"{s}Digit{f + 1}{j + 1}");

        _all = [_upper, _fore1, _fore2, _fore3, _palm, .. _fingers.Cast<Transform>()];
        _game = new Quaternion[_all.Length];
        _held = new Quaternion[_all.Length];
        _upperLength = _fore1.localPosition.magnitude;
        _foreLength = _fore2.localPosition.magnitude + _fore3.localPosition.magnitude + _palm.localPosition.magnitude;
        _before = _all.Select(b => b.localRotation).ToArray();
        _shoulderRest = _shoulderSet = _shoulderFree = _upper.localPosition;
    }

    private Transform Find(string end)
    {
        return Search(_upper) ?? throw new InvalidOperationException($"Arm bone '{end}' was not found under '{_upper.name}'");

        Transform? Search(Transform t)
        {
            if (t.name.EndsWith(end, StringComparison.Ordinal)) return t;
            for (int i = 0; i < t.childCount; i++)
                if (Search(t.GetChild(i)) is { } hit) return hit;
            return null;
        }
    }

    public Transform Palm => _palm;

    /// <summary>How far the whole arm had to be moved for the hand to reach the tablet, in metres.</summary>
    public float Pulled { get; private set; }

    /// <summary>The game shrinks the first-person arms depending on the field of view.</summary>
    public float Scale { get { Vector3 s = _palm.lossyScale; return (s.x + s.y + s.z) / 3f; } }

    /// <summary>
    /// To be called before Hold. Running, the game swings the shoulders and turns the upper arms. With the hands kept
    /// on the tablet, all of that ends up in the elbows, so they flap around. Hold then starts from a calm copy of
    /// the arm that only follows slowly.
    /// </summary>
    /// <param name="amount">0: the game's own arm, 1: the calm copy.</param>
    /// <param name="rate">How quickly the copy follows, per second.</param>
    public void Steady(Transform eye, float amount, float rate, float seconds)
    {
        _head = eye.position;
        _heading = Quaternion.Euler(0f, eye.eulerAngles.y, 0f);
        _calm = amount;
        _calmBlend = 1f - Mathf.Exp(-rate * seconds);
    }

    /// <summary>How far the game's shoulder was from its calm copy, in metres.</summary>
    public float Swung { get; private set; }

    private void Calm(float weight)
    {
        Quaternion toHead = Quaternion.Inverse(_heading);
        Vector3 shoulder = toHead * (_upper.position - _head);
        Quaternion upper = toHead * _upper.rotation, fore = _fore1.localRotation;
        if (!_calmKnown) { _calmKnown = true; _calmShoulder = shoulder; _calmUpper = upper; _calmFore = fore; }
        _calmShoulder = Vector3.Lerp(_calmShoulder, shoulder, _calmBlend);
        _calmUpper = Quaternion.Slerp(_calmUpper, upper, _calmBlend);
        _calmFore = Quaternion.Slerp(_calmFore, fore, _calmBlend);
        Swung = _calm * Vector3.Distance(shoulder, _calmShoulder);
        if (_calm <= 0f) return;

        _upper.position = _head + _heading * Vector3.Lerp(shoulder, _calmShoulder, _calm * weight);
        _upper.rotation = _heading * Quaternion.Slerp(upper, _calmUpper, _calm);
        _fore1.localRotation = Quaternion.Slerp(fore, _calmFore, _calm);
    }

    /// <summary>
    /// Moves the hand so that a tablet held in it is at the given place. Returns how far the arm fell short, in metres.
    /// elbowHint is written for the left arm, in the space of frame.
    /// </summary>
    /// <param name="press">How far the thumb is through one press of the power button, 0 to 1.</param>
    /// <param name="pad">For the right hand: its thumb on the keys.</param>
    /// <param name="away">
    /// 0 to 1: on its way to the thing it reaches for, see reach. It goes there along a line around the edge of the tablet. Turning
    /// the joints from one pose to the other instead led it through the screen.
    /// </param>
    /// <param name="taps">0 to 1: idle, the left thumb is lifted off its rest to tap there.</param>
    /// <param name="join">For the right hand: how far it has come to the case, see HandJoin. low: where it comes from, out of view.</param>
    /// <param name="glove">For the right hand: it wipes the glass, see WipeMotion.</param>
    public float Hold(Vector3 device, Quaternion rotation, float grip, float weight, Quaternion frame, Vector3 elbowHint, float press = 0f, PadThumb? pad = null, float away = 0f, (Vector3 Wrist, Quaternion Hand, float Grasp)? reach = null,
        float taps = 0f, float join = 1f, (Vector3 Wrist, Quaternion Hand)? low = null, Pose? glove = null)
    {
        for (int i = 0; i < _all.Length; i++) _game[i] = _all[i].localRotation;

        Shape? shape = null;
        Vector3 wrist = device + Sized(rotation * WristFromDevice());
        Quaternion hand = rotation * HandInDevice();
        if (glove is { } wipes)
        {
            Quaternion holds = HandInDevice();
            wrist = device + Sized(rotation * new Vector3(wipes.X, wipes.Y, wipes.Z));
            hand = rotation * Turned(holds, holds * HalfTurned, OnGlass(wipes.Belt), wipes.HandAngle);
        }
        if (join < 1f && low is { } sunk)
        {
            (float x, float y, float z) = HandJoin.Beside(join);
            float near = HandJoin.Low(join);
            wrist = Vector3.Lerp(wrist + Sized(rotation * new Vector3(x, y, z)), sunk.Wrist, near);
            hand = Quaternion.Slerp(hand, sunk.Hand, near);
        }
        elbowHint.x *= _side;
        elbowHint = frame * elbowHint;
        if (away > 0f && reach is { } goal)
        {
            // First off the edge to its own side and behind the glass, then on to the item.
            float around = Mathf.Sin(Mathf.PI * Mathf.Sqrt(away));
            wrist = Vector3.Lerp(wrist, goal.Wrist, away) + rotation * new Vector3(-0.055f * _side, -0.005f, 0.030f) * (around * Scale);
            hand = Quaternion.Slerp(hand, goal.Hand, away);
            shape = Shape.Blend(Grip(), Reaching(goal.Grasp), away);
        }

        StretchShoulder(wrist, weight);

        // Bone lengths change with direction when the scale is uneven, so close in on the target.
        float missed = 1f;
        for (int i = 0; i < 10 && missed > 0.0005f; i++)
        {
            Reach(wrist, elbowHint);
            missed = Vector3.Distance(_palm.position, wrist);
        }
        TwistForearm(hand);
        // While sprinting the game pulls the shoulder so far back that the arm alone cannot reach. Moving the whole
        // arm by what is left closes the gap exactly, and only the shoulder, which is out of view, shows it.
        Vector3 gap = (wrist - _palm.position) * weight;
        if (gap.sqrMagnitude > 1e-10f)
        {
            _upper.position += gap;
            _shoulderSet = _upper.localPosition;
        }
        Pulled = gap.magnitude;
        missed = weight >= 1f ? Vector3.Distance(_palm.position, wrist) : missed;
        _palm.rotation = hand;

        for (int f = 1; f < 5; f++)
            for (int j = 0; j < 3; j++)
                _fingers[f, j].localRotation = Quaternion.AngleAxis(Mathf.Lerp(Open[j], shape?.Fingers[(f - 1) * 3 + j] ?? Closed[f - 1, j], grip), Vector3.forward);
        ThumbPose thumb = shape?.Thumb ?? (taps > 0f && press <= 0f ? ThumbPose.Blend(Rest, OverPower, 0.55f * taps) : Thumb(press));
        if (pad is { IsIdle: false }) thumb = OnKeys(thumb, pad);
        if (glove is { } flat) thumb = ThumbPose.Blend(thumb, Beside, flat.HandAngle);
        _fingers[0, 0].localRotation = Sided(thumb.Root);
        _fingers[0, 1].localRotation = Quaternion.AngleAxis(thumb.Curl1 * grip, Vector3.forward);
        _fingers[0, 2].localRotation = Quaternion.AngleAxis(thumb.Curl2 * grip, Vector3.forward);

        if (weight < 1f)
            for (int i = 0; i < _all.Length; i++)
                _all[i].localRotation = Quaternion.Slerp(_game[i], _all[i].localRotation, weight);
        return missed;
    }

    /// <summary>The tablet is a child of the left palm, so it cannot drift away from the hand, whatever the game scales later.</summary>
    public void PutInHand(Transform tablet)
    {
        (Vector3 wrist, Quaternion hand) = (WristFromDevice(), HandInDevice());
        Quaternion toHand = Quaternion.Inverse(hand);
        if (tablet.parent != _palm) tablet.SetParent(_palm, false);
        tablet.localPosition = toHand * -wrist;
        tablet.localRotation = toHand;
        tablet.localScale = Vector3.one;
    }

    /// <summary>When the thumb is on the button, as a part of the whole press.</summary>
    public const float PressStart = 0.50f, PressEnd = 0.64f;
    private const float Lifts = 0.76f;

    /// <summary>How far the button is down: it moves with the last part of the thumb's way.</summary>
    public static float PowerDepth(float press) => Mathf.SmoothStep(0f, 1f, Mathf.Min((press - 0.45f) / (PressStart - 0.45f), (PressEnd + 0.04f - press) / 0.04f));

    private ThumbPose Thumb(float press)
    {
        const float lifted = 0.32f;
        return press <= 0f || press >= 1f ? Rest
            : press < lifted ? Smooth(Rest, OverPower, press / lifted)
            : press < PressStart ? Smooth(OverPower, OnPower, (press - lifted) / (PressStart - lifted))
            : press < PressEnd ? OnPower
            : press < Lifts ? Smooth(OnPower, OverPower, (press - PressEnd) / (Lifts - PressEnd))
            : Smooth(OverPower, Rest, (press - Lifts) / (1f - Lifts));

        static ThumbPose Smooth(in ThumbPose a, in ThumbPose b, float t) => ThumbPose.Blend(a, b, Mathf.SmoothStep(0f, 1f, t));
    }

    /// <summary>The right thumb on its way from where it is to the keys, or anywhere on them.</summary>
    private static ThumbPose OnKeys(in ThumbPose from, PadThumb thumb)
    {
        ThumbPose over = At(OverOk, OverLeft, OverRight, OverDown, OverUp), on = At(OnOk, OnLeft, OnRight, OnDown, OnUp);
        return ThumbPose.Blend(ThumbPose.Blend(from, over, thumb.Lift), on, thumb.Push);

        ThumbPose At(in ThumbPose middle, in ThumbPose left, in ThumbPose right, in ThumbPose down, in ThumbPose up) =>
            ThumbPose.Blend(ThumbPose.Blend(middle, thumb.X < 0f ? left : right, Mathf.Abs(thumb.X)), thumb.Y < 0f ? down : up, Mathf.Abs(thumb.Y));
    }

    private Vector3 Fingers() => new(_side * Mathf.Sin(FingerAngle), Mathf.Cos(FingerAngle), 0f);

    private Vector3 WristFromDevice() =>
        new Vector3(-_side * PalmToSide, -PalmBelow, DeviceDepth / 2f + PalmGap) - Fingers() * WristToPalmCentre;

    private Quaternion HandInDevice() => Quaternion.LookRotation(Vector3.Cross(-Fingers(), Vector3.forward), Vector3.forward);

    /// <summary>
    /// Where the right hand's wrist belongs at the battery and how the hand lies there, from the battery's place in a PDA with its back up,
    /// and the hand itself: what it holds is drawn from it, see TabletModel.
    /// </summary>
    /// <param name="Away">0: the hand is at that place. 1: it carries what it holds somewhere else.</param>
    public readonly record struct Carry(Transform Palm, Vector3 Wrist, Quaternion Hand, float Away);

    /// <summary>How the forearm is turned, in degrees, and how the hand lies against it. Between two of them the arm moves as a real one: its turn never goes the long way round.</summary>
    private readonly record struct Joint(float Turn, Quaternion Wrist)
    {
        public Quaternion InFore => Quaternion.AngleAxis(Turn, Vector3.right) * Wrist;

        public static Joint Of(Quaternion inFore, Quaternion rest)
        {
            Quaternion turn = inFore * Quaternion.Inverse(rest);
            if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
            float degrees = 2f * Mathf.Atan2(turn.x, turn.w) * Mathf.Rad2Deg;
            return new(degrees, Quaternion.Inverse(Quaternion.AngleAxis(degrees, Vector3.right)) * inFore);
        }

        public static Joint Blend(in Joint a, in Joint b, float t) => t <= 0f ? a : t >= 1f ? b : new(Mathf.Lerp(a.Turn, b.Turn, t), Quaternion.Slerp(a.Wrist, b.Wrist, t));
    }

    /// <summary>The hand's turn during a battery change, mixed in its joints once the elbow is known. All in the world but the free arm.</summary>
    private readonly record struct Mix(Quaternion OnCase, Quaternion AtBattery, FreeArm Arm, float Free, float Work, Quaternion Next, float Near)
    {
        public Quaternion InFore(Quaternion toFore, Quaternion rest)
        {
            Joint free = new(Arm.Turn, rest * Quaternion.AngleAxis(Arm.Bend, Vector3.forward) * Quaternion.AngleAxis(Arm.Tilt, Vector3.up));
            Joint works = Joint.Blend(Joint.Of(toFore * AtBattery, rest), free, Free);
            Joint now = Joint.Blend(Joint.Of(toFore * OnCase, rest), works, Work);
            return Joint.Blend(now, Joint.Of(toFore * Next, rest), Near).InFore;
        }
    }

    /// <summary>Somewhere else the hand is on its way to, in the world, and how far it is, 0 to 1.</summary>
    public readonly record struct Place(Vector3 Wrist, Quaternion Hand, float Near);

    /// <summary>The right hand at one moment of a battery change, while it is off its grip.</summary>
    /// <param name="arm">The wrist of the free arm.</param>
    /// <param name="weight">How far the arm has left what Hold made of it, which has to be called before. The two bend the arm a little differently.</param>
    /// <param name="next">Out of view, when the hand sinks there or comes from there.</param>
    /// <returns>What it takes to draw what the hand holds.</returns>
    public Carry Work(Transform device, in ChangeState now, Vector3 arm, float weight, Quaternion frame, Vector3 elbowHint, Place next)
    {
        Shape holds = new(WristFromDevice(), HandInDevice(), ClosedAll, Rest), works = Shape.Blend(Shape.Blend(Thin, Wide, now.Gap), OnCover, now.Flat);
        // The hand turns around where its fingertips meet, so what they hold or touch stays there.
        Quaternion toHands = TurnedOver(now.Turn), lies = device.rotation * toHands, space = device.rotation * TurnedOver(1f), turned = Quaternion.Euler(now.Pitch, now.Yaw, now.Roll) * AtWork, hand = turned * Mirrored(works.Hand);
        Vector3 wrist = new Vector3(now.X, now.Y, now.Z) + turned * new Vector3(-works.Wrist.x, works.Wrist.y, works.Wrist.z);
        Vector3 from = device.TransformPoint(toHands * holds.Wrist);
        Vector3 to = device.TransformPoint(Slot) + Shrunk(space * wrist);
        Shape shape = Shape.Blend(holds, works, now.Work);
        if (now.Loose != 0f)
        {
            float bent = 1f - now.Loose;
            shape = shape with { Fingers = shape.Fingers.Select(bend => bend * bent).ToArray() };
        }
        Vector3 elbow = Vector3.Lerp(elbowHint, Vector3.Lerp(PdaPoses.WorkElbow, PdaPoses.PocketElbow, now.Free), now.Work * (1f - next.Near));
        Move(Vector3.Lerp(Vector3.Lerp(from, Vector3.Lerp(to, arm, now.Free), now.Work), next.Wrist, next.Near), weight, frame, elbow, shape,
            new Mix(lies * holds.Hand, space * hand, now.Arm, now.Free, now.Work, next.Hand, next.Near));
        return new(_palm, wrist, hand, Mathf.Clamp01(100f * Mathf.Max(now.Free, Mathf.Max(1f - now.Work, Mathf.Max(next.Near, 1f - weight)))));
    }

    /// <summary>The PDA in the left hand, which holds it as always, but the other way round.</summary>
    /// <param name="over">1: its back is up, and the thumb lies on that.</param>
    public void PutOver(Transform device, float over)
    {
        Quaternion toHand = Quaternion.Inverse(HandInDevice());
        device.localPosition = toHand * -WristFromDevice();
        device.localRotation = toHand * Quaternion.Inverse(TurnedOver(over));
    }

    /// <summary>A way in the space of the shoulder, where the arms and what they hold are shrunk.</summary>
    private Vector3 Shrunk(Vector3 way) => _upper.parent.TransformVector(Quaternion.Inverse(_upper.parent.rotation) * way);

    /// <summary>The whole arm at once, on top of what Hold has made of it. The way it is solved is JoelHauser's.</summary>
    private void Move(Vector3 wrist, float weight, Quaternion frame, Vector3 elbowHint, in Shape shape, in Mix mix)
    {
        for (int i = 0; i < _all.Length; i++) _held[i] = _all[i].localRotation;
        Vector3 heldShoulder = _upper.localPosition, heldWrist = _palm.position;

        // Solved in the space of the shoulder, where nothing is shrunk, so once is exact.
        Transform body = _upper.parent;
        Quaternion toBody = Quaternion.Inverse(body.rotation);
        elbowHint.x *= _side;
        Vector3 hint = toBody * (frame * elbowHint), shoulder = _shoulderFree, target = body.InverseTransformPoint(wrist), way = target - shoulder;
        float length = way.magnitude, missing = Mathf.Max(0f, length - (_upperLength + _foreLength) * 0.95f);
        Vector3 direction = way / Mathf.Max(length, 0.001f);
        shoulder += direction * missing;

        float reach = Mathf.Max(length - missing, Mathf.Abs(_upperLength - _foreLength) + 0.001f);
        float along = (_upperLength * _upperLength - _foreLength * _foreLength + reach * reach) / (2f * reach);
        Vector3 elbow = shoulder + direction * along + Vector3.ProjectOnPlane(hint, direction).normalized * Mathf.Sqrt(Mathf.Max(0f, _upperLength * _upperLength - along * along));
        // An elbow is a hinge: both parts of the arm share its axis, so the arm folds there and never bends sideways.
        Vector3 up = (elbow - shoulder).normalized, fore = (target - elbow).normalized, axis = Vector3.Cross(fore, up).normalized;
        Quaternion upper = Quaternion.LookRotation(axis, Vector3.Cross(axis, -up)), lower = Quaternion.LookRotation(axis, Vector3.Cross(axis, -fore));
        // The turn of the wrist is shared between the two forearm bones, so the sleeve does not wring.
        Quaternion inFore = mix.InFore(Quaternion.Inverse(lower) * toBody, Sided(WristRest)), turn = inFore * Quaternion.Inverse(Sided(WristRest));
        if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
        Quaternion half = Quaternion.AngleAxis(Mathf.Atan2(turn.x, turn.w) * Mathf.Rad2Deg, Vector3.right);

        void Set(int bone, Quaternion to) => _all[bone].localRotation = weight < 1f ? Quaternion.Slerp(_held[bone], to, weight) : to;
        Set(0, upper);
        Set(1, Quaternion.Inverse(upper) * lower);
        Set(2, half);
        Set(3, half);
        Set(4, Quaternion.Inverse(half * half) * inFore);
        Set(5, Sided(shape.Thumb.Root));
        Set(6, Quaternion.AngleAxis(shape.Thumb.Curl1, Vector3.forward));
        Set(7, Quaternion.AngleAxis(shape.Thumb.Curl2, Vector3.forward));
        for (int i = 0; i < 12; i++) Set(8 + i, Quaternion.AngleAxis(shape.Fingers[i], Vector3.forward));

        _upper.localPosition = Vector3.Lerp(heldShoulder, shoulder, weight);
        // Between two ways to bend the arm the hand would leave its line.
        if (weight < 1f) _upper.position += Vector3.Lerp(heldWrist, wrist, weight) - _palm.position;
        _shoulderSet = _upper.localPosition;
        Pulled = Vector3.Distance(_shoulderSet, _shoulderFree);
    }

    /// <summary>The turn of a left hand for this one: seen in a mirror, with the bone's own z the other way.</summary>
    private Quaternion Mirrored(Quaternion q) => _side > 0f ? q : new Quaternion(q.x, -q.y, -q.z, q.w) * new Quaternion(0f, 1f, 0f, 0f);

    private Quaternion Sided(Quaternion q) => _side > 0f ? q : new Quaternion(-q.x, -q.y, q.z, q.w);

    /// <summary>Gives the bones back the way they were, in case the game does not move all of them itself.</summary>
    public void Restore()
    {
        for (int i = 0; i < _all.Length; i++)
            if (_all[i] != null) _all[i].localRotation = _before[i];
        Release();
    }

    /// <summary>Puts the shoulder back when the hand lets go of the tablet.</summary>
    public void Release()
    {
        _calmKnown = false;
        if (_upper == null || _shoulderSet == _shoulderRest) return;
        if (_upper.localPosition == _shoulderSet) _upper.localPosition = _shoulderRest;
        _shoulderSet = _shoulderRest;
    }

    /// <summary>
    /// With empty hands the game pulls the shoulders back, and the arm can end up a few centimetres short, which
    /// leaves the hand in front of the screen. The shoulder is out of view, so it moves forward by what is missing.
    /// </summary>
    private void StretchShoulder(Vector3 wrist, float weight)
    {
        if (_upper.localPosition == _shoulderSet) _upper.localPosition = _shoulderRest;
        else _shoulderRest = _upper.localPosition;
        Calm(weight);
        _shoulderFree = _upper.localPosition;

        Vector3 toWrist = wrist - _upper.position;
        float length = Vector3.Distance(_upper.position, _fore1.position) + Vector3.Distance(_fore1.position, _palm.position);
        float missing = Mathf.Clamp(toWrist.magnitude - length * 0.95f, 0f, 0.20f);
        _upper.position += toWrist.normalized * (missing * weight);
        _shoulderSet = _upper.localPosition;
    }

    private void Reach(Vector3 target, Vector3 elbowHint)
    {
        Vector3 shoulder = _upper.position, elbow = _fore1.position;
        float a = Vector3.Distance(shoulder, elbow), b = Vector3.Distance(elbow, _palm.position);
        Vector3 toTarget = target - shoulder;
        if (a < 0.001f || b < 0.001f || toTarget.sqrMagnitude < 0.000001f) return;

        float reach = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        Vector3 direction = toTarget.normalized, bend = Vector3.ProjectOnPlane(elbowHint, direction).normalized;
        float along = (a * a - b * b + reach * reach) / (2f * reach);
        float side = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        Vector3 newElbow = shoulder + direction * along + bend * side;

        _upper.rotation = Quaternion.FromToRotation(elbow - shoulder, newElbow - shoulder) * _upper.rotation;
        _fore1.rotation = Quaternion.FromToRotation(_palm.position - _fore1.position,
            shoulder + direction * reach - _fore1.position) * _fore1.rotation;
    }

    /// <summary>Shares the turn of the wrist between the two forearm bones, so the sleeve does not wring.</summary>
    private void TwistForearm(Quaternion hand)
    {
        _fore2.localRotation = _fore3.localRotation = Quaternion.identity;
        Quaternion turn = Quaternion.Inverse(_fore3.rotation) * hand * Quaternion.Inverse(Sided(WristRest));
        if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
        float half = Mathf.Atan2(turn.x, turn.w) * Mathf.Rad2Deg;
        _fore2.localRotation = _fore3.localRotation = Quaternion.AngleAxis(half, Vector3.right);
    }
}
