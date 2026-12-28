using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace FieldTerminal.Compat;

/// <summary>A whole list into an array of the game in one go. Written one by one, every number of it would be a call into the game in 5.0. By JoelHauser.</summary>
internal static class Bulk
{
    public static unsafe void Copy<T, U>(T[] from, Il2CppStructArray<U> to) where T : unmanaged where U : unmanaged
    {
        MemoryMarshal.Cast<T, U>(from).CopyTo(to.AsSpan());
    }
}
