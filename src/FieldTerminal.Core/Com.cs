using System;
using System.Runtime.InteropServices;

namespace FieldTerminal.Core;

/// <summary>Calls into Windows' own parts for films and sound. By the place of a function in its table, which works the same in both kinds of the game. By JoelHauser.</summary>
internal static unsafe class Com
{
    [DllImport("ole32")] private static extern int CoInitializeEx(IntPtr reserved, int kind);
    [DllImport("ole32")] private static extern void CoUninitialize();

    /// <summary>For the thread that it is called on.</summary>
    /// <returns>True: <see cref="Leave"/> has to follow on the same thread.</returns>
    public static bool Enter() => CoInitializeEx(IntPtr.Zero, 0) >= 0;
    public static void Leave() => CoUninitialize();

    public static void Check(int result, string what)
    {
        if (result < 0) throw new InvalidOperationException($"{what} failed with 0x{result:X8}");
    }

    public static void* At(IntPtr thing, int place) => (*(void***)thing)[place];

    public static void Free(ref IntPtr thing)
    {
        if (thing == IntPtr.Zero) return;
        Marshal.Release(thing);
        thing = IntPtr.Zero;
    }

    public static int Call(IntPtr thing, int place) => ((delegate* unmanaged[Stdcall]<IntPtr, int>)At(thing, place))(thing);
    public static int Call(IntPtr thing, int place, long value) => ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)At(thing, place))(thing, value);
    public static int Call(IntPtr thing, int place, int value) => ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)At(thing, place))(thing, value);
    public static int Call(IntPtr thing, int place, IntPtr other) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)At(thing, place))(thing, other);
}
