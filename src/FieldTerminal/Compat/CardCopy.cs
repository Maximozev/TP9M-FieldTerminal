#if !NETFRAMEWORK
using System.Runtime.InteropServices;

namespace FieldTerminal.Compat;

/// <summary>
/// 5.0: one picture on its way from the graphics card. Unity's own way for this is not in the game any more, and the one that is left makes the game wait
/// for everything the card still has to do. So the card is asked directly (Direct3D 11): it copies the picture into memory that can be read, and a few frames
/// later it is fetched, once the card is done. All of that has to happen on the thread that talks to the card, so Unity calls <see cref="Event"/> there.
/// </summary>
internal static unsafe class CardCopy
{
    public const int Free = 0, Asked = 1, Coming = 2, Here = 3, Failed = 4;
    public const int CopyIt = 1, FetchIt = 2, DropIt = 3;
    private const int StillDrawing = unchecked((int)0x887A000A);

    /// <summary>Lies outside of what the garbage collector moves, both threads know it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct One
    {
        public nint Context, From, To;
        public byte* Seen;
        public int Row, Rows, State;
        public long Place;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Desc { public int Wide, High, Mips, Slices, Format, Samples, SampleQuality, Usage, Bind, Access, Misc; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped { public byte* Data; public int Row, Depth; }

    // The places of the functions are those in d3d11.h.
    private static nint Function(nint thing, int place) => (*(nint**)thing)[place];
    private static void Hold(nint thing) => ((delegate* unmanaged[Stdcall]<nint, uint>)Function(thing, 1))(thing);
    private static void Release(nint thing) { if (thing != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Function(thing, 2))(thing); }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void Calls(int what, nint which);
    private static readonly Calls Called = Do; // has to stay as long as Unity may call it

    /// <summary>The function for Unity, with one of the numbers above and one of these.</summary>
    public static nint Event { get; } = Marshal.GetFunctionPointerForDelegate(Called);

    /// <param name="texture">An ID3D11Texture2D with four bytes for each point.</param>
    /// <returns>Null: the card does not want to.</returns>
    public static One* Make(nint texture, int wide, int high)
    {
        Desc desc;
        ((delegate* unmanaged[Stdcall]<nint, Desc*, void>)Function(texture, 10))(texture, &desc);
        if (desc.Wide != wide || desc.High != high || desc.Mips != 1 || desc.Slices != 1 || desc.Samples != 1) return null;
        nint device, context, copy = 0;
        ((delegate* unmanaged[Stdcall]<nint, nint*, void>)Function(texture, 3))(texture, &device);
        // Only to be read by the processor.
        (desc.Usage, desc.Bind, desc.Access, desc.Misc) = (3, 0, 0x20000, 0);
        int made = ((delegate* unmanaged[Stdcall]<nint, Desc*, void*, nint*, int>)Function(device, 5))(device, &desc, null, &copy);
        if (made < 0 || copy == 0) { Release(device); return null; }
        ((delegate* unmanaged[Stdcall]<nint, nint*, void>)Function(device, 40))(device, &context);
        Release(device);
        Hold(texture);
        var one = (One*)NativeMemory.AllocZeroed((nuint)sizeof(One));
        (one->Context, one->From, one->To, one->Row, one->Rows) = (context, texture, copy, wide * 4, high);
        one->Seen = (byte*)NativeMemory.Alloc((nuint)(wide * 4 * high));
        return one;
    }

    private static void Do(int what, nint which)
    {
        var one = (One*)which;
        if (one == null) return;
        nint context = one->Context;
        switch (what)
        {
            case CopyIt:
                ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Function(context, 47))(context, one->To, one->From);
                Volatile.Write(ref one->State, Coming);
                break;
            case FetchIt:
                if (Volatile.Read(ref one->State) != Coming) return;
                Mapped mapped;
                int got = ((delegate* unmanaged[Stdcall]<nint, nint, int, int, int, Mapped*, int>)Function(context, 14))(context, one->To, 0, 1, 0x100000, &mapped); // to read, and without waiting
                if (got == StillDrawing) return;
                if (got < 0) { Volatile.Write(ref one->State, Failed); return; }
                for (int y = 0; y < one->Rows; y++) Buffer.MemoryCopy(mapped.Data + (long)y * mapped.Row, one->Seen + (long)y * one->Row, one->Row, one->Row);
                ((delegate* unmanaged[Stdcall]<nint, nint, int, void>)Function(context, 15))(context, one->To, 0);
                Volatile.Write(ref one->State, Here);
                break;
            case DropIt:
                Release(one->To);
                Release(one->From);
                Release(context);
                NativeMemory.Free(one->Seen);
                NativeMemory.Free(one);
                break;
        }
    }
}
#endif
