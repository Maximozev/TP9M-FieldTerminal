using FieldTerminal.Core;

namespace FieldTerminal;

/// <summary>
/// Key poses of the tablet's middle, in metres and degrees from the player's view. Belt poses follow the body
/// instead of the head, so looking down does not drag the belt along. The left hand always keeps the same grip.
/// </summary>
internal static class PdaPoses
{
    // Where the right wrist is while aiming a pistol (measured in raid). The real wrist moves Aim with it.
    public const float AimWristX = 0.045f, AimWristY = -0.119f, AimWristZ = 0.274f;

    public static readonly Pose Hold = At(0f, -0.085f, 0.265f, 16f, 0f, 0f);
    /// <summary>Which way the left elbow points when that forearm has turned the PDA over. By JoelHauser.</summary>
    public static readonly UnityEngine.Vector3 BackElbow = new(-1.05f, -0.8f, 0.1f);
    /// <summary>The hold that the battery change was made for, and where the elbows point during it. By JoelHauser.</summary>
    public static readonly Pose ChangeHold = At(0f, -0.0545f, 0.245f, 11.25f, 0f, 0f);
    public static readonly UnityEngine.Vector3 ChangeElbow = new(-0.7f, -1f, 0.3f), WorkElbow = new(-0.475f, -0.287f, -0.324f), PocketElbow = new(-0.9f, -0.75f, -0.45f);
    public static readonly Pose OneHand = At(-0.085f, -0.140f, 0.34f, 18f, -12f, 6f);
    public static readonly Pose Aim = At(0.180f, -0.145f, 0.36f, 16f, 10f, -14f);

    /// <summary>Added to OneHand while sprinting: lower and further left, out of the gun's way.</summary>
    public static readonly UnityEngine.Vector3 Sprint = new(-0.070f, -0.045f, 0f);

    /// <summary>Added while sprinting, when the tablet is carried low: down to the chest and lying flatter.</summary>
    public static readonly UnityEngine.Vector3 Carry = new(0f, -0.105f, -0.010f), CarryOneHand = new(-0.010f, -0.055f, -0.010f);
    public const float CarryPitch = 26f, CarryPitchOneHand = 14f;

    public static readonly Pose Belt = At(-0.09f, -0.47f, 0.20f, 62f, 8f, 6f) with { Belt = 1f };
    private static readonly Pose Join = At(-0.050f, -0.290f, 0.270f, 58f, 7f, 16f) with { Belt = 0.30f };
    private static readonly Pose Raise = At(-0.012f, -0.155f, 0.272f, 35f, 2f, 5f) with { Belt = 0.05f };
    private static readonly Pose Near = At(0f, -0.079f, 0.256f, 13f, 0f, -0.5f);

    private static Pose At(float x, float y, float z, float pitch, float yaw, float roll) =>
        new(x, y, z, pitch, yaw, roll, HandAngle: 0f, Grip: 1f, Weight: 1f, Belt: 0f);

    public static PosePlayer CreatePlayer() => new(
        draw: new PoseTimeline(
        [
            new(0.00f, Belt with { Weight = 0f, Grip = 0f }, Ease.Linear),
            new(0.60f, Belt with { Grip = 0f }, Ease.Flow),                // left hand down to the belt
            new(0.88f, Belt with { Y = -0.49f }, Ease.Flow),               // closes around the edge
            new(1.08f, Belt with { Y = -0.47f, Pitch = 60f }, Ease.Flow),  // pulls it free
            new(1.60f, Join, Ease.Flow),                                   // right hand meets it on the way up
            new(2.05f, Raise, Ease.Flow),                                  // both bring it up
            new(2.40f, Near, Ease.Flow),                                   // screen turns to the face
            new(2.75f, Hold, Ease.Flow),                                   // and settles
        ]),
        putAway: new PoseTimeline(
        [
            new(0.00f, Hold, Ease.Linear),
            new(0.40f, Raise, Ease.Flow),
            new(0.80f, Join, Ease.Flow),
            new(1.25f, Belt with { Y = -0.49f }, Ease.Flow),
            new(1.45f, Belt with { Grip = 0f }, Ease.Flow),
            new(1.95f, Belt with { Weight = 0f, Grip = 0f }, Ease.Flow),
        ]),
        hold: Hold, aim: Hold, grabTime: 0.82f, releaseTime: 1.33f, aimSeconds: 0.40f);
}
