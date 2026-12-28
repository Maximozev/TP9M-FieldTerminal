namespace FieldTerminal.Plain;

// Every operator and function of the game's Vector3, Quaternion and Mathf is a call into the game that leaves its result as garbage on the
// game's own heap, even a + b. Placing the PDA and both arms takes a few hundred of them in every frame. These have the same names and do the
// same sums (compared with Unity's own code), so a file only has to say at its top that it means these. What needs more than a few
// lines, such as Slerp, is still the game's.

internal struct Vector3(float x, float y, float z)
{
    public float x = x, y = y, z = z;

    public static Vector3 zero => default;
    public static Vector3 one => new(1f, 1f, 1f);
    public static Vector3 up => new(0f, 1f, 0f);
    public static Vector3 right => new(1f, 0f, 0f);
    public static Vector3 forward => new(0f, 0f, 1f);
    public static Vector3 back => new(0f, 0f, -1f);

    public readonly float magnitude => MathF.Sqrt(x * x + y * y + z * z);
    public readonly Vector3 normalized => magnitude is > 1E-05f and var length ? this / length : default;

    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    public static Vector3 operator -(Vector3 a) => new(-a.x, -a.y, -a.z);
    public static Vector3 operator *(Vector3 a, float by) => new(a.x * by, a.y * by, a.z * by);
    public static Vector3 operator /(Vector3 a, float by) => new(a.x / by, a.y / by, a.z / by);
    /// <summary>Closer than a hundredth of a millimetre, as in the game.</summary>
    public static bool operator ==(Vector3 a, Vector3 b) => Dot(a - b, a - b) < 9.9999994E-11f;
    public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
    public override readonly bool Equals(object? other) => other is Vector3 v && x == v.x && y == v.y && z == v.z;
    public override readonly int GetHashCode() => HashCode.Combine(x, y, z);

    public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    public static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
    public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
    public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => new(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
    public static Vector3 ClampMagnitude(Vector3 v, float most) => v.magnitude is var length && length > most ? v / length * most : v;
    public static Vector3 ProjectOnPlane(Vector3 v, Vector3 normal) => Dot(normal, normal) is var length && length < float.Epsilon ? v : v - normal * (Dot(v, normal) / length);

    public static Vector3 SmoothDamp(Vector3 now, Vector3 to, ref Vector3 speed, float time, float most, float seconds)
    {
        UnityEngine.Vector3 going = speed;
        Vector3 next = UnityEngine.Vector3.SmoothDamp(now, to, ref going, time, most, seconds);
        speed = going;
        return next;
    }

    public readonly string ToString(string format) => ((UnityEngine.Vector3)this).ToString(format);

    public static implicit operator Vector3(UnityEngine.Vector3 v) => new(v.x, v.y, v.z);
    // The game's constructor would be one more call.
    public static implicit operator UnityEngine.Vector3(Vector3 v) => new() { x = v.x, y = v.y, z = v.z };
}

internal struct Quaternion(float x, float y, float z, float w)
{
    public float x = x, y = y, z = z, w = w;

    public static Quaternion identity => new(0f, 0f, 0f, 1f);

    public readonly Quaternion normalized => MathF.Sqrt(Dot(this, this)) is var length && length < float.Epsilon ? identity : new(x / length, y / length, z / length, w / length);
    public readonly Vector3 eulerAngles => ((UnityEngine.Quaternion)this).eulerAngles;

    public static Quaternion operator *(Quaternion a, Quaternion b) => new(a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
        a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
    public static Vector3 operator *(Quaternion q, Vector3 v)
    {
        float x = q.x * 2f, y = q.y * 2f, z = q.z * 2f, xx = q.x * x, yy = q.y * y, zz = q.z * z, xy = q.x * y, xz = q.x * z, yz = q.y * z, wx = q.w * x, wy = q.w * y, wz = q.w * z;
        return new((1f - (yy + zz)) * v.x + (xy - wz) * v.y + (xz + wy) * v.z, (xy + wz) * v.x + (1f - (xx + zz)) * v.y + (yz - wx) * v.z, (xz - wy) * v.x + (yz + wx) * v.y + (1f - (xx + yy)) * v.z);
    }
    /// <summary>The same turn but for a sixth of a degree, as in the game.</summary>
    public static bool operator ==(Quaternion a, Quaternion b) => Dot(a, b) > 0.999999f;
    public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);
    public override readonly bool Equals(object? other) => other is Quaternion q && x == q.x && y == q.y && z == q.z && w == q.w;
    public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);

    public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
    /// <summary>In degrees.</summary>
    public static float Angle(Quaternion a, Quaternion b) => Math.Min(MathF.Abs(Dot(a, b)), 1f) is var dot && dot > 0.999999f ? 0f : MathF.Acos(dot) * 2f * Mathf.Rad2Deg;
    /// <summary>Of a turn, which is always of length 1 here.</summary>
    public static Quaternion Inverse(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);
    public static Quaternion AngleAxis(float degrees, Vector3 axis)
    {
        float length = axis.magnitude, half = degrees * Mathf.Deg2Rad * 0.5f;
        if (length < 1E-06f) return identity;
        axis *= MathF.Sin(half) / length;
        return new(axis.x, axis.y, axis.z, MathF.Cos(half));
    }
    /// <summary>In degrees: around Z first, then X, then Y.</summary>
    public static Quaternion Euler(float x, float y, float z) => AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);

    public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => UnityEngine.Quaternion.Slerp(a, b, t);
    public static Quaternion RotateTowards(Quaternion a, Quaternion b, float most) => UnityEngine.Quaternion.RotateTowards(a, b, most);
    public static Quaternion LookRotation(Vector3 forward, Vector3 up) => UnityEngine.Quaternion.LookRotation(forward, up);

    public static implicit operator Quaternion(UnityEngine.Quaternion q) => new(q.x, q.y, q.z, q.w);
    public static implicit operator UnityEngine.Quaternion(Quaternion q) => new() { x = q.x, y = q.y, z = q.z, w = q.w };
}

internal static class Mathf
{
    public const float Deg2Rad = MathF.PI / 180f, Rad2Deg = 57.29578f;

    public static float Abs(float a) => MathF.Abs(a);
    public static float Sin(float a) => MathF.Sin(a);
    public static float Cos(float a) => MathF.Cos(a);
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);
    public static float Sqrt(float a) => MathF.Sqrt(a);
    public static float Exp(float a) => MathF.Exp(a);
    // Written like the game's: with a value that is not a number, these and Math.Min differ.
    public static float Min(float a, float b) => a < b ? a : b;
    public static float Max(float a, float b) => a > b ? a : b;
    public static float Max(float a, float b, float c) => Max(Max(a, b), c);
    public static float Clamp(float a, float least, float most) => a < least ? least : a > most ? most : a;
    public static float Clamp01(float a) => Clamp(a, 0f, 1f);
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static float MoveTowards(float now, float to, float most) => MathF.Abs(to - now) <= most ? to : now + (to - now >= 0f ? most : -most);
    public static float SmoothStep(float from, float to, float t)
    {
        t = Clamp01(t);
        t = -2f * t * t * t + 3f * t * t;
        return to * t + from * (1f - t);
    }
    public static float DeltaAngle(float from, float to)
    {
        float turn = to - from;
        turn = Clamp(turn - MathF.Floor(turn / 360f) * 360f, 0f, 360f);
        return turn > 180f ? turn - 360f : turn;
    }
}
