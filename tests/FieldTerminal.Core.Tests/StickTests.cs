using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FieldTerminal.Core;

/// <summary>The USB stick: plugged in, left in, and pulled out.</summary>
static class StickTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    /// <summary>Everything that moves, in numbers of about the same size: metres, and a hundredth of a degree's worth for turns.</summary>
    private static float[] All(in StickState s) => [s.Look.X, s.Look.Y, s.Look.Z, s.Look.Pitch / 300f, s.Look.Yaw / 300f, s.Look.Roll / 300f, s.Offer / 4f, s.Cradle / 4f, s.Work / 4f, s.Off / 8f, s.Sunk / 3f, s.Free / 4f,
        s.Arm.X, s.Arm.Y, s.Arm.Z, s.Arm.Turn / 300f, s.Arm.Bend / 300f, s.X, s.Y, s.Z, s.Pitch / 300f, s.Yaw / 300f, s.Roll / 300f, s.Grip / 8f];

    /// <summary>Goes through it, and looks at every frame for a jump.</summary>
    private static (int Done, float Seconds, List<StickCue> Cues) Go(StickMotion m, Action<StickMotion, float>? each = null, float fps = 120f, float speed = 1f)
    {
        float[] before = All(m.Now); int done = 0; float time = 0f; var cues = new List<StickCue>();
        while (m.IsOn && time < 20f)
        {
            each?.Invoke(m, time);
            if (m.Step(1f / fps)) done++;
            cues.AddRange(m.Heard.Select(h => h.Cue));
            time += 1f / fps;
            if (!m.IsOn) break;
            float[] now = All(m.Now);
            for (int i = 0; i < now.Length; i++) if (Math.Abs(now[i] - before[i]) > 0.2f * 60f / fps * speed) throw new Exception($"number {i} jumps by {now[i] - before[i]:F3} at {time:F2} s");
            before = now;
        }
        True(!m.IsOn, "it ends");
        return (done, time, cues);
    }

    private static StickMotion Begun((bool GoesIn, StickStyle Style) how) { var m = new StickMotion(); m.Start(how.GoesIn, UsbDrive.Key, 0f, how.Style); return m; }
    private static readonly (bool GoesIn, StickStyle Style)[] Ways = [.. Enum.GetValues<StickStyle>().SelectMany(s => new[] { (true, s), (false, s) })];

    public static void Run(Action<string, Action> test)
    {
        test("the USB stick goes in once and comes out once, without a jump and with its sounds in order", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
            {
                var m = Begun((goesIn, style));
                (int done, float seconds, List<StickCue> cues) = Go(m);
                True(done == 1, $"done {done} times"); True(Math.Abs(seconds - m.Seconds) < 0.2f && seconds is > 2f and < 5.8f, $"{seconds} s");
                True(cues.Count(x => x == StickCue.Rub) == (style == StickStyle.Stiff ? goesIn ? 1 : 2 : style == StickStyle.Miss && goesIn ? 1 : 0), "rubs"); cues.RemoveAll(x => x == StickCue.Rub);
                True(cues.SequenceEqual(goesIn ? [StickCue.Turn, StickCue.Leave, StickCue.Take, StickCue.Touch, StickCue.In, StickCue.Hold] : [StickCue.Turn, StickCue.Leave, StickCue.Grab, StickCue.Out, StickCue.Stow, StickCue.Hold]), string.Join(" ", cues));
            }
        });
        test("the USB stick begins and ends with both hands on the case", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
            {
                var m = Begun((goesIn, style));
                foreach (float at in new[] { 0f, m.Seconds })
                {
                    StickState s = m.At(at);
                    True(s.Work == 0f && s.Off == 0f && s.Sunk == 0f && Math.Abs(s.Grip - 1f) < 1e-3f && s.Offer == 0f && s.Cradle == 0f && Math.Abs(s.Look.Y) < 1e-3f && Math.Abs(s.Look.Pitch) < 0.05f, $"at {at}: {s}");
                }
            }
        });
        test("the USB stick goes straight into the port, and straight out of it", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
            {
                var m = Begun((goesIn, style));
                for (float t = 0f; t <= m.Seconds; t += 0.004f)
                {
                    StickState s = m.At(t);
                    if (!s.Seen || !s.Held) continue;
                    if (s.Y < StickMotion.Travel && s.Free <= 0f) True(Math.Abs(s.X) < 0.0004f && Math.Abs(s.Z) < 0.0004f && Math.Abs(s.Roll) < 0.4f && Math.Abs(s.Pitch) < 0.4f && s.Work >= 1f && s.Grip > 0.99f, $"beside the port at {t:F2}: {s.X} {s.Z} {s.Roll}");
                    True(s.Y > -0.0004f, $"{s.Y} too deep at {t:F2}");
                }
                True(m.At(m.Done).Y < 0.0005f == goesIn, "in or out when it says so");
                True(m.At(m.Done + 0.05f).Seen, "seen"); True(m.At(m.Seconds).Seen == goesIn, "stays in, or is gone");
            }
        });
        test("closed fingers never move away from the USB stick: it goes with them from the first tug on", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
            {
                var m = Begun((goesIn, style)); StickState last = m.At(0f);
                for (float t = 0f; t <= m.Seconds; t += 0.004f)
                {
                    StickState s = m.At(t); float up(in StickState q) => q.Held ? q.Y : 0f;
                    if (s.Seen && !s.Held && s.Work >= 1f && s.Free <= 0f && s.Grip > 0.99f) True(Math.Abs(s.Y) < 0.0002f && Math.Abs(s.X) < 0.0002f, $"{style}: the fingers are {s.Y * 1000f:F1} mm away from it at {t:F2}");
                    if (s.Seen && last.Seen && s.Free <= 0f && last.Free <= 0f) True(Math.Abs(up(s) - up(last)) < 0.0015f, $"{style}: it jumps at {t:F2}");
                    last = s;
                }
            }
        });
        test("the USB stick comes and goes only where nobody sees it", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
            {
                var m = Begun((goesIn, style)); bool? before = null;
                for (float t = 0f; t <= m.Seconds; t += 0.004f)
                {
                    StickState s = m.At(t);
                    if (before is { } was && was != s.Seen) True(s.Arm.Y < -0.40f && Math.Max(s.Free, s.Sunk) > 0.99f && s.Work > 0.99f, $"seen {s.Seen} at {t:F2}");
                    before = s.Seen;
                }
            }
        });
        test("the USB stick broken off at any moment is either in or out, and the hands come back", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
                for (float at = 0.05f; at < 5.6f; at += 0.09f)
                    foreach (float speed in new[] { 2.5f, 7f })
                    {
                        var m = Begun((goesIn, style)); bool ended = false;
                        float stop = 0f;
                        (int done, float seconds, _) = Go(m, (x, t) => { if (!ended && t >= at) { ended = true; stop = t; x.End(speed); } }, 240f, speed);
                        if (!ended) continue; // it was over before
                        True(done == (stop >= m.Done ? 1 : 0), $"in {goesIn}, broken off at {at:F2}: done {done} times"); True(seconds - at < 2.6f, $"took {seconds - at:F1} s");
                    }
        });
        test("while the USB stick goes in or out, one hand always has the case", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
            {
                var m = Begun((goesIn, style)); bool alone = false;
                for (float t = 0f; t <= m.Seconds; t += 0.004f)
                {
                    StickState s = m.At(t);
                    bool right = s.Work <= 0f && s.Off < 0.12f && s.Sunk <= 0f && s.Grip > 0.7f, left = s.Cradle is < 0.05f or > 0.95f;
                    True(right || left, $"nobody has it at {t:F2}: {s}");
                    if (s.Work > 0f) True(s.Cradle > 0.95f, $"the left hand is not at the lower edge at {t:F2}");
                    alone |= s.Cradle >= 1f && s.Offer > 0.99f;
                }
                True(alone, "never in the left hand alone");
            }
        });
        test("the USB stick's port is tilted towards the eyes while it goes in or out, and the tablet never stands quite still", () =>
        {
            foreach ((bool goesIn, StickStyle style) in Ways)
                foreach (float vary in new[] { 0f, 1.3f, 3f, 5.1f })
                {
                    var m = new StickMotion(); m.Start(goesIn, UsbDrive.Key, vary, style);
                    True(m.At(m.Done).Look.Pitch is < -20f and > -30f, // any further, and the left wrist folds back
                         $"{m.At(m.Done).Look.Pitch} at the port"); float still = 0f;
                    for (float t = 0.2f; t <= m.Seconds - 0.3f; t += 0.01f)
                    {
                        Pose a = m.At(t).Look, b = m.At(t + 0.01f).Look;
                        float turns = (Math.Abs(b.Pitch - a.Pitch) + Math.Abs(b.Roll - a.Roll)) / 0.01f;
                        still = turns < 0.35f ? still + 0.01f : 0f;
                        True(still < 0.12f, $"still at {t:F2}");
                    }
                    True(m.At(0f).Look == default && Math.Abs(m.At(m.Seconds).Look.Roll) < 0.01f, "sways at the ends");
                }
        });
        test("the USB stick goes in and out in different ways, and nothing special comes twice in a row", () =>
        {
            foreach (bool goesIn in new[] { true, false })
            {
                var seen = new HashSet<StickStyle>(); StickStyle last = StickStyle.Plain;
                for (int i = 0; i <= 400; i++) { StickStyle s = StickMotion.Pick(i * 0.6180339f % 1f, last, goesIn); True(s == StickStyle.Plain || s != last, $"{s} twice"); seen.Add(last = s); }
                True(seen.Count == (goesIn ? 4 : 3), string.Join(" ", seen));
            }
        });
        test("the USB stick that goes in is the one that comes out", () =>
        {
            foreach (UsbDrive drive in new[] { UsbDrive.Key, UsbDrive.Slider })
            {
                var m = new StickMotion(); m.Start(true, drive);
                while (m.IsOn) { True(m.Now.Drive == drive, "in"); m.Step(0.02f); }
                True(m.Drive == drive, "kept"); m.Start(false, m.Drive); True(m.Now.Drive == drive, "out"); m.Reset(); True(m.Drive == drive, "kept after a reset");
            }
        });
        test("each drive has the hold of its shape and its own light", () =>
        {
            foreach (UsbDrive drive in Enum.GetValues(typeof(UsbDrive)))
            {
                True(DriveShapes.IsSlider(drive) == (drive is UsbDrive.Slider or UsbDrive.Thermal), $"{drive}: the wrong hold");
                bool breathes = false; float low = 1f, high = 0f;
                for (float t = 0f; t < 10f; t += 0.02f)
                {
                    float at = DriveLight.Level(drive, false, t); (low, high) = (Math.Min(low, at), Math.Max(high, at)); breathes |= at is > 0.1f and < 0.9f;
                    True(DriveLight.Level(drive, true, t) is 0f or 1f, $"{drive}: it flickers while it is read");
                }
                True(low < 0.02f && high > 0.98f && breathes == (drive is UsbDrive.Snake or UsbDrive.Blocks), $"{drive}: {low} to {high}");
            }
        });
        test("what has a USB port has a hold for the left hand alone, on its lower edge", () =>
        {
            foreach (DeviceUnit u in new[] { DeviceUnit.Pda, DeviceUnit.Rugged })
                True(u.Cradle is { } c && c.Y < -u.Height / 2f && Math.Abs(c.X) < 0.05f && c.Closed.Length == 4 && Math.Abs(c.Hand.X * c.Hand.X + c.Hand.Y * c.Hand.Y + c.Hand.Z * c.Hand.Z + c.Hand.W * c.Hand.W - 1f) < 2e-3f && u.CradleElbow.Y < 0f, u.Name);
            True(DeviceUnit.Console.Cradle == null, "the console has none");
        });
        test("that hold has the fingertips behind the case and the thumb on its front", () =>
        {
            // The bones of the game's left hand, in metres: from the wrist to each finger's root, and its two next joints. The last one ends about 2 cm further.
            (float X, float Y, float Z, float Second, float Third)[] bones =
                [(-0.04128f, -0.02087f, 0.04004f, 0.03977f, 0.03727f), (-0.10534f, 0.00032f, 0.03605f, 0.05621f, 0.02715f), (-0.10750f, 0.01189f, 0.00888f, 0.05877f, 0.03350f), (-0.10514f, 0.00993f, -0.01627f, 0.05061f, 0.03003f), (-0.09870f, 0.00212f, -0.03863f, 0.04016f, 0.01978f)];
            static System.Numerics.Quaternion Bend(float degrees) => System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, degrees * (float)Math.PI / 180f);
            foreach (DeviceUnit u in new[] { DeviceUnit.Pda, DeviceUnit.Rugged })
            {
                Grip c = u.Cradle!;
                ThumbAt thumb = u.CradleThumb;
                var hand = new System.Numerics.Quaternion(c.Hand.X, c.Hand.Y, c.Hand.Z, c.Hand.W);
                for (int f = 0; f < 5; f++)
                {
                    var (x, y, z, second, third) = bones[f];
                    System.Numerics.Quaternion turn = hand * (f == 0 ? new System.Numerics.Quaternion(thumb.Root.X, thumb.Root.Y, thumb.Root.Z, thumb.Root.W) : Bend(c.Closed[f - 1][0]));
                    System.Numerics.Vector3 at = new System.Numerics.Vector3(c.X, c.Y, c.Z) + System.Numerics.Vector3.Transform(new(x, y, z), hand);
                    at += System.Numerics.Vector3.Transform(new(-second, 0f, 0f), turn);
                    turn *= Bend(f == 0 ? thumb.Curl1 : c.Closed[f - 1][1]);
                    at += System.Numerics.Vector3.Transform(new(-third, 0f, 0f), turn);
                    turn *= Bend(f == 0 ? thumb.Curl2 : c.Closed[f - 1][2]);
                    at += System.Numerics.Vector3.Transform(new(-0.020f, 0f, 0f), turn);
                    if (f == 0) True(at.Z is > -0.027f and < -0.013f && Math.Abs(at.X) < u.Width / 2f && at.Y > -u.Height / 2f + 0.01f, $"{u.Name}: the thumb is at {at}");
                    else True(at.Z is > 0.012f and < 0.030f && Math.Abs(at.X) < u.Width / 2f && Math.Abs(at.Y) < u.Height / 2f, $"{u.Name}: finger {f} is at {at}");
                }
            }
        });
        test("only what has a USB port says where it is, on the upper edge", () =>
        {
            foreach (DeviceUnit u in new[] { DeviceUnit.Pda, DeviceUnit.Rugged })
                True(u.Usb is { } p && Math.Abs(p.Y - u.Height / 2f) < 0.008f && Math.Abs(p.X) < u.Width / 2f, u.Name);
            True(DeviceUnit.Console.Usb == null, "the console has none");
        });
    }
}
