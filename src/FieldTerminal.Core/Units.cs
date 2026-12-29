using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>The devices to choose from. All of them show the same pages.</summary>
public enum PdaUnit
{
    [Description("Field PDA")] FieldPda,
    [Description("Rugged tablet")] RuggedTablet,
    [Description("Handheld console")] HandheldConsole,
}

/// <summary>A rectangle on the front, in metres: its middle, seen from the middle of the case, and its size.</summary>
public readonly record struct Area(float X, float Y, float Width, float Height)
{
    /// <param name="edge">Counts as much around it too.</param>
    public bool Covers(float x, float y, float edge = 0f) => MathF.Abs(x - X) < Width / 2f + edge && MathF.Abs(y - Y) < Height / 2f + edge;
}

/// <summary>A rotation, as a quaternion.</summary>
public readonly record struct Turn(float X, float Y, float Z, float W);

/// <summary>How a thumb lies, written the way the left hand has it.</summary>
public readonly record struct ThumbAt(Turn Root, float Curl1, float Curl2);

/// <summary>Every place that the thumbs go to.</summary>
public sealed record Thumbs(ThumbAt LeftRest, ThumbAt LeftHover, ThumbAt OnPower, ThumbAt RightRest,
    ThumbAt OverOk, ThumbAt OverUp, ThumbAt OverDown, ThumbAt OverLeft, ThumbAt OverRight, ThumbAt OnOk, ThumbAt OnUp, ThumbAt OnDown, ThumbAt OnLeft, ThumbAt OnRight);

/// <summary>How the left hand holds the case: the wrist and the hand in the case's own space, how far each finger closes, and how far the forefinger lies to the side, against the next one, in degrees. The right hand does the same, mirrored.</summary>
public sealed record Grip(float X, float Y, float Z, Turn Hand, float[][] Closed, float Aside);

/// <summary>What the right thumb steers with.</summary>
public enum PadKind
{
    /// <summary>One plate that tilts, with OK in its middle.</summary>
    Rocker,
    /// <summary>A key for each direction, and OK between them.</summary>
    Keys,
    /// <summary>A stick that leans, and is pressed down for OK.</summary>
    Stick,
}

/// <summary>
/// Everything that is different from one device to the next, and nothing else in the mod may assume. The meshes come from assets/model/build_*.py,
/// the hands from tools/hand_preview.
/// </summary>
public sealed partial record DeviceUnit
{
    public required PdaUnit Kind { get; init; }
    /// <summary>For the log.</summary>
    public required string Name { get; init; }
    /// <summary>The files inside the plugin: the mesh, and the beginning of the pictures' names.</summary>
    public required string Mesh { get; init; }
    public required string Pictures { get; init; }
    public required float Width { get; init; }
    public required float Height { get; init; }
    public required float Depth { get; init; }
    /// <summary>The glass, and how far in front of the case's middle it is: just before the case's own panel. Always the same shape, so the page is never stretched.</summary>
    public required Area Screen { get; init; }
    public float Front { get; init; } = 0.0118f;
    /// <summary>Where no drop lies on the case: what the thumbs touch, and what moves.</summary>
    public required IReadOnlyList<Area> Busy { get; init; }

    /// <summary>The camera on the back, and the lamp beside it: the middle of the glass and of the lamp's window, in metres from the middle of the case
    /// (x right, y up, z away from the player). Both look straight out of the back, along <see cref="Behind"/>. Null: it has none.</summary>
    public Vector3? Lens { get; init; }
    public Vector3? Lamp { get; init; }
    /// <summary>Which way the lens and the lamp look, in the case's own space.</summary>
    public static readonly Vector3 Behind = Vector3.UnitZ;

    public PadKind Pad { get; init; }
    /// <summary>How far the buttons go in, in metres, and how far the pad tilts, in degrees. The thumbs are fitted to these.</summary>
    public float PowerTravel { get; init; } = 0.0014f;
    public float OkTravel { get; init; } = 0.0008f;
    public float PadSink { get; init; } = 0.0003f;
    public float PadTilt { get; init; } = 4.5f;
    /// <summary>With a key for each direction: how far one leans to its outer edge while it is pressed, in degrees.</summary>
    public float KeyTilt { get; init; }

    /// <summary>The middle of the USB port's opening on the upper edge, as in layout.json. Null: it has none.</summary>
    public (float X, float Y)? Usb { get; init; }
    /// <summary>Both hands hold it so far to the right that its screen is where the PDA's is.</summary>
    public float Aside { get; init; }
    /// <summary>From how far beside its place the right hand comes to it, in metres, see HandJoin.</summary>
    public (float X, float Y, float Z) JoinsFrom { get; init; } = (0.105f, -0.030f, 0.004f);
    /// <summary>Which way the left elbow points while it is out of view, so that the wrist never bends too far on the way up.</summary>
    public (float X, float Y, float Z) LowElbow { get; init; } = (-0.8f, -2.4f, -1.7f);
    /// <summary>Which way the right elbow points, written for the left arm.</summary>
    public (float X, float Y, float Z) RightElbow { get; init; } = (-0.8f, -1f, -0.3f);
    /// <summary>So much further from the eyes while it is looked over, in metres: a wide one needs more room to be turned, see InspectMotion.</summary>
    public float Room { get; init; }
    /// <summary>What the right hand turns from its hold, half way to the glass to wipe it. Null: as with the PDA, see PdaPoses.</summary>
    public Turn? WipeTurn { get; init; }
    /// <summary>Which way the right elbow points then.</summary>
    public (float X, float Y, float Z) WipeElbow { get; init; } = (-0.41f, -2.13f, 0.47f);
    /// <summary>Null: as the PDA is held, see ArmPoser.</summary>
    public Grip? Grip { get; init; }
    public required Thumbs Thumbs { get; init; }
    /// <summary>The left hand while it holds the device alone to look it over: lower on the back, so the lens and the letters stay free. Null: it stays as it is.</summary>
    public Grip? LowGrip { get; init; }
    public ThumbAt LowThumb { get; init; }
    /// <summary>Which way the left elbow points while the back is turned to the eyes with that grip.</summary>
    public (float X, float Y, float Z) LookElbow { get; init; } = (-1.05f, -0.75f, 0.3f);
    /// <summary>The left hand while it has the device alone for the USB stick: on its lower edge, with the thumb on the front. Null: it has no port.</summary>
    public Grip? Cradle { get; init; }
    public ThumbAt CradleThumb { get; init; }
    public (float X, float Y, float Z) CradleElbow { get; init; }
    /// <summary>And while it holds the device over for a battery change.</summary>
    public (float X, float Y, float Z) ChangeElbow { get; init; } = (-0.7f, -1f, 0.3f);

    public static DeviceUnit Of(PdaUnit kind) => kind switch { PdaUnit.RuggedTablet => Rugged, PdaUnit.HandheldConsole => Console, _ => Pda };

    public static readonly DeviceUnit Pda = new()
    {
        Kind = PdaUnit.FieldPda, Name = "field PDA", Mesh = "pda.mesh", Pictures = "T_PDA",
        Width = 0.235f, Height = 0.146f, Depth = 0.022f, Screen = new(-0.0045f, 0.0012f, 0.168f, 0.1108f),
        Lens = new(-0.007f, 0.0619f, 0.0122880f), Lamp = new(0.0079f, 0.0619f, 0.0129320f), Usb = (0.0246f, 0.0789f),
        Busy = [new(0.141f, 0.01f, 0.118f, 0.064f), new(-0.104f, 0.008f, 0.018f, 0.024f)],
        // From tools/hand_preview/fit_low.py.
        LowGrip = new(-0.1761f, -0.1018f, 0.0467f, new(0.1338f, -0.6997f, -0.6832f, 0.1602f),
            [[8.3f, 0.4f, 7.3f], [13.4f, 2.0f, 8.1f], [14.2f, 4.0f, 7.4f], [14.2f, 11.0f, 4.0f]], 0f),
        LowThumb = new(new(-0.8797f, -0.3670f, 0.2827f, 0.1070f), 5.3f, 59.9f),
        // From .work/stick/cradle2.py.
        Cradle = new(0.0204f, -0.1705f, 0.0308f, new(0.6615f, -0.4732f, -0.4311f, 0.3906f),
            [[17.1f, 10.4f, 12.7f], [23.1f, 25.0f, 2.4f], [38.7f, 7.2f, -1.1f], [50.7f, 1.5f, 6.9f]], 0f),
        CradleThumb = new(new(0.8760f, 0.4338f, -0.1343f, 0.1625f), 26.2f, 37.5f), CradleElbow = (-1.41f, -1.89f, -0.63f),
        Thumbs = new(
            LeftRest: new(new(0.934f, 0.3456f, -0.089f, 0.0185f), 8.6f, 41.1f),
            LeftHover: new(new(0.7495f, 0.407f, 0.1036f, 0.5118f), 18.3f, 40.8f),
            OnPower: new(new(0.8098f, 0.4918f, 0.0253f, 0.3188f), 41.4f, 41.2f),
            RightRest: new(new(0.9015f, 0.3998f, -0.0681f, 0.1512f), 22.1f, 25.4f),
            OverOk: new(new(0.7421f, 0.4055f, 0.0742f, 0.5286f), 32.6f, 32.1f),
            OverUp: new(new(0.8354f, 0.4251f, 0.0292f, 0.3471f), 28.8f, 22.0f),
            OverDown: new(new(0.7991f, 0.4214f, 0.1061f, 0.4154f), 28.5f, 43.4f),
            OverLeft: new(new(0.7872f, 0.3802f, 0.0997f, 0.4753f), 23.6f, 38.9f),
            OverRight: new(new(0.7126f, 0.4861f, 0.0271f, 0.5051f), 44.7f, 36.3f),
            OnOk: new(new(0.8047f, 0.3579f, 0.0829f, 0.4663f), 15.4f, 59.1f),
            OnUp: new(new(0.8579f, 0.3635f, 0.0379f, 0.3611f), 14.3f, 47.0f),
            OnDown: new(new(0.8673f, 0.4737f, 0.073f, 0.1341f), 33.7f, 45.0f),
            OnLeft: new(new(0.8457f, 0.3685f, 0.078f, 0.3781f), 16.0f, 56.4f),
            OnRight: new(new(0.7672f, 0.4633f, 0.0176f, 0.4433f), 36.9f, 53.1f)),
        Keys = PdaKeys,
    };

    // The hands of these two are in Units.Hands.cs, which tools/hand_preview/write_units.py writes.
    public static readonly DeviceUnit Rugged = new()
    {
        Kind = PdaUnit.RuggedTablet, Name = "rugged tablet", Mesh = "rugged.mesh", Pictures = "T_Rugged",
        Width = 0.246f, Height = 0.146f, Depth = 0.022f, Screen = new(-0.012875f, 0f, 0.17675f, 0.1165708f), Front = 0.0130f,
        Lens = new(-0.0075f, 0.0565f, 0.0124f), Lamp = new(0.0087f, 0.0565f, 0.0131f), Usb = (0.0300f, 0.0744f),
        Busy = [new(0.1035f, -0.022f, 0.036f, 0.036f), new(-0.1158f, -0.014f, 0.014f, 0.020f), new(-0.1158f, 0.0358f, 0.012f, 0.016f)],
        // From tools/hand_preview/fit_low.py.
        LowGrip = new(-0.1874f, -0.0976f, 0.0397f, new(0.1541f, -0.6996f, -0.6873f, 0.1203f),
            [[12.0f, 3.2f, 12.6f], [18.8f, 2.5f, 8.8f], [9.9f, 25.1f, 10.8f], [6.0f, 34.7f, 36.0f]], 0f),
        LowThumb = new(new(0.8033f, 0.5380f, -0.2433f, 0.0781f), 31.4f, 54.1f),
        Cradle = new(0.0286f, -0.1489f, 0.0148f, new(0.6514f, -0.3131f, -0.4309f, 0.5404f),
            [[26.3f, 15.9f, 4.8f], [22.1f, 40.7f, 11.0f], [39.1f, 10.9f, 5.2f], [34.4f, 37.1f, 0.2f]], 0f),
        CradleThumb = new(new(0.8111f, 0.5694f, 0.0334f, 0.1300f), 46.8f, 18.7f), CradleElbow = (-0.93f, -2.90f, 0.61f),
        Pad = PadKind.Keys, OkTravel = 0.0009f, PadSink = 0.0009f, PadTilt = 0f, KeyTilt = 5f, Keys = RuggedKeys, Steers = 0, Swipes = 0, Aside = 0.008375f, JoinsFrom = (0.085f, -0.030f, 0.030f), LowElbow = (1.25f, -3.71f, -11.34f), RightElbow = (-0.8f, -1.35f, -0.3f), LookElbow = (-1.03f, -0.66f, -0.68f), ChangeElbow = (-0.6f, -1.2f, 0.2f), Room = 0.008f, WipeTurn = RuggedWipeTurn, WipeElbow = RuggedWipeElbow, Grip = RuggedGrip, Thumbs = RuggedThumbs,
    };

    public static readonly DeviceUnit Console = new()
    {
        Kind = PdaUnit.HandheldConsole, Name = "handheld console", Mesh = "console.mesh", Pictures = "T_Console",
        Width = 0.292f, Height = 0.114f, Depth = 0.022f, Screen = new(0f, 0.001f, 0.1455596f, 0.096f), Front = 0.0124f,
        // Sticks, touch pads, the cross, the four keys and the power button with its lights.
        Busy = [new(-0.1f, 0.024f, 0.028f, 0.028f), new(0.1f, 0.024f, 0.028f, 0.028f), new(-0.133f, -0.003f, 0.014f, 0.034f), new(-0.1262f, 0.037f, 0.024f, 0.024f), new(0.125f, 0.037f, 0.028f, 0.028f),
            new(-0.0985f, -0.006f, 0.032f, 0.028f), new(0.0985f, -0.006f, 0.032f, 0.028f), new(-0.0985f, -0.033f, 0.017f, 0.008f), new(0.0985f, -0.033f, 0.017f, 0.008f), new(-0.109f, 0.048f, 0.010f, 0.006f), new(0.109f, 0.048f, 0.010f, 0.006f)],
        Pad = PadKind.Stick, PadTilt = 12f, Room = 0.034f, WipeTurn = ConsoleWipeTurn, WipeElbow = ConsoleWipeElbow, Grip = ConsoleGrip, Thumbs = ConsoleThumbs, Keys = ConsoleKeys, Steers = 8,
    };
}

/// <summary>What has to happen next for another device to be in the player's hands.</summary>
public enum SwapStep { None, PutAway, Change, TakeOut, GiveUp }

/// <summary>
/// Another device was chosen. If one is out it is put away first, the way it always is, and the new one is taken out after it. Whatever is chosen
/// meanwhile, the last choice counts. If the hands are needed for something else the new one stays away, and is the one that comes out next time.
/// </summary>
public sealed class UnitSwap
{
    /// <summary>The choice has to stand for so long: on the settings page the player steps through them.</summary>
    public const float Settle = 0.45f;
    /// <summary>The hands may be busy for so long before the new one stays away.</summary>
    public const float Patience = 3f;

    private float _steady, _waited;
    private PdaUnit _wanted;

    /// <summary>The device that there is now, in the hands or out of sight.</summary>
    public PdaUnit Shown { get; private set; }
    /// <summary>From the moment the old one goes away until the new one comes out.</summary>
    public bool IsOn { get; private set; }

    /// <summary>A device was made: there is nothing to change about it.</summary>
    public void Made(PdaUnit unit) => Shown = unit;

    /// <summary>The player takes out a device that is not the one lying ready: it comes out as soon as it is there.</summary>
    public void Call() => (IsOn, IsCalled, _waited) = (true, true, 0f);
    /// <summary>Asked for while a weapon is in the hands, which goes away for it. After a change of the device they are empty instead.</summary>
    public bool IsCalled { get; private set; }

    /// <summary>The player wants it away, or the hands do something else: nothing comes out by itself. False: nothing was going on.</summary>
    public bool Cancel()
    {
        bool was = IsOn;
        IsOn = false;
        return was;
    }

    /// <param name="wanted">What is chosen now.</param>
    /// <param name="away">It is out of sight, and the hands are off it.</param>
    /// <param name="held">It is in the hands and at rest.</param>
    /// <param name="ready">The chosen one can be shown.</param>
    /// <param name="free">The hands could take one out now.</param>
    public SwapStep Step(PdaUnit wanted, bool away, bool held, bool ready, bool free, float seconds)
    {
        _steady = wanted == _wanted ? _steady + seconds : 0f;
        _wanted = wanted;
        if (!away)
        {
            if (IsOn || !held || wanted == Shown || _steady < Settle) return SwapStep.None;
            (IsOn, IsCalled, _waited) = (true, false, 0f);
            return SwapStep.PutAway;
        }
        if (wanted != Shown)
        {
            if (!ready) return SwapStep.None;
            Shown = wanted;
            return SwapStep.Change;
        }
        if (!IsOn) return SwapStep.None;
        if (!free)
        {
            _waited += seconds;
            if (_waited < Patience) return SwapStep.None;
            IsOn = false;
            return SwapStep.GiveUp;
        }
        IsOn = false;
        return SwapStep.TakeOut;
    }
}
