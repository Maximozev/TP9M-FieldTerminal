using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace FieldTerminal.Compat;

/// <summary>A whole list into an array of the game in one go. Written one by one, every number of it would be a call into the game in 5.0.</summary>
internal static class Bulk
{
    public static unsafe void Copy<T, U>(T[] from, Il2CppStructArray<U> to) where T : unmanaged where U : unmanaged
    {
#if NETFRAMEWORK
        if (from.Length == 0) return;
        fixed (T* start = from)
        fixed (U* there = (U[])to) Buffer.MemoryCopy(start, there, (long)to.Length * sizeof(U), (long)from.Length * sizeof(T));
#else
        MemoryMarshal.Cast<T, U>(from).CopyTo(to.AsSpan());
#endif
    }

    /// <summary>The other way: all the bytes the game has there.</summary>
    public static byte[] Read(Il2CppStructArray<byte> from)
    {
#if NETFRAMEWORK
        return from;
#else
        return from.AsSpan().ToArray();
#endif
    }
}
