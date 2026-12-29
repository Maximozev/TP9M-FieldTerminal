using FieldTerminal.Core;
using Quaternion = FieldTerminal.Plain.Quaternion; // see PlainMath
using Vector3 = FieldTerminal.Plain.Vector3;

namespace FieldTerminal;

/// <summary>
/// Key poses of the PDA's middle, in metres and degrees from the player's view. Poses out of view follow the body
/// instead of the head, so looking down does not bring the PDA back into view. The left hand always keeps the same grip.
/// </summary>
internal static class PdaPoses
{
    // Where the right wrist is while aiming a pistol (measured in raid). The real wrist moves Aim with it.
    public const float AimWristX = 0.045f, AimWristY = -0.119f, AimWristZ = 0.274f;

    public static readonly Pose Hold = At(0f, -0.032f, 0.245f, 7f, 0f, 0f);
    // As close as it comes: the screen fills the view. How far that is depends on the game's field of view.
    private const float NearZ = 0.137f, NearTan = 0.6371f; // at 65 degrees
    private static readonly Pose Near = At(0f, -0.014f, NearZ, 5f, 0f, 0f);

    /// <summary>The same pose, closer to the eyes. Out of view nothing changes, so the way in and out stays one movement.</summary>
    /// <param name="near">0: as it is, 1: as close as it goes.</param>
    /// <param name="high">Where the player wants it: 0 low, 0.5 as it comes, 1 high. It keeps facing the eyes.</param>
    /// <param name="fov">The camera's vertical field of view in degrees.</param>
    public static Pose Closer(Pose pose, float near, float fov, float high = 0.5f)
    {
        float up = (high - 0.5f) * (1f - 0.5f * near) * (1f - pose.Away);
        pose = pose with { Y = pose.Y + 0.09f * up, Pitch = pose.Pitch - 17f * up };
        if (near <= 0f) return pose;
        float z = Math.Clamp(NearZ * NearTan / MathF.Tan(fov * MathF.PI / 360f), 0.11f, 0.23f);
        return Pose.Add(pose, Pose.Add(Near with { Z = z }, Hold, -1f), near * (1f - pose.Away));
    }

    // Held at the stomach and tilted up: only its upper edge is left in the view.
    private static readonly Pose Low = At(0f, -0.219f, 0.235f, 38f, 0f, 0f);

    /// <param name="low">1: both hands have taken it down, out of the way of the view.</param>
    /// <param name="fov">A wider view reaches further down, so it goes lower there. Else a narrow one would lose it altogether.</param>
    /// <param name="height">Of the case, in metres: a low one stays higher, so that as much of its edge is left in the view.</param>
    public static Pose Lowered(Pose pose, float low, float fov, float height)
    {
        low *= 1f - pose.Away;
        float y = Low.Y - 0.25f * (Math.Clamp(MathF.Tan(fov * MathF.PI / 360f), 0.46f, 0.77f) - NearTan) + 0.5f * (DeviceUnit.Pda.Height - height) * MathF.Cos(Low.Pitch * MathF.PI / 180f);
        return low <= 0f ? pose : pose with { X = pose.X + (Low.X - pose.X) * low, Y = pose.Y + (y - pose.Y) * low, Z = pose.Z + (Low.Z - pose.Z) * low, Pitch = pose.Pitch + (Low.Pitch - pose.Pitch) * low };
    }

    public static readonly Pose OneHand = At(-0.087f, -0.125f, 0.328f, 18f, -12f, 6f);
    public static readonly Pose Aim = At(0.180f, -0.145f, 0.36f, 16f, 10f, -14f);

    /// <summary>Added to OneHand while sprinting: lower and further left, out of the gun's way.</summary>
    public static readonly Vector3 Sprint = new(-0.070f, -0.045f, 0f);

    /// <summary>Added in a sprint while it is carried low: down to the chest and lying flatter.</summary>
    public static readonly Vector3 Carry = new(0f, -0.105f, -0.010f), CarryOneHand = new(-0.010f, -0.055f, -0.010f);
    public const float CarryPitch = 26f, CarryPitchOneHand = 14f;

    /// <summary>Added while the right hand alone holds it and the left one opens a door: further aside, and still looking at the eyes.</summary>
    public static readonly Vector3 Aside = new(0.045f, -0.055f, 0.010f);
    public const float AsidePitch = 14f, AsideYaw = 8f;

    /// <summary>
    /// In the right hand alone, while the left one holds a cigarette up in front of the eyes. Measured with SMOKER's own hand in all its holds and
    /// movements, two gloves and all three devices: nothing comes nearer to anything than 23 mm.
    /// </summary>
    public static readonly Pose Smoking = At(0.180f, -0.045f, 0.280f, 9f, 32f, 0f);

    /// <summary>The same pose for the right hand: the way out of view on its own side.</summary>
    /// <param name="amount">0: as it is, 1: in a mirror.</param>
    public static Pose Mirrored(Pose pose, float amount)
    {
        float side = 1f - 2f * amount;
        return pose with { X = pose.X * side, Yaw = pose.Yaw * side, Roll = pose.Roll * side };
    }

    // Out of view the screen looks up and a little inwards, as it does with a loose arm. The way up and down was fitted to
    // what a forearm and a wrist can do.
    public static readonly Pose Away = At(-0.06f, -0.44f, 0.24f, 71f, -14f, 10f) with { Away = 1f };

    /// <summary>
    /// Out of view it hangs from the body, and who looks down would see it appear there. So it then goes back with the view, by so many degrees that it stays below its lower edge.
    /// </summary>
    /// <param name="down">How far the player looks down, in degrees.</param>
    /// <param name="fov">The camera's vertical field of view in degrees.</param>
    public static float HangsBack(float down, float fov)
    {
        const float seen = 46f, soft = 6f; // so far down is its highest corner, seen from the eyes
        float over = down + fov / 2f - seen;
        return over <= -soft ? 0f : over < soft ? (over + soft) * (over + soft) / (4f * soft) : over;
    }

    // Not places it goes through, but what the way up and the way down bend towards: away from the body and tilted.
    private static readonly Pose Up = At(-0.020f, -0.210f, 0.310f, 16f, -21f, 31f) with { Away = 0.10f };
    private static readonly Pose Down = At(-0.020f, -0.205f, 0.305f, 16f, -20f, 30f) with { Away = 0.10f };
    // Up a touch too far, before its weight settles into both hands.
    private static readonly Pose Raised = At(-0.002f, -0.026f, 0.241f, 5f, -1.5f, 2f);
    // Before it goes down, the hands take a short breath up with it.
    private static readonly Pose Lifted = At(0f, -0.026f, 0.242f, 5.5f, 1f, 1f);

    /// <summary>High and level enough for the right hand to come to it.</summary>
    public static bool FacesPlayer(Pose pose) => pose.Away < 0.35f && MathF.Abs(pose.Yaw) < 32f;

    // Which way the elbows point, written for the left arm, as the player sees it.
    public static readonly Vector3 LeftElbow = new(-0.7f, -1f, 0.3f),
        HangingElbow = new(-0.1476f, -0.9841f, 0.0984f), BackElbow = new(-1.05f, -0.8f, 0.1f), LowElbow = new(-1.05f, -0.75f, 0.3f), WipeElbow = new(-2.09f, -2.08f, 1.38f), SunkElbow = new(-0.9f, -0.5f, -0.8f),
        // During a battery change: the left one, the right one at the battery, and that one while the arm is down at the pocket.
        ChangeElbow = LeftElbow, WorkElbow = new(-0.475f, -0.287f, -0.324f), PocketElbow = new(-0.9f, -0.75f, -0.45f);

    public static Vector3 Way((float X, float Y, float Z) to) => new(to.X, to.Y, to.Z);

    /// <summary>Where the right elbow points while the hand turns from the case to the glass, 0 to 1.</summary>
    /// <param name="unit">The device that it wipes.</param>
    public static Vector3 WipingElbow(float flat, DeviceUnit unit)
    {
        Vector3 turn = Way(unit.WipeElbow); // on its way between the two
        return Vector3.Lerp(Vector3.Lerp(Way(unit.RightElbow), turn, flat), Vector3.Lerp(turn, WipeElbow, flat), flat);
    }

    /// <summary>How the right glove lies flat on the glass, on the PDA: the palm to it, the fingers up and a little to the left.</summary>
    /// <param name="lean">So far to the left of straight up, in degrees.</param>
    public static Quaternion OnGlass(float lean)
    {
        lean *= MathF.PI / 180f;
        var wrist = new Vector3(MathF.Sin(lean), -MathF.Cos(lean), 0f);
        return Quaternion.LookRotation(Vector3.Cross(wrist, Vector3.back), Vector3.back)
            * Quaternion.AngleAxis(GlassRoll, Vector3.right) * Quaternion.AngleAxis(8.3f, Vector3.forward);
    }

    /// <summary>What the hand turns from the hold on its way to the glass and back, so that the arm turns it as an arm does.</summary>
    public static Quaternion HalfTurned(DeviceUnit unit) => unit.WipeTurn is { } t ? new(t.X, t.Y, t.Z, t.W) : Quaternion.AngleAxis(TurnOver, Vector3.right)
        * Quaternion.AngleAxis(TurnSide, Vector3.forward) * Quaternion.AngleAxis(TurnUp, Vector3.up);

    private const float GlassRoll = 19.8f, TurnOver = -46.9f, TurnSide = 33.1f, TurnUp = -5.1f;

    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll) =>
        new(x, y, z, pitch, yaw, roll, HandAngle: 0f, Grip: 1f, Weight: 1f, Away: 0f);

    public static PosePlayer CreatePlayer() => new(
        draw: new PoseTimeline(
        [
            new(0.00f, Away with { Weight = 0f, Grip = 0f }, Ease.Linear),
            new(0.24f, Away with { Grip = 0f }, Ease.Sweep),     // left hand down for it
            new(0.36f, Away, Ease.Sweep),                        // closes around the edge
            new(1.24f, Raised, Ease.Sweep, Up, 0.15f),           // up in an arc, levelling out in the hand
            new(DeviceTimes.Drawn, Hold, Ease.Sweep),            // and settles in both
        ]),
        putAway: new PoseTimeline(
        [
            new(0.00f, Hold, Ease.Linear),
            new(0.32f, Lifted, Ease.Sweep),                      // while the thumb switches it off
            new(1.14f, Away, Ease.Sweep, Down, -0.10f),          // rolls over a little and sinks out of view
            new(1.24f, Away with { Grip = 0f }, Ease.Sweep),
            new(DeviceTimes.Gone, Away with { Weight = 0f, Grip = 0f }, Ease.Sweep),
        ]),
        hold: Hold, grabTime: DeviceTimes.Grab, releaseTime: DeviceTimes.Release);
}
