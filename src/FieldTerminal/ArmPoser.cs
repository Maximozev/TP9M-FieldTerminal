using EFT;
using FieldTerminal.Core;
using UnityEngine;
using Mathf = FieldTerminal.Plain.Mathf; // see PlainMath
using Quaternion = FieldTerminal.Plain.Quaternion;
using Vector3 = FieldTerminal.Plain.Vector3;

namespace FieldTerminal;

/// <summary>
/// Puts one hand on the edge of the PDA after the game has posed the arm. The numbers come from
/// tools/hand_preview, which has the same math in Python and draws it on the game's own glove mesh.
/// Hand bones: fingers point to -X, the palm faces -Y, fingers close around +Z. The thumb is on +Z (left)
/// or -Z (right); the right hand is the left one mirrored.
/// </summary>
internal sealed class ArmPoser
{
    // How the PDA is held; other devices have a grip of their own, see DeviceUnit. Palm centre from the middle of the PDA, wrist to palm centre, and how far the fingers lean from straight up.
    private const float PalmToSide = 0.116f, PalmBelow = 0.042f, PalmGap = 0.030f, WristToPalmCentre = 0.075f;
    private const float FingerAngle = 56f * Mathf.Deg2Rad;

    private static readonly float[,] Closed = { { 4f, 10f, 8f }, { 8f, 13f, 8f }, { 8f, 13f, 8f }, { 8f, 10f, 8f } };
    private static readonly float[] Open = [6f, 14f, 10f];

    // How the thumb lies on its rest, over the buttons, and on each of them. Found on the game's glove mesh by
    // tools/hand_preview/solve_thumbs.py; the right hand's are written the way the left hand would have them.
    internal readonly record struct ThumbPose(Quaternion Root, float Curl1, float Curl2)
    {
        public static ThumbPose Blend(ThumbPose a, ThumbPose b, float t) =>
            new(Quaternion.Slerp(a.Root, b.Root, t), Mathf.Lerp(a.Curl1, b.Curl1, t), Mathf.Lerp(a.Curl2, b.Curl2, t));
    }

    /// <summary>The thumbs' places on one device.</summary>
    private sealed class ThumbSet(Thumbs t, IReadOnlyList<DeviceKey> keys)
    {
        public readonly ThumbPose LeftRest = Of(t.LeftRest), LeftHover = Of(t.LeftHover), OnPower = Of(t.OnPower), RightRest = Of(t.RightRest),
            OverOk = Of(t.OverOk), OverUp = Of(t.OverUp), OverDown = Of(t.OverDown), OverLeft = Of(t.OverLeft), OverRight = Of(t.OverRight),
            OnOk = Of(t.OnOk), OnUp = Of(t.OnUp), OnDown = Of(t.OnDown), OnLeft = Of(t.OnLeft), OnRight = Of(t.OnRight);
        /// <summary>Over and on every key beside the pad.</summary>
        public readonly ThumbPose[][] OverKeys = keys.Select(k => k.Over.Select(Of).ToArray()).ToArray(), OnKeys = keys.Select(k => k.On.Select(Of).ToArray()).ToArray();
        public static ThumbPose Of(ThumbAt at) => new(new Quaternion(at.Root.X, at.Root.Y, at.Root.Z, at.Root.W).normalized, at.Curl1, at.Curl2);
    }

    /// <summary>How the hands are around one device.</summary>
    private sealed class Fit
    {
        public readonly DeviceUnit Unit;
        public readonly ThumbSet Thumbs;
        public readonly EdgeGrip Edge;
        public readonly float[,] Closed = ArmPoser.Closed;
        public readonly float[] ClosedAll;
        public Shape? Low, Cradle;

        public Fit(DeviceUnit unit)
        {
            (Unit, Thumbs, Edge) = (unit, new ThumbSet(unit.Thumbs, unit.Keys), unit == DeviceUnit.Rugged ? EdgeGrip.Rugged : EdgeGrip.Pda);
            if (unit.Grip is { } grip)
            {
                Closed = new float[4, 3];
                for (int f = 0; f < 4; f++) for (int j = 0; j < 3; j++) Closed[f, j] = grip.Closed[f][j];
            }
            ClosedAll = [.. Closed.Cast<float>()];
        }
    }

    private static Fit _now = new(DeviceUnit.Pda); // the player's own hands
    private readonly Fit? _own; // those of somebody else, who may hold another device
    private Fit On => _own ?? _now;

    /// <summary>From here on both of the player's hands are made for this device.</summary>
    public static void Use(DeviceUnit unit)
    {
        if (_now.Unit != unit) _now = new Fit(unit);
    }

    /// <summary>A whole hand, written for the left one: the wrist, its turn, the bend of three joints for each finger, and the thumb.</summary>
    private readonly record struct Shape(Vector3 Wrist, Quaternion Hand, float[] Fingers, ThumbPose Thumb)
    {
        /// <summary>Goes past b when t is more than 1.</summary>
        public static Shape Blend(in Shape a, in Shape b, float t)
        {
            if (t == 0f) return a;
            var fingers = new float[12];
            for (int i = 0; i < 12; i++) fingers[i] = a.Fingers[i] + (b.Fingers[i] - a.Fingers[i]) * t;
            static float Way(float from, float to, float t) => from + (to - from) * t;
            return new(Vector3.LerpUnclamped(a.Wrist, b.Wrist, t), UnityEngine.Quaternion.SlerpUnclamped(a.Hand, b.Hand, t), fingers,
                new(UnityEngine.Quaternion.SlerpUnclamped(a.Thumb.Root, b.Thumb.Root, t), Way(a.Thumb.Curl1, b.Thumb.Curl1, t), Way(a.Thumb.Curl2, b.Thumb.Curl2, t)));
        }
    }

    // For the battery change, from Maximozev's preview on the game's glove: the fingertips around a cell, and (from .work/bat3/gp.py) on the long sides of the
    // pack while it lies in the PDA. The wrists are from where the fingertips meet.
    private static readonly Shape
        Thin = new(new(-0.0925f, -0.1124f, -0.0856f), new Quaternion(-0.3434f, 0.5101f, -0.7012f, 0.3608f).normalized,
            [40.5f, 37.6f, 24.4f, 39.6f, 30.6f, 19.9f, 37.2f, 30.3f, 19.7f, 37.2f, 30.3f, 19.7f], new(new Quaternion(0.4859f, 0.2751f, 0.1257f, 0.8200f).normalized, 16.2f, 15.8f)),
        Wide = new(new(-0.0864f, -0.1059f, -0.0748f), new Quaternion(-0.3546f, 0.5568f, -0.6906f, 0.2955f).normalized,
            [42.8f, 29.0f, 23.5f, 45.1f, 44.5f, 24.3f, 51.6f, 29.8f, 28.5f, 31.0f, 22.5f, 18.5f], new(new Quaternion(0.7320f, 0.2441f, 0.1989f, 0.6041f).normalized, -1.9f, 3.1f));

    /// <summary>
    /// The fingers around the edge of the case that is up during the battery change, and the thumb on the middle of the cover: closed, and slid open. The
    /// wrists are from the battery's place. The thumb has five places on the way from closed to open, and one above the cover at both ends.
    /// </summary>
    private sealed record EdgeGrip(Shape Shut, Shape Open, ThumbPose[] Thumbs, ThumbPose AboveShut, ThumbPose AboveOpen)
    {
        // From .work/bat3/edgep.py. The rugged one's edge is 6 mm nearer to the battery.
        public static readonly EdgeGrip
            Pda = new(new(new(-0.1202f, -0.0810f, -0.0493f), new Quaternion(-0.5362f, 0.6441f, -0.4734f, 0.2710f).normalized,
                    [41.3f, 26.4f, 20.2f, 46.3f, 26.6f, 31.4f, 41.9f, 40.9f, 11.5f, 42.5f, 39.6f, 5.1f], default),
                new(new(-0.1377f, -0.0805f, -0.0560f), new Quaternion(-0.4800f, 0.6813f, -0.4608f, 0.3050f).normalized,
                    [24.9f, 32.0f, 32.6f, 37.5f, 26.4f, 23.3f, 35.3f, 37.3f, 19.8f, 43.0f, 30.0f, 6.5f], default),
                [
                    new(new Quaternion(0.4142f, 0.3440f, 0.1669f, 0.8260f).normalized, 15.6f, 3.8f),
                    new(new Quaternion(0.3683f, 0.3868f, 0.1461f, 0.8327f).normalized, 19.2f, 11.2f),
                    new(new Quaternion(0.3538f, 0.4185f, 0.1666f, 0.8197f).normalized, 14.4f, 15.0f),
                    new(new Quaternion(0.3562f, 0.4481f, 0.1744f, 0.8012f).normalized, 12.0f, 15.3f),
                    new(new Quaternion(0.3566f, 0.4655f, 0.1977f, 0.7855f).normalized, 8.8f, 9.7f),
                ],
                new(new Quaternion(0.3346f, 0.4087f, -0.0271f, 0.8487f).normalized, 37.1f, 15.0f), new(new Quaternion(0.2494f, 0.5324f, 0.0206f, 0.8086f).normalized, 28.0f, 26.5f));
        public static readonly EdgeGrip
            Rugged = new(new(new(-0.1188f, -0.0842f, -0.0529f), new Quaternion(-0.5370f, 0.6121f, -0.4910f, 0.3097f).normalized,
                    [49.8f, 16.9f, 21.1f, 47.8f, 37.8f, 10.9f, 39.5f, 41.5f, 28.8f, 29.0f, 35.6f, 6.4f], default),
                new(new(-0.1359f, -0.0808f, -0.0605f), new Quaternion(-0.4477f, 0.6553f, -0.5135f, 0.3263f).normalized,
                    [31.5f, 25.3f, 26.8f, 38.7f, 32.3f, 26.4f, 30.8f, 45.9f, 23.6f, 18.6f, 47.5f, 14.1f], default),
                [
                    new(new Quaternion(0.3674f, 0.3770f, 0.1646f, 0.8341f).normalized, 11.0f, 5.1f),
                    new(new Quaternion(0.3516f, 0.4126f, 0.1257f, 0.8309f).normalized, 14.4f, 14.5f),
                    new(new Quaternion(0.3431f, 0.4376f, 0.1140f, 0.8233f).normalized, 14.2f, 18.6f),
                    new(new Quaternion(0.3513f, 0.4664f, 0.1012f, 0.8055f).normalized, 14.2f, 17.7f),
                    new(new Quaternion(0.2973f, 0.4715f, 0.1303f, 0.8199f).normalized, 15.3f, 10.2f),
                ],
                new(new Quaternion(0.2818f, 0.4367f, -0.0356f, 0.8536f).normalized, 32.8f, 18.8f), new(new Quaternion(0.2040f, 0.5214f, -0.0439f, 0.8274f).normalized, 32.6f, 23.3f));

        /// <param name="cover">How far it is open, 0 to 1.</param>
        /// <param name="lift">1: the thumb is off it.</param>
        public Shape At(float cover, float lift)
        {
            float at = cover * (Thumbs.Length - 1);
            int i = Math.Min((int)at, Thumbs.Length - 2);
            ThumbPose on = ThumbPose.Blend(Thumbs[i], Thumbs[i + 1], at - i);
            return Shape.Blend(Shut, Open, cover) with { Thumb = ThumbPose.Blend(on, ThumbPose.Blend(AboveShut, AboveOpen, cover), lift) };
        }
    }

    // Around the two kinds of USB sticks, the metal one and the one with the slider, from .work/stick/right.py: thumb and forefinger on the wide sides, the other fingers behind.
    // Here the space is that of the stick itself. The elbow is the right one while the stick is at the port.
    private static readonly (Shape Hand, Vector3 Elbow)[] Sticks =
    [
        (new(new(-0.1408f, -0.0112f, -0.0284f), new Quaternion(-0.3326f, 0.8687f, 0.1960f, 0.3103f).normalized,
            [53.4f, 51.0f, 35.6f, 62.4f, 61.6f, 40.3f, 40.9f, 40.4f, 26.4f, 40.5f, 39.9f, 26.1f], new(new Quaternion(0.3894f, 0.3007f, 0.2662f, 0.8289f).normalized, 1.3f, 50.3f)), new(0.42f, -1.79f, -1.19f)),
        (new(new(-0.1403f, 0.0129f, -0.0312f), new Quaternion(-0.2676f, 0.8866f, 0.1574f, 0.3428f).normalized,
            [54.0f, 55.0f, 20.6f, 68.0f, 59.3f, 39.1f, 51.4f, 44.8f, 29.6f, 51.7f, 45.1f, 29.8f], new(new Quaternion(0.3987f, 0.4455f, 0.1138f, 0.7935f).normalized, 45.2f, 11.1f)), new(0.04f, -3.08f, -0.35f)),
    ];

    // The left hand's thumb while it is off the case, on the way to its lower edge.
    private static readonly ThumbPose InTheAir = new(new Quaternion(0.7376f, 0.4500f, 0.1685f, 0.4744f).normalized, 12.3f, 32.8f);

    /// <summary>Where the fingertips hold the USB stick that is all the way in, on this device.</summary>
    public static Vector3 StickAt(DeviceUnit unit) => unit.Usb is { } port ? new(port.X, port.Y + StickMotion.HeldAbove, 0f) : Vector3.zero;

    /// <summary>The middle of the battery in the PDA.</summary>
    public static readonly Vector3 Slot = new(0f, -0.030f, 0.003f);

    // How the right hand lies at the battery, from .work/bat2/pose3.py: there its wrist is straight.
    private static readonly Quaternion AtWork = Quaternion.Euler(12.8f, -7.2f, -6.6f);

    /// <summary>From the case to the hands that hold it, when it lies the other way round in them, 0 to 1: its upper edge came towards the player.</summary>
    private static Quaternion TurnedOver(float over) => Quaternion.AngleAxis(180f * over, Vector3.right);

    private static readonly ThumbPose Flat = new(new Quaternion(0.5809f, 0.3853f, -0.047f, 0.7155f).normalized, 0f, 0f);
    private static readonly Quaternion WristRest = new Quaternion(-0.718f, -0.013f, -0.038f, 0.695f).normalized;

    private readonly float _side;
    private readonly Transform _upper, _fore1, _fore2, _fore3, _palm;
    private readonly Transform[,] _fingers = new Transform[5, 3];
    private readonly Transform[] _all;
    private readonly Quaternion[] _game, _before;
    private readonly float _upperLength, _foreLength;
    private Quaternion _upperSet, _palmSet;
    private Vector3 _shoulderRest, _shoulderSet, _shift;

    // A calm copy of the game's shoulder, as seen from the head: see Steady.
    private Vector3 _head, _calmShoulder;
    private Quaternion _heading;
    private float _calm, _calmBlend;
    private bool _calmKnown;

    /// <param name="own">What is in these hands, when they are not the player's own.</param>
    public ArmPoser(Player player, bool left, DeviceUnit? own = null)
    {
        _own = own == null ? null : new Fit(own);
        _side = left ? 1f : -1f;
        string s = left ? "L" : "R";
        _upper = player.PlayerBones.Upperarms[left ? 0 : 1];
        var bones = new Dictionary<string, Transform>();
        Collect(_upper, bones);
        Transform Find(string end) => bones.FirstOrDefault(b => b.Key.EndsWith(end, StringComparison.Ordinal)).Value
            ?? throw new InvalidOperationException($"Arm bone '{end}' was not found under '{_upper.name}'");
        _fore1 = Find(s + "Forearm1");
        _fore2 = Find(s + "Forearm2");
        _fore3 = Find(s + "Forearm3");
        _palm = Find(s + "Palm");
        for (int f = 0; f < 5; f++)
            for (int j = 0; j < 3; j++) _fingers[f, j] = Find($"{s}Digit{f + 1}{j + 1}");

        _all = [_upper, _fore1, _fore2, _fore3, _palm, .. _fingers.Cast<Transform>()];
        _game = new Quaternion[_all.Length];
        _before = new Quaternion[_all.Length];
        _upperLength = _fore1.localPosition.magnitude;
        _foreLength = _fore2.localPosition.magnitude + _fore3.localPosition.magnitude + _palm.localPosition.magnitude;
        Begin();
    }

    /// <summary>The PDA is about to be taken out: from here on the arm is ours.</summary>
    public void Begin()
    {
        for (int i = 0; i < _all.Length; i++) _before[i] = _all[i].localRotation;
        _shoulderRest = _shoulderSet = _upper.localPosition;
        _calmKnown = false;
    }

    /// <summary>The player's body, and with it the arm, is still there.</summary>
    public bool IsAlive => _upper != null && _palm != null;

    /// <summary>Every bone by its name, in one pass.</summary>
    private static void Collect(Transform t, Dictionary<string, Transform> bones)
    {
        bones.TryAdd(t.name, t);
        for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), bones);
    }

    public Transform Palm => _palm;
    public Vector3 PalmAt => _palm.position;
    public Vector3 ElbowAt => _fore1.position;
    public Vector3 ShoulderAt => _upper.position;
    /// <summary>The same without what it was moved by for the hand to reach the PDA.</summary>
    public Vector3 ShoulderAtRest => (Vector3)_upper.localPosition is var at && at == _shoulderSet ? _upper.parent.TransformPoint(_shoulderRest) : _upper.position;
    public (float Upper, float Fore) Lengths => (_upperLength, _foreLength);

    /// <summary>How far the whole arm had to be moved for the hand to reach the PDA, in metres.</summary>
    public float Pulled { get; private set; }

    /// <summary>The game shrinks the first-person arms depending on the field of view.</summary>
    public float Scale { get { Vector3 s = _palm.lossyScale; return (s.x + s.y + s.z) / 3f; } }

    /// <summary>
    /// To be called before Hold. Running, the game swings the shoulders. With the hands kept on the PDA, all of that
    /// ends up in the elbows, so they flap around. Hold then starts from a calm copy that only follows slowly.
    /// </summary>
    /// <param name="amount">0: the game's own shoulder, 1: the calm copy.</param>
    /// <param name="rate">How quickly the copy follows, per second.</param>
    public void Steady(Vector3 head, Quaternion heading, float amount, float rate, float seconds)
    {
        (_head, _heading, _calm) = (head, heading, amount);
        _calmBlend = 1f - Mathf.Exp(-rate * seconds);
    }

    /// <summary>How far the game's shoulder was from its calm copy, in metres.</summary>
    public float Swung { get; private set; }

    private void Calm(float weight)
    {
        Vector3 at = _upper.position, shoulder = Quaternion.Inverse(_heading) * (at - _head);
        if (!_calmKnown) { _calmKnown = true; _calmShoulder = shoulder; }
        _calmShoulder = Vector3.Lerp(_calmShoulder, shoulder, _calmBlend);
        Swung = _calm * Vector3.Distance(shoulder, _calmShoulder);
        if (_calm > 0f) _upper.position = _head + _heading * Vector3.Lerp(shoulder, _calmShoulder, _calm * weight);
    }

    /// <summary>The fingers stay closed around the case this much, 0 to 1, also while the arm is the game's.</summary>
    public float Firm { get; set; }

    /// <summary>Moves the hand so that a PDA held in it is at the given place. elbowHint is written for the left arm, in the space of frame.</summary>
    /// <param name="slide">How far up along the edge the hand is, see Slides.</param>
    public void Hold(Vector3 device, Quaternion rotation, float grip, float weight, Quaternion frame, Vector3 elbowHint, ThumbPose pose, float slide = 0f)
    {
        Transform body = _upper.parent;
        // The game shrinks the arms in depth, by a fifth at a wide field of view. What the hand holds shrinks with
        // it, so the way from the PDA to the wrist does too. One average size for it left the right hand 12 mm inside the case.
        Vector3 toWrist = body.TransformVector(Quaternion.Inverse(body.rotation) * (rotation * (WristFromDevice() + new Vector3(0f, slide, 0f))));
        Move(device + toWrist, rotation * HandInDevice(), grip, weight, frame, elbowHint, pose);
    }

    /// <summary>The left hand has the PDA alone and is on its way to its lower grip, see DeviceUnit.LowGrip. The PDA stays where Hold would have it.</summary>
    /// <param name="low">1: all the way there.</param>
    public void HoldLow(Transform device, float low, Vector3 at, Quaternion rotation, float grip, float weight, Quaternion frame, Vector3 elbowHint, ThumbPose pose)
    {
        if (On.Unit.LowGrip is not { Hand: var h } to) return;
        On.Low ??= new(new(to.X, to.Y, to.Z), new Quaternion(h.X, h.Y, h.Z, h.W).normalized, [.. to.Closed.SelectMany(f => f)], ThumbSet.Of(On.Unit.LowThumb));
        Shape shape = Shape.Blend(new(WristFromDevice(), HandInDevice(), On.ClosedAll, pose), On.Low.Value, low);
        // The fingers come off the case a little and land again one after the other, the index finger first.
        for (int f = 0; low < 1f && f < 4; f++)
        {
            float own = Mathf.Clamp01(low * 1.36f - 0.12f * f), lift = 4f * own * (1f - own);
            for (int j = 0; j < 3; j++) shape.Fingers[f * 3 + j] = Mathf.Lerp(On.ClosedAll[f * 3 + j], On.Low.Value.Fingers[f * 3 + j], own) - lift * (j == 0 ? 5f : 2f);
        }
        Move(at + Sized(rotation * shape.Wrist), rotation * shape.Hand, grip, weight, frame, elbowHint, shape.Thumb, shape.Fingers);
        Quaternion toHand = Quaternion.Inverse(shape.Hand);
        device.localPosition = toHand * -shape.Wrist;
        device.localRotation = toHand;
    }

    /// <summary>The left hand has the PDA alone and is on its way around the corner to its lower edge, see DeviceUnit.Cradle. The PDA stays where Hold would have it.</summary>
    /// <param name="there">1: all the way there.</param>
    public void HoldCradle(Transform device, float there, Vector3 at, Quaternion rotation, float grip, float weight, Quaternion frame, Vector3 elbowHint, ThumbPose pose)
    {
        if (On.Unit.Cradle is not { Hand: var h } to) return;
        On.Cradle ??= new(new(to.X, to.Y, to.Z), new Quaternion(h.X, h.Y, h.Z, h.W).normalized, [.. to.Closed.SelectMany(f => f)], ThumbSet.Of(On.Unit.CradleThumb));
        Shape end = On.Cradle.Value, shape = Shape.Blend(new(WristFromDevice(), HandInDevice(), On.ClosedAll, pose), end, there);
        // Around the corner and not through it, with the thumb in the air.
        float around = 4f * there * (1f - there);
        shape = shape with { Wrist = shape.Wrist + new Vector3(-0.045f, -0.072f, 0f) * around, Thumb = ThumbPose.Blend(shape.Thumb, InTheAir, Mathf.Min(1f, 1.4f * around)) };
        // The fingers open and close again one after the other, the index finger first.
        for (int f = 0; there is > 0f and < 1f && f < 4; f++)
        {
            float own = Mathf.Clamp01(there * 1.24f - 0.08f * f), lift = 56f * own * (1f - own);
            for (int j = 0; j < 3; j++) shape.Fingers[f * 3 + j] = Mathf.Lerp(On.ClosedAll[f * 3 + j], end.Fingers[f * 3 + j], own) - lift * (j == 0 ? 1f : 0.4f);
        }
        _spreads = 1f - there;
        Move(at + Sized(rotation * shape.Wrist), rotation * shape.Hand, grip, weight, frame, Vector3.Lerp(elbowHint, PdaPoses.Way(On.Unit.CradleElbow), there), shape.Thumb, shape.Fingers);
        _spreads = 1f;
        Quaternion toHand = Quaternion.Inverse(shape.Hand);
        device.localPosition = toHand * -shape.Wrist;
        device.localRotation = toHand;
    }

    /// <summary>
    /// The game shrinks the arms in depth, and what they hold with them. The way from the PDA to the wrist shrinks as well.
    /// </summary>
    private Vector3 Sized(Vector3 way) => _upper.parent is var body ? body.TransformVector(Quaternion.Inverse(body.rotation) * way) : way;

    /// <summary>The PDA in the left hand, which holds it as always, but the other way round.</summary>
    /// <param name="over">1: its back is up, and the thumb lies on that.</param>
    public void PutOver(Transform device, float over)
    {
        Quaternion toHand = Quaternion.Inverse(HandInDevice());
        device.localPosition = toHand * -WristFromDevice();
        device.localRotation = toHand * Quaternion.Inverse(TurnedOver(over));
    }

    /// <summary>
    /// Where the right hand's wrist belongs at the battery and how the hand lies there, from the battery's place in a PDA with its back up,
    /// and the hand itself: what it holds is drawn from it, see BatteryBay.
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

    private float _spreads = 1f; // how much of the forefinger's way to the side, see Grip.Aside

    /// <summary>The right hand at one moment of a battery change, while it is off its grip.</summary>
    /// <param name="arm">The wrist of the free arm.</param>
    /// <param name="thumb">On its rest.</param>
    /// <param name="next">Out of view, when the hand sinks there or comes from there.</param>
    /// <returns>What it takes to draw what the hand holds.</returns>
    public Carry Work(Transform device, in ChangeState now, Vector3 arm, float grip, float weight, Quaternion frame, Vector3 elbowHint, ThumbPose thumb, Place next)
    {
        Shape holds = new(WristFromDevice(), HandInDevice(), On.ClosedAll, thumb), works = Shape.Blend(Thin, Wide, now.Gap);
        if (now.Edge > 0f) works = Shape.Blend(works, On.Edge.At(now.Cover, now.Lift), now.Edge);
        // The hand turns around where its fingertips meet, so what they hold or touch stays there.
        Quaternion toHands = TurnedOver(now.Turn), lies = (Quaternion)device.rotation * toHands, space = (Quaternion)device.rotation * TurnedOver(1f), turned = Quaternion.Euler(now.Pitch, now.Yaw, now.Roll) * AtWork, hand = turned * Mirrored(works.Hand);
        Vector3 wrist = new Vector3(now.X, now.Y, now.Z) + turned * new Vector3(-works.Wrist.x, works.Wrist.y, works.Wrist.z);
        Vector3 from = device.TransformPoint(toHands * holds.Wrist);
        Vector3 to = device.TransformPoint(Slot) + (UnityEngine.Vector3)Sized(space * wrist);
        Shape shape = Shape.Blend(holds, works, now.Work);
        if (now.Loose != 0f)
        {
            float bent = 1f - now.Loose, kept = 1f - now.Loose * (1f - now.Keep);
            shape = shape with { Fingers = shape.Fingers.Select((bend, i) => bend * (i < 6 ? bent : kept)).ToArray() };
        }
        if (now.Fist > 0f || now.Keep > 0f)
        {
            // It closes around the cells it has. The ring and the little finger may already hold one while the others open again.
            float fist = now.Fist, keep = now.Keep;
            ThumbPose t = shape.Thumb;
            // Reaching for the next one the thumb goes out as far as the fingers.
            float aside = 30f * now.Loose * keep;
            shape = shape with
            {
                Fingers = shape.Fingers.Select((bend, i) => bend + BatteryGrip.More(i, i < 6 ? fist : keep)).ToArray(),
                Thumb = new(t.Root * Quaternion.Euler(0f, aside, -aside) * Quaternion.Euler(BatteryGrip.More(12, fist), BatteryGrip.More(13, fist), BatteryGrip.More(14, fist)), t.Curl1 + BatteryGrip.More(15, fist), t.Curl2 + BatteryGrip.More(16, fist)),
            };
        }
        Vector3 elbow = Vector3.Lerp(elbowHint, Vector3.Lerp(PdaPoses.WorkElbow, PdaPoses.PocketElbow, now.Free), now.Work * (1f - next.Near));
        _spreads = 1f - now.Work; // around a battery the forefinger lies beside the others
        Move(Vector3.Lerp(Vector3.Lerp(from, Vector3.Lerp(to, arm, now.Free), now.Work), next.Wrist, next.Near), Quaternion.identity, grip, weight, frame, elbow, shape.Thumb, shape.Fingers,
            new Mix(lies * holds.Hand, space * hand, now.Arm, now.Free, now.Work, next.Hand, next.Near));
        _spreads = 1f;
        return new(_palm, wrist, hand, Mathf.Clamp01(100f * Mathf.Max(now.Free, Mathf.Max(1f - now.Work, Mathf.Max(next.Near, 1f - weight)))));
    }

    /// <summary>The right hand at one moment of plugging the USB stick in or pulling it out. The left one has the case.</summary>
    /// <param name="arm">The wrist of the free arm.</param>
    /// <param name="next">Out of view, where the hand sinks to. How far it is comes from the movement as well.</param>
    /// <param name="lowElbow">Where its elbow points there.</param>
    /// <returns>What it takes to draw the stick in the hand.</returns>
    public Carry Plug(Transform device, in StickState now, Vector3 arm, float grip, float weight, Quaternion frame, Vector3 elbowHint, Vector3 lowElbow, ThumbPose thumb, Place next)
    {
        float sunk = Mathf.Max(next.Near, now.Sunk);
        (float x, float y, float z) = On.Unit.JoinsFrom;
        (Shape stick, Vector3 atPort) = Sticks[DriveShapes.IsSlider(now.Drive) ? 1 : 0];
        // The stick turns around the fingertips, with the hand.
        Quaternion lies = device.rotation, turned = Quaternion.Euler(now.Pitch, now.Yaw, now.Roll), hand = turned * Mirrored(stick.Hand);
        Vector3 wrist = new Vector3(now.X, now.Y, now.Z) + turned * new Vector3(-stick.Wrist.x, stick.Wrist.y, stick.Wrist.z);
        Vector3 from = device.TransformPoint(WristFromDevice() + new Vector3(x, y, z) * now.Off);
        Vector3 to = device.TransformPoint(StickAt(On.Unit)) + (UnityEngine.Vector3)Sized(lies * wrist);
        Shape shape = Shape.Blend(new(WristFromDevice(), HandInDevice(), On.ClosedAll, thumb), stick, now.Work);
        Vector3 elbow = Vector3.Lerp(Vector3.Lerp(elbowHint, Vector3.Lerp(atPort, PdaPoses.PocketElbow, now.Free), now.Work), lowElbow, sunk);
        _spreads = 1f - now.Work;
        Move(Vector3.Lerp(Vector3.Lerp(from, Vector3.Lerp(to, arm, now.Free), now.Work), next.Wrist, sunk), Quaternion.identity, grip * now.Grip, weight, frame, elbow, shape.Thumb, shape.Fingers,
            new Mix(lies * HandInDevice(), lies * hand, now.Arm, now.Free, now.Work, next.Hand, sunk));
        _spreads = 1f;
        return new(_palm, wrist, hand, Mathf.Clamp01(100f * Mathf.Max(now.Free, Mathf.Max(1f - now.Work, Mathf.Max(sunk, 1f - weight)))));
    }

    /// <summary>The turn of a left hand for this one: seen in a mirror, with the bone's own z the other way.</summary>
    private Quaternion Mirrored(Quaternion q) => _side > 0f ? q : new Quaternion(q.x, -q.y, -q.z, q.w) * new Quaternion(0f, 1f, 0f, 0f);

    /// <summary>Somewhere else the hand is on its way to, in the world, and how far it is, 0 to 1.</summary>
    public readonly record struct Place(Vector3 Wrist, Quaternion Hand, float Near);

    /// <summary>Puts the hand somewhere beside or on the PDA, which the other hand holds. All in the PDA's own space.</summary>
    public void Touch(Transform device, Vector3 wrist, Quaternion hand, float grip, float weight, Quaternion frame, Vector3 elbowHint, ThumbPose pose, Place next)
    {
        Quaternion lies = device.rotation;
        Move(Vector3.Lerp(device.TransformPoint(wrist), next.Wrist, next.Near), Quaternion.Slerp(lies * hand, next.Hand, next.Near), grip, weight, frame, elbowHint, pose);
    }

    /// <summary>The hand somewhere without the PDA, on top of what Hold or the game made of the arm. All in the world, the fingers open.</summary>
    /// <param name="near">0: the arm as it was, 1: all of it is there.</param>
    /// <param name="elbow">Which way the elbow goes.</param>
    /// <param name="shift">What the shoulder moves by, out of the view.</param>
    public void Lay(Vector3 wrist, Quaternion hand, float near, Vector3 elbow, Vector3 shift)
    {
        (_calm, _calmBlend, _shift) = (0f, 0f, Quaternion.Inverse(_upper.parent.rotation) * shift);
        Move(wrist, hand, 0f, near, Quaternion.identity, elbow, Flat);
        _shift = Vector3.zero;
    }

    /// <summary>Where the wrist is on the PDA, and how the hand lies, in the PDA's own space.</summary>
    public (Vector3 Wrist, Quaternion Hand) OnDevice => (WristFromDevice(), HandInDevice());

    /// <param name="grip">0: open, 1: around the PDA, -1: flat, with straight fingers.</param>
    /// <param name="fingers">Three joints of each finger when the hand is closed, else those around the case.</param>
    /// <param name="mix">Instead of hand.</param>
    private void Move(Vector3 wrist, Quaternion hand, float grip, float weight, Quaternion frame, Vector3 elbowHint, ThumbPose pose, float[]? fingers = null, Mix? mix = null)
    {
        if (weight < 1f) for (int i = 0; i < _all.Length; i++) _game[i] = _all[i].localRotation;
        Vector3 there = _upper.localPosition;
        if (there == _shoulderSet) _upper.localPosition = _shoulderRest;
        else _shoulderRest = there;
        Calm(weight);
        if (_shift != Vector3.zero) _upper.localPosition = (Vector3)_upper.localPosition + _shift;

        // Solved in the space of the shoulder, where nothing is shrunk, so once is exact.
        Transform body = _upper.parent;
        Quaternion toBody = Quaternion.Inverse(body.rotation);
        elbowHint.x *= _side;
        Vector3 hint = toBody * (frame * elbowHint), shoulder = _upper.localPosition, target = body.InverseTransformPoint(wrist), way = target - shoulder;
        // With empty hands, and when sprinting, the game pulls the shoulders back so far that the arm is too short.
        // The shoulder is out of view, so it moves forward by what is missing.
        float length = way.magnitude, missing = Mathf.Max(0f, length - (_upperLength + _foreLength) * 0.95f);
        Vector3 direction = way / Mathf.Max(length, 0.001f);
        Pulled = missing * weight;
        _upper.localPosition = _shoulderSet = shoulder + direction * Pulled;
        shoulder += direction * missing;

        float reach = Mathf.Max(length - missing, Mathf.Abs(_upperLength - _foreLength) + 0.001f);
        float along = (_upperLength * _upperLength - _foreLength * _foreLength + reach * reach) / (2f * reach);
        Vector3 elbow = shoulder + direction * along + Vector3.ProjectOnPlane(hint, direction).normalized * Mathf.Sqrt(Mathf.Max(0f, _upperLength * _upperLength - along * along));
        // An elbow is a hinge: both parts of the arm share its axis, so the arm folds there and never bends sideways.
        Vector3 up = (elbow - shoulder).normalized, fore = (target - elbow).normalized, axis = Vector3.Cross(fore, up).normalized;
        Quaternion upper = Quaternion.LookRotation(axis, Vector3.Cross(axis, -up)), lower = Quaternion.LookRotation(axis, Vector3.Cross(axis, -fore));
        // The turn of the wrist is shared between the two forearm bones, so the sleeve does not wring.
        Quaternion inFore = mix is { } mixed ? mixed.InFore(Quaternion.Inverse(lower) * toBody, Sided(WristRest)) : Quaternion.Inverse(lower) * (toBody * hand), turn = inFore * Quaternion.Inverse(Sided(WristRest));
        if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
        Quaternion half = Quaternion.AngleAxis(Mathf.Atan2(turn.x, turn.w) * Mathf.Rad2Deg, Vector3.right);

        void Set(int bone, Quaternion to)
        {
            float own = bone < 5 ? weight : Mathf.Max(weight, Firm); // the arm, and then the fingers
            _all[bone].localRotation = own < 1f ? Quaternion.Slerp(_game[bone], to, own) : to;
        }
        Set(0, upper);
        Set(1, Quaternion.Inverse(upper) * lower);
        Set(2, half);
        Set(3, half);
        Set(4, Quaternion.Inverse(half * half) * inFore);
        for (int j = 0; j < 3; j++) Set(5 + j, j == 0 ? Sided(pose.Root) : Quaternion.AngleAxis((j == 1 ? pose.Curl1 : pose.Curl2) * Mathf.Max(0f, grip), Vector3.forward));
        float curled = 1f + Mathf.Min(0f, grip);
        for (int f = 1; f < 5; f++)
            for (int j = 0; j < 3; j++)
            {
                Quaternion curl = Quaternion.AngleAxis(Mathf.Lerp(Open[j], fingers != null ? fingers[(f - 1) * 3 + j] : On.Closed[f - 1, j], grip) * curled, Vector3.forward);
                Set(5 + f * 3 + j, f == 1 && j == 0 && On.Unit.Grip is { } held ? Quaternion.AngleAxis(_side * held.Aside * _spreads * Mathf.Max(0f, grip), Vector3.up) * curl : curl);
            }
        (_upperSet, _palmSet) = (_upper.localRotation, _palm.localRotation);
    }

    /// <summary>The PDA is a child of the left palm, so it cannot drift away from the hand, whatever the game scales later.</summary>
    public void PutInHand(Transform device)
    {
        Quaternion toHand = Quaternion.Inverse(HandInDevice());
        device.SetParent(_palm, false);
        device.localPosition = toHand * -WristFromDevice();
        device.localRotation = toHand;
        device.localScale = Vector3.one;
    }

    /// <summary>The hand that holds the PDA is so far up along its edge, and the PDA stays where it is.</summary>
    public void Slid(Transform device, float slide) => device.localPosition = Quaternion.Inverse(HandInDevice()) * -(WristFromDevice() + new Vector3(0f, slide, 0f));

    /// <summary>How far the hand has to go up along the edge for what its thumb is at, in metres.</summary>
    public static float Slides(PadThumb thumb)
    {
        float slide = 0f;
        for (int i = 0; i < _now.Unit.Keys.Count; i++) slide += thumb.At(i) * _now.Unit.Keys[i].Slide;
        return slide * thumb.Lift;
    }

    /// <summary>The left thumb, on its rest, on the power button or on the keys on its side.</summary>
    /// <param name="taps">0 to 1: idle, it is lifted off its rest to tap there.</param>
    public static ThumbPose LeftThumb(ButtonPress thumb, PadThumb keys, float taps = 0f) =>
        Pressing(ThumbPose.Blend(ThumbPose.Blend(_now.Thumbs.LeftRest, _now.Thumbs.LeftHover, Mathf.Max(thumb.Hover, 0.55f * taps)), _now.Thumbs.OnPower, thumb.Press), keys, _now.Thumbs.LeftHover, _now.Thumbs.LeftHover);

    /// <summary>The right thumb, on its rest, anywhere on the pad or on the keys on its side.</summary>
    public static ThumbPose RightThumb(PadThumb thumb)
    {
        ThumbPose over = Between(thumb, _now.Thumbs.OverOk, _now.Thumbs.OverUp, _now.Thumbs.OverDown, _now.Thumbs.OverLeft, _now.Thumbs.OverRight), on = Between(thumb, _now.Thumbs.OnOk, _now.Thumbs.OnUp, _now.Thumbs.OnDown, _now.Thumbs.OnLeft, _now.Thumbs.OnRight);
        return Pressing(_now.Thumbs.RightRest, thumb, over, on);
    }

    private static ThumbPose Between(PadThumb thumb, ThumbPose middle, ThumbPose up, ThumbPose down, ThumbPose left, ThumbPose right) =>
        ThumbPose.Blend(ThumbPose.Blend(middle, thumb.X < 0f ? left : right, Mathf.Abs(thumb.X)), thumb.Y < 0f ? down : up, Mathf.Abs(thumb.Y));

    /// <summary>Between the pad and the keys beside it, each as much as the thumb is there.</summary>
    private static ThumbPose Pressing(ThumbPose rest, PadThumb thumb, ThumbPose over, ThumbPose on)
    {
        if (thumb.Lift <= 0f) return rest;
        float sum = thumb.AtPad;
        for (int i = 0; i < _now.Thumbs.OverKeys.Length; i++)
        {
            float at = thumb.At(i);
            if (at < 0.0001f) continue;
            sum += at;
            (ThumbPose[] above, ThumbPose[] down) = (_now.Thumbs.OverKeys[i], _now.Thumbs.OnKeys[i]);
            over = ThumbPose.Blend(over, above.Length == 1 ? above[0] : Between(thumb, above[0], above[1], above[2], above[3], above[4]), at / sum);
            on = ThumbPose.Blend(on, down.Length == 1 ? down[0] : Between(thumb, down[0], down[1], down[2], down[3], down[4]), at / sum);
        }
        return ThumbPose.Blend(ThumbPose.Blend(rest, over, thumb.Lift), on, thumb.Push);
    }

    /// <summary>This hand's thumb where it rests.</summary>
    public ThumbPose Resting => _side > 0f ? On.Thumbs.LeftRest : On.Thumbs.RightRest;

    /// <summary>What was set is still there: the game has not moved the arm since.</summary>
    public bool IsUntouched => _upperSet == (Quaternion)_upper.localRotation && _palmSet == (Quaternion)_palm.localRotation;

    /// <summary>The right thumb on its way (0) to lying beside the fingers, when the hand is flat (1).</summary>
    public static ThumbPose FlatThumb(ThumbPose from, float flat) => ThumbPose.Blend(from, Flat, flat);

    private Vector3 Fingers() => Fingers(_side);
    private static Vector3 Fingers(float side) => new(side * Mathf.Sin(FingerAngle), Mathf.Cos(FingerAngle), 0f);

    private Vector3 WristFromDevice() => Wrist(On.Unit, _side);
    private static Vector3 Wrist(DeviceUnit unit, float side) => unit.Grip is { } grip ? new Vector3(side * grip.X, grip.Y, grip.Z) :
        new Vector3(-side * PalmToSide, -PalmBelow, unit.Depth / 2f + PalmGap) - Fingers(side) * WristToPalmCentre;

    /// <summary>The device that the hands are made for now.</summary>
    public static DeviceUnit Unit => _now.Unit;
    /// <summary>From this device's left wrist to where the PDA's would be.</summary>
    public static Vector3 WristMoved => _now.Unit.Grip == null ? Vector3.zero : Wrist(DeviceUnit.Pda, 1f) - Wrist(_now.Unit, 1f);

    private Quaternion HandInDevice()
    {
        if (On.Unit.Grip is not { Hand: var h }) return HandAroundPda();
        // The right hand is the left one in a mirror, and its bones are mirrored too.
        return (_side > 0f ? new Quaternion(h.X, h.Y, h.Z, h.W) : new Quaternion(h.X, -h.Y, -h.Z, h.W) * new Quaternion(0f, 1f, 0f, 0f)).normalized;
    }

    private Quaternion HandAroundPda() => Quaternion.LookRotation(Vector3.Cross(-Fingers(), Vector3.forward), Vector3.forward);

    private Quaternion Sided(Quaternion q) => _side > 0f ? q : new Quaternion(-q.x, -q.y, q.z, q.w);

    /// <summary>Gives the bones back the way they were, in case the game does not move all of them itself.</summary>
    public void Restore()
    {
        for (int i = 0; i < _all.Length; i++)
            if (_all[i] != null) _all[i].localRotation = _before[i];
        Release();
    }

    /// <summary>Puts the shoulder back when the hand lets go of the PDA.</summary>
    public void Release()
    {
        _calmKnown = false;
        if (_upper == null || _shoulderSet == _shoulderRest) return;
        Vector3 there = _upper.localPosition;
        if (there == _shoulderSet) _upper.localPosition = _shoulderRest;
        _shoulderSet = _shoulderRest;
    }
}
