using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>The two USB sticks, after the game's own Secure Flash drive and Sliderkey.</summary>
public enum UsbDrive { Key, Slider }

public enum StickCue { Turn, Leave, Take, In, Grab, Out, Stow, Hold }

/// <summary>One moment of plugging the USB stick in or pulling it out. Places are in metres from where it is when it is all the way in, as the PDA lies: x right, y up out of the port, z away from the player.</summary>
/// <param name="Look">What the left hand adds to the hold, so that the right one reaches the port. Pitch, Yaw and Roll are one turn: the axis, as long as the degrees around it.</param>
/// <param name="Offer">How much of that it is, 0 to 1.</param>
/// <param name="Cradle">1: the left hand holds the case by its lower edge, with the thumb on the front. 0: by its end, as always.</param>
/// <param name="Work">0: the right hand is at its end of the case. 1: at the port, or free.</param>
/// <param name="Off">1: at its end of the case it has come off beside it.</param>
/// <param name="Sunk">1: it is out of view, where a hand is that has let go.</param>
/// <param name="Free">1: the right arm is on its own way, see FreeArm. 0: its fingertips are at X, Y and Z.</param>
/// <param name="Pitch">How the hand is turned around its fingertips, in degrees, and what it holds with it.</param>
/// <param name="Grip">0: the fingers are open. 1: closed on what they hold.</param>
/// <param name="Seen">The stick is there.</param>
/// <param name="Held">It is in the hand. Else it is in the port.</param>
/// <param name="Drive">Which of the two it is.</param>
public readonly record struct StickState(Pose Look, float Offer, float Cradle, float Work, float Off, float Sunk, float Free, FreeArm Arm, float X, float Y, float Z, float Pitch, float Yaw, float Roll, float Grip, bool Seen, bool Held, UsbDrive Drive);

/// <summary>
/// Both hands turn the case, and the left one goes around to its lower edge and has it alone: the upper edge now looks to the right. From there the right hand
/// plugs in the USB stick that it took out of a pocket, and everything goes back. The stick stays, however long the PDA is used. Later it is pulled out the same way.
/// Interrupted before the stick is in, or out, everything goes back the way it came. Afterwards the rest happens faster.
/// </summary>
public sealed class StickMotion
{
    /// <summary>From the port's rim to where the fingertips hold the stick that is all the way in, and how far it goes in.</summary>
    public const float HeldAbove = 0.026f, Travel = 0.0115f;

    // From .work/stick/cradle2.py and right.py: with this and the hands as in ArmPoser and DeviceUnit.Cradle, both arms are in the middle of what they can do on both devices, and nothing of the right one is before the screen.
    private static readonly Pose Offered = new(0.021f, 0.021f, 0.054f, -4f, -10f, -56f, 0f, 0f, 0f, 0f);
    /// <summary>So far it is turned while the left hand changes its hold: as far as the right one can follow.</summary>
    private const float Handed = 0.58f;

    private readonly List<(float At, StickCue Cue)> _cues = [], _heard = [];
    private readonly List<(float At, float Most)> _bumps = [];
    private FlowPath _offer = new(), _cradle = new(), _work = new(), _off = new(), _sunk = new(), _free = new(), _armX = new(), _armY = new(), _armZ = new(), _armTurn = new(), _armBend = new(),
        _x = new(), _y = new(), _z = new(), _pitch = new(), _yaw = new(), _roll = new(), _grip = new();
    private float _time, _end, _done, _appears, _goes, _speed, _rate;
    private bool _back;

    public bool IsOn { get; private set; }
    /// <summary>It goes back, or hurries to the end.</summary>
    public bool IsEnding { get; private set; }
    /// <summary>It is being plugged in. Else it is being pulled out.</summary>
    public bool GoesIn { get; private set; }
    /// <summary>The one that is plugged in or pulled out, or was last.</summary>
    public UsbDrive Drive { get; private set; } = UsbDrive.Slider;
    public float Seconds => _end;
    /// <summary>When the stick is in, or out.</summary>
    public float Done => _done;
    /// <summary>What happened in the last step. Only on the way forward.</summary>
    public IReadOnlyList<(float At, StickCue Cue)> Heard => _heard;
    public StickState Now => IsOn ? At(_time) : default;

    public void Start(bool goesIn, UsbDrive drive)
    {
        Clear();
        (GoesIn, Drive) = (goesIn, drive);
        if (goesIn) PlugIn(); else PullOut();
    }

    /// <summary>From here on the left hand has the case alone.</summary>
    private const float Alone = 0.54f;

    /// <summary>Both hands turn the case. Meanwhile the left one goes around the corner to its lower edge, and then turns it further alone.</summary>
    private void HandOver()
    {
        Cue(0.02f, StickCue.Turn);
        _offer.To(0f, 0f).By(Alone, Handed).To(Alone + 1.14f, 1f);
        _cradle.To(0.04f, 0f).To(Alone + 0.05f, 1f);
    }

    /// <summary>And back again.</summary>
    /// <param name="from">The left hand begins to turn it back.</param>
    /// <param name="held">The right one has it as well.</param>
    private void HandBack(float from, float held)
    {
        _offer.Wait(from).By(held - 0.24f, Handed + 0.06f).By(held + 0.10f, Handed - 0.05f).To(held + 0.74f, 0f);
        _cradle.Wait(held + 0.02f).To(held + 0.62f, 0f);
        _end = held + 0.76f;
    }

    private void PlugIn()
    {
        HandOver();
        // It comes off the case to the side and sinks out of view, as always when it lets go.
        const float t = Alone;
        Cue(t + 0.04f, StickCue.Leave);
        _grip.To(t + 0.02f, 1f).To(t + 0.30f, 0f);
        _off.To(t + 0.06f, 0f).To(t + 0.42f, 1f);
        _sunk.To(t + 0.14f, 0f).To(t + 0.66f, 1f);
        _work.To(t + 0.66f, 0f).To(t + 0.76f, 1f);
        _free.To(0f, 1f);
        // At the pocket. The arm is on its way up again as soon as the fingers have closed.
        _appears = t + 0.86f;
        Cue(t + 0.84f, StickCue.Take);
        _grip.Wait(t + 0.72f).To(t + 0.92f, 1f);
        _sunk.Wait(t + 0.72f).To(t + 1.02f, 0f);
        _armX.To(t + 0.80f, 0.29f).By(t + 1.25f, 0.335f).To(t + 1.72f, 0.30f);
        _armY.To(t + 0.86f, -0.45f).To(t + 1.72f, 0.06f);
        _armZ.To(t + 0.86f, 0.16f).To(t + 1.72f, 0.24f);
        _armTurn.To(t + 0.86f, 20f).To(t + 1.72f, 0f);
        _armBend.To(t + 0.86f, -8f).To(t + 1.72f, -14f);
        _free.Wait(t + 1.08f).To(t + 1.78f, 0f);
        // From the side and above, and still tilted: it straightens while it comes to the port.
        _x.To(t + 1.10f, 0.078f).By(t + 1.70f, 0.009f).To(t + 1.96f, 0f);
        _y.To(t + 1.10f, 0.070f).By(t + 1.66f, 0.028f).To(t + 1.98f, Travel + 0.0045f);
        _z.To(t + 1.10f, -0.020f).By(t + 1.70f, -0.004f).To(t + 1.94f, 0f);
        _roll.To(t + 1.10f, -14f).By(t + 1.72f, -4f).To(t + 1.96f, 0f);
        _pitch.To(t + 1.10f, 8f).By(t + 1.72f, 2f).To(t + 1.96f, 0f);
        // In with one push, that the left hand answers.
        _done = t + 2.26f;
        _y.Wait(t + 2.02f).To(_done, 0f);
        Cue(_done - 0.03f, StickCue.In);
        Bump(_done - 0.07f, 1f);
        Back(_done + 0.08f);
    }

    private void PullOut()
    {
        // From its end of the case straight up to the stick, and open until it is there.
        HandOver();
        const float t = Alone;
        Cue(t + 0.04f, StickCue.Leave);
        Reach(t + 0.02f);
        _done = t + 1.22f;
        Cue(t + 0.92f, StickCue.Grab);
        Cue(t + 1.08f, StickCue.Out);
        Bump(t + 1.10f, -0.8f);
        // It holds tight for a moment, then comes out all at once.
        _y.Wait(t + 1.00f).By(_done, Travel + 0.001f).By(t + 1.42f, 0.040f).To(t + 1.80f, 0.060f);
        _x.Wait(_done + 0.01f).To(t + 1.80f, 0.078f);
        _z.Wait(_done).To(t + 1.80f, -0.020f);
        _roll.Wait(_done + 0.01f).To(t + 1.80f, -14f);
        _pitch.Wait(_done + 0.01f).To(t + 1.80f, 8f);
        _free.To(t + 1.28f, 0f).To(t + 1.94f, 1f);
        _armX.To(t + 1.28f, 0.30f).By(t + 1.70f, 0.335f).To(t + 2.12f, 0.29f);
        _armY.To(t + 1.28f, 0.06f).To(t + 2.12f, -0.45f);
        _armZ.To(t + 1.28f, 0.24f).To(t + 2.12f, 0.16f);
        _armTurn.To(t + 1.28f, 0f).To(t + 2.12f, 20f);
        _armBend.To(t + 1.28f, -14f).To(t + 2.12f, -8f);
        _goes = t + 2.14f;
        Cue(t + 2.08f, StickCue.Stow);
        _grip.Wait(t + 2.06f).To(t + 2.24f, 0f);
        _sunk.To(t + 1.98f, 0f).To(t + 2.22f, 1f);
        // And from there around its end of the case again.
        _work.Wait(t + 2.20f).To(t + 2.30f, 0f);
        _sunk.Wait(t + 2.28f).To(t + 2.80f, 0f);
        _off.Wait(t + 2.54f).To(t + 2.94f, 0f);
        _grip.Wait(t + 2.66f).To(t + 2.98f, 1f);
        Cue(t + 2.86f, StickCue.Hold);
        HandBack(t + 1.40f, t + 2.86f);
    }

    /// <summary>From the case to the stick in the port.</summary>
    private void Reach(float t)
    {
        _sunk.To(t, 0f);
        _grip.To(t, 1f).By(t + 0.26f, 0.15f).By(t + 0.70f, 0.40f).To(t + 0.93f, 1f);
        _off.To(t + 0.02f, 0f).To(t + 0.36f, 1f);
        _work.To(t + 0.14f, 0f).To(t + 0.84f, 1f);
        _x.To(t + 0.24f, 0.080f).To(t + 0.90f, 0f);
        _y.To(t + 0.10f, 0.060f).To(t + 0.92f, 0f);
        _z.To(t + 0.10f, -0.050f).To(t + 0.88f, 0f);
        _roll.To(t, -8f).To(t + 0.86f, 0f);
        _pitch.To(t, 0f);
    }

    /// <summary>From the stick in the port to the case, the same way.</summary>
    private void Back(float t)
    {
        _grip.Wait(t).By(t + 0.22f, 0.40f).By(t + 0.62f, 0.15f).To(t + 0.94f, 1f);
        _x.Wait(t + 0.06f).To(t + 0.72f, 0.080f);
        _y.Wait(t + 0.04f).To(t + 0.86f, 0.060f);
        _z.Wait(t + 0.08f).To(t + 0.86f, -0.050f);
        _roll.Wait(t + 0.08f).To(t + 0.86f, -8f);
        _work.Wait(t + 0.10f).To(t + 0.80f, 0f);
        _off.Wait(t + 0.56f).To(t + 0.92f, 0f);
        Cue(t + 0.84f, StickCue.Hold);
        HandBack(t + 0.06f, t + 0.86f);
    }

    /// <summary>Stops it. Before the stick is in, or out, everything goes back the way it came. Afterwards the rest happens faster.</summary>
    /// <param name="speed">1: as fast as it was done.</param>
    public void End(float speed)
    {
        if (!IsOn) return;
        _speed = IsEnding ? Math.Max(_speed, speed) : speed;
        IsEnding = true;
        _back = _time < _done;
    }

    public void Reset()
    {
        IsOn = false;
        _heard.Clear();
    }

    /// <returns>True in the step in which the stick is in, or out.</returns>
    public bool Step(float seconds)
    {
        _heard.Clear();
        if (!IsOn) return false;
        float before = _time, change = seconds * 14f; // the hands cannot turn around or hurry from one moment to the next
        _rate = _back ? Math.Max(-_speed, Math.Min(_rate, 0f) - change) : Math.Min(_speed, _rate + change);
        _time += seconds * _rate;
        if (_back)
        {
            if (_time <= 0f) Reset();
            return false;
        }
        foreach ((float at, StickCue cue) in _cues) if (at > before && at <= _time) _heard.Add((at, cue));
        bool done = before < _done && _time >= _done;
        if (_time < _end) return done;
        _time = _end;
        IsOn = false;
        return done;
    }

    public StickState At(float time)
    {
        float offer = _offer.At(time), push = 0f;
        foreach ((float at, float most) in _bumps) push += most * Give.At(time - at);
        Pose look = Pose.Lerp(default, Offered, offer);
        // Pushed from the right it goes to the left a little and tips, and springs back.
        look = look with { X = look.X - 0.0040f * push, Y = look.Y - 0.0024f * push, Yaw = look.Yaw - 0.8f * push, Roll = look.Roll + 1.2f * push };
        bool held = GoesIn ? time < _done : time >= _done - 0.14f, seen = GoesIn ? time >= _appears : time < _goes;
        return new(look, offer, Within(_cradle.At(time)), Within(_work.At(time)), Within(_off.At(time)), Within(_sunk.At(time)), Within(_free.At(time)), new(_armX.At(time), _armY.At(time), _armZ.At(time), _armTurn.At(time), _armBend.At(time), 0f),
            _x.At(time), _y.At(time), _z.At(time), _pitch.At(time), _yaw.At(time), _roll.At(time), Within(_grip.At(time)), seen, held, Drive);
    }

    private static float Within(float t) => Math.Clamp(t, 0f, 1f);

    /// <summary>It gives way quickly, and swings back past its place once.</summary>
    private static readonly FlowPath Give = new FlowPath().To(0f, 0f).By(0.08f, 1f).By(0.23f, -0.22f).By(0.37f, 0.05f).To(0.52f, 0f);

    private void Bump(float at, float most) => _bumps.Add((at, most));
    private void Cue(float at, StickCue cue) => _cues.Add((at, cue));

    private void Clear()
    {
        (_offer, _cradle, _work, _off, _sunk, _free, _armX, _armY, _armZ, _armTurn, _armBend) = (new(), new(), new(), new(), new(), new(), new(), new(), new(), new(), new());
        (_x, _y, _z, _pitch, _yaw, _roll, _grip) = (new(), new(), new(), new(), new(), new(), new());
        _bumps.Clear();
        _cues.Clear();
        _heard.Clear();
        _time = _end = _done = _appears = 0f;
        _goes = float.MaxValue;
        _speed = _rate = 1f;
        _back = IsEnding = false;
        IsOn = true;
    }
}
