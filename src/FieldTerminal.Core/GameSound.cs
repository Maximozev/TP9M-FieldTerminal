using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace FieldTerminal.Core;

/// <summary>
/// Listens to what this game plays, and to no other program: Windows hands out a copy of it. Needs Windows 10 from 2004 on. A thread of its own collects it
/// until it is taken.
/// By JoelHauser.</summary>
internal sealed unsafe class GameSound
{
    [StructLayout(LayoutKind.Sequential)] private struct Wanted { public int Kind, Process, Mode; }
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public short Type, A, B, C; public int Size; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] private struct Format { public short Tag, Channels; public int Rate, Bytes; public short Align, Bits, More; }

    [DllImport("mmdevapi", CharSet = CharSet.Unicode)] private static extern int ActivateAudioInterfaceAsync(string device, Guid* kind, Blob* how, IntPtr handler, out IntPtr operation);

    [DllImport("kernel32")] private static extern bool QueryPerformanceCounter(out long now);
    [DllImport("kernel32")] private static extern bool QueryPerformanceFrequency(out long second);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Asked(IntPtr self, Guid* kind, IntPtr* to);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Counted(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Completed(IntPtr self, IntPtr operation);

    private static readonly Guid Unknown = new("00000000-0000-0000-C000-000000000046"), Agile = new("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), Handler = new("41D949AB-9862-444A-80F6-C261334DA5EB"),
        Client = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), Capture = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

    // What Windows calls when the way to the sound is ready. It is made once and stays, so a late call never finds it gone.
    private static readonly AutoResetEvent Ready = new(false);
    private static readonly Asked OnAsked = (self, kind, to) =>
    {
        bool known = *kind == Unknown || *kind == Agile || *kind == Handler;
        *to = known ? self : IntPtr.Zero;
        return known ? 0 : unchecked((int)0x80004002);
    };
    private static readonly Counted OnCounted = _ => 1;
    private static readonly Completed OnCompleted = (_, _) => { Ready.Set(); return 0; };
    private static readonly object Making = new();
    private static IntPtr _handler;

    private readonly Queue<(long At, byte[] Heard)> _heard = new();
    private readonly AutoResetEvent _more = new(false);
    private readonly ManualResetEvent _known = new(false);
    private readonly Thread _thread;
    private volatile bool _ends;

    /// <summary>Why there is no sound. Null: there is.</summary>
    public string? Problem { get; private set; }

    /// <summary>The clock that <see cref="Take"/> tells the time by, in ten-millionths of a second.</summary>
    public static long Now
    {
        get
        {
            // The Stopwatch of the older game's runtime counts from another moment than Windows, which tells the time of the sound.
            QueryPerformanceFrequency(out long second);
            QueryPerformanceCounter(out long now);
            return second == 10_000_000 ? now : now / second * 10_000_000 + now % second * 10_000_000 / second;
        }
    }

    public GameSound()
    {
        _thread = new Thread(Listen) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "FieldTerminal sound" };
        _thread.Start();
        if (!_known.WaitOne(3000)) Problem = "Windows does not answer";
    }

    /// <summary>What has been heard since the last time, and when.</summary>
    public bool Take(out long at, out byte[] heard)
    {
        lock (_heard)
        {
            (at, heard) = _heard.Count > 0 ? _heard.Dequeue() : (0, []);
            return heard.Length > 0;
        }
    }

    public void Stop()
    {
        _ends = true;
        _more.Set();
        _thread.Join(500);
    }

    private static IntPtr Handle()
    {
        if (_handler != IntPtr.Zero) return _handler;
        IntPtr table = Marshal.AllocHGlobal(4 * IntPtr.Size), made = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(table, 0, Marshal.GetFunctionPointerForDelegate(OnAsked));
        Marshal.WriteIntPtr(table, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnCounted));
        Marshal.WriteIntPtr(table, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnCounted));
        Marshal.WriteIntPtr(table, 3 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnCompleted));
        Marshal.WriteIntPtr(made, table);
        return _handler = made;
    }

    private static IntPtr Open()
    {
        lock (Making)
        {
            // This process and what belongs to it.
            var wanted = new Wanted { Kind = 1, Process = Process.GetCurrentProcess().Id, Mode = 0 };
            var how = new Blob { Type = 65, Size = sizeof(Wanted), Data = (IntPtr)(&wanted) };
            Guid kind = Client;
            Ready.Reset();
            Com.Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", &kind, &how, Handle(), out IntPtr operation), "asking for the game's sound");
            try
            {
                if (!Ready.WaitOne(2500)) throw new TimeoutException("the game's sound was not handed out");
                int result;
                IntPtr client;
                Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, int*, IntPtr*, int>)Com.At(operation, 3))(operation, &result, &client), "the game's sound");
                Com.Check(result, "the game's sound");
                return client;
            }
            finally { Com.Free(ref operation); }
        }
    }

    private void Listen()
    {
        bool entered = Com.Enter();
        IntPtr client = IntPtr.Zero, capture = IntPtr.Zero;
        try
        {
            client = Open();
            var format = new Format { Tag = 1, Channels = 2, Rate = Mp4File.SoundRate, Bytes = Mp4File.SoundRate * 4, Align = 4, Bits = 16 };
            // A copy of what is played, told by an event, and changed into this format by Windows.
            Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, int, uint, long, long, Format*, IntPtr, int>)Com.At(client, 3))(client, 0, 0x80060000, 2_000_000, 0, &format, IntPtr.Zero), "listening to the game");
            Com.Check(Com.Call(client, 13, _more.SafeWaitHandle.DangerousGetHandle()), "listening to the game");
            Guid kind = Capture;
            Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Com.At(client, 14))(client, &kind, &capture), "listening to the game");
            Com.Check(Com.Call(client, 10), "listening to the game");
            _known.Set();
            while (!_ends)
            {
                _more.WaitOne(100);
                Collect(capture);
            }
            Com.Call(client, 11);
        }
        catch (Exception e) { Problem ??= e.Message; }
        finally
        {
            _known.Set();
            Com.Free(ref capture);
            Com.Free(ref client);
            if (entered) Com.Leave();
        }
    }

    private void Collect(IntPtr capture)
    {
        while (true)
        {
            int waiting, samples, flags;
            byte* from;
            long place, when;
            Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Com.At(capture, 5))(capture, &waiting), "listening to the game");
            if (waiting == 0) return;
            Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, int*, int*, long*, long*, int>)Com.At(capture, 3))(capture, &from, &samples, &flags, &place, &when), "listening to the game");
            // Without a time from Windows it is from just now. 2: silence, whatever the memory holds.
            if (when <= 0 || (flags & 4) != 0) when = Now - samples * 10_000_000L / Mp4File.SoundRate;
            var heard = new byte[samples * 4];
            if ((flags & 2) == 0 && samples > 0) Marshal.Copy((IntPtr)from, heard, 0, heard.Length);
            Com.Check(Com.Call(capture, 4, samples), "listening to the game");
            if (samples > 0) lock (_heard) _heard.Enqueue((when, heard));
        }
    }
}
