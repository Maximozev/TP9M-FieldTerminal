using System;
using System.Runtime.InteropServices;

namespace FieldTerminal.Core;

/// <summary>
/// An MP4 file: H.264 pictures and AAC sound, packed by Windows' own Media Foundation, on the graphics card where that can do it. To be used by one thread, from
/// the first call to the last.
/// By JoelHauser.</summary>
internal sealed unsafe class Mp4File : IDisposable
{
    public const int SoundRate = 48000;
    private const long Second = 10_000_000; // Media Foundation counts in ten-millionths
    // Sound that is this far from its place is put there. Less than that is only the clocks.
    private const int Loose = SoundRate / 25;
    // Sound that has not come after this long will not.
    private const int Late = SoundRate / 2;

    [DllImport("mfplat")] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat")] private static extern int MFShutdown();
    [DllImport("mfplat")] private static extern int MFCreateAttributes(out IntPtr made, int size);
    [DllImport("mfplat")] private static extern int MFCreateMediaType(out IntPtr made);
    [DllImport("mfplat")] private static extern int MFCreateSample(out IntPtr made);
    [DllImport("mfplat")] private static extern int MFCreateMemoryBuffer(int length, out IntPtr made);
    [DllImport("mfreadwrite", CharSet = CharSet.Unicode)] private static extern int MFCreateSinkWriterFromURL(string path, IntPtr stream, IntPtr attributes, out IntPtr made);

    private static readonly Guid Hardware = new("a634a91c-822b-41b9-a494-4de4643612b0"), Unthrottled = new("08b845d8-2b74-4afe-9d53-be16d2d5ae4f"),
        Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), BitRate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"),
        Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
        PointShape = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036"), Matrix = new("3e23d450-2c75-4d25-a00e-b91670d12327"),
        Primaries = new("dbfbe4d7-0740-4ee0-8192-850ab0e21935"), Transfer = new("5fb0fce9-be5c-4935-a811-ec838f8eed93"), Range = new("c21b8ee5-b956-4071-8daf-325edf5cab11"),
        Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Samples = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bytes = new("1aab75c8-cfef-451c-ab95-ac034b8e1731"),
        Align = new("322de230-9eeb-43bd-ab7a-ff412251541d"), Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    private static readonly Guid Video = Kind(0x73646976), Audio = Kind(0x73647561), H264 = Kind(0x34363248), Nv12 = Kind(0x3231564E), Aac = Kind(0x1610), Pcm = Kind(1);
    private static Guid Kind(int code) => new(code, 0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71);

    private readonly int _wide, _high, _rate;
    private readonly FilmColours _colours;
    private IntPtr _writer;
    private int _pictures, _sound = -1;
    private bool _started, _begun;
    private long _heard; // so much sound is in the file, in samples
    private long _ends;

    /// <summary>The graphics card packs the pictures, if it can.</summary>
    public bool OnCard { get; }

    public Mp4File(string path, int wide, int high, int rate, bool sound, PictureLook? look = null, bool card = true)
    {
        (_wide, _high, _rate, OnCard, _colours) = (wide, high, rate, card, new FilmColours(look));
        try
        {
            Com.Check(MFStartup(0x00020070, 1), "Media Foundation");
            _started = true;
            Com.Check(MFCreateAttributes(out IntPtr options, 2), "the options");
            try
            {
                Set(options, Hardware, card ? 1 : 0);
                Set(options, Unthrottled, 1); // this thread gives both, so it must never be made to wait for the other one
                Com.Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, options, out _writer), "the file");
            }
            finally { Com.Free(ref options); }
            _pictures = Stream(() => Picture(H264, true), () => Picture(Nv12, false), "pictures");
            if (sound) _sound = Stream(() => Sound(Aac, 24000, 1), () => Sound(Pcm, SoundRate * 4, 4), "sound");
            Com.Check(Com.Call(_writer, 5), "the start");
            _begun = true;
        }
        catch { Dispose(); throw; }
    }

    private int Stream(Func<IntPtr> packed, Func<IntPtr> given, string what)
    {
        IntPtr type = packed();
        int place;
        try { Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, int>)Com.At(_writer, 3))(_writer, type, &place), $"the format of the {what}"); }
        finally { Com.Free(ref type); }
        type = given();
        try { Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, IntPtr, int>)Com.At(_writer, 4))(_writer, place, type, IntPtr.Zero), $"packing the {what}"); }
        finally { Com.Free(ref type); }
        return place;
    }

    private IntPtr Picture(Guid kind, bool packed)
    {
        Com.Check(MFCreateMediaType(out IntPtr type), "a format");
        Set(type, Major, Video);
        Set(type, Sub, kind);
        Set(type, FrameSize, (long)_wide << 32 | (uint)_high);
        Set(type, FrameRate, (long)_rate << 32 | 1);
        Set(type, PointShape, 1L << 32 | 1);
        Set(type, Interlace, 2); // whole pictures
        // The colours of BT.709 from 16 to 235: what players expect of a picture this high.
        Set(type, Matrix, 1);
        Set(type, Primaries, 2);
        Set(type, Transfer, 5);
        Set(type, Range, 2);
        if (packed)
        {
            // 8 million a second for 800 x 600 at 60, and more for larger ones, but not by as much as they are larger.
            Set(type, BitRate, (int)((4_000_000 + _rate * 70_000) * Math.Pow(_wide * _high / 480_000.0, 0.6)));
            Set(type, Profile, 100);
        }
        return type;
    }

    private static IntPtr Sound(Guid kind, int bytes, int align)
    {
        Com.Check(MFCreateMediaType(out IntPtr type), "a format");
        Set(type, Major, Audio);
        Set(type, Sub, kind);
        Set(type, Channels, 2);
        Set(type, Samples, SoundRate);
        Set(type, Bits, 16);
        Set(type, Bytes, bytes);
        Set(type, Align, align);
        return type;
    }

    private static void Set(IntPtr to, Guid what, int value) => Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, int, int>)Com.At(to, 21))(to, &what, value), "a setting");
    private static void Set(IntPtr to, Guid what, long value) => Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, long, int>)Com.At(to, 22))(to, &what, value), "a setting");
    private static void Set(IntPtr to, Guid what, Guid value) => Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Com.At(to, 24))(to, &what, &value), "a setting");

    private delegate void Fill(byte* to);

    private void Write(int stream, int length, long at, long lasts, Fill fill, string what)
    {
        IntPtr sample = IntPtr.Zero;
        Com.Check(MFCreateMemoryBuffer(length, out IntPtr memory), "memory");
        try
        {
            byte* to;
            Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, int*, int*, int>)Com.At(memory, 3))(memory, &to, null, null), "memory");
            fill(to);
            Com.Check(Com.Call(memory, 4), "memory");
            Com.Check(Com.Call(memory, 6, length), "memory");
            Com.Check(MFCreateSample(out sample), what);
            Com.Check(Com.Call(sample, 42, memory), what);
            Com.Check(Com.Call(sample, 36, at), what);
            Com.Check(Com.Call(sample, 38, lasts), what);
            Com.Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, int>)Com.At(_writer, 6))(_writer, stream, sample), what);
        }
        finally
        {
            Com.Free(ref sample);
            Com.Free(ref memory);
        }
    }

    /// <param name="seen">Four bytes for each point, the lowest row first.</param>
    /// <param name="place">Its place in the film. Those that are left out need nothing: the one before stays longer.</param>
    public void AddPicture(byte[] seen, long place)
    {
        long at = place * Second / _rate, next = (place + 1) * Second / _rate;
        Write(_pictures, _wide * _high * 3 / 2, at, next - at, to => _colours.ToNv12(seen, to, _wide, _high), "a picture");
        _ends = next;
        if (_sound >= 0) Silence(_ends * SoundRate / Second - Late);
    }

    /// <param name="at">When it was heard, in ten-millionths of a second from the start of the film.</param>
    /// <param name="heard">16 bits, left and right in turns.</param>
    public void AddSound(long at, byte[] heard)
    {
        if (_sound < 0) return;
        long from = (long)Math.Floor(at * (double)SoundRate / Second);
        // Further ahead than any film gets: its time is wrong, so it comes after what there is.
        if (from > (FilmMaker.Longest + 5L) * SoundRate) from = _heard;
        int length = heard.Length / 4, skip = 0;
        if (from > _heard + Loose) Silence(from);
        else if (from < _heard - Loose) skip = (int)Math.Min(length, _heard - from); // from before the film, or silence has taken its place
        if (skip < length) Give(heard, skip * 4, length - skip);
    }

    private void Silence(long until)
    {
        while (_heard < until) Give(null, 0, (int)Math.Min(SoundRate / 10, until - _heard));
    }

    private void Give(byte[]? heard, int from, int samples)
    {
        long at = _heard * Second / SoundRate, next = (_heard + samples) * Second / SoundRate;
        Write(_sound, samples * 4, at, next - at, to =>
        {
            if (heard != null) Marshal.Copy(heard, from, (IntPtr)to, samples * 4);
            else for (int i = 0; i < samples; i++) ((int*)to)[i] = 0;
        }, "sound");
        _heard += samples;
    }

    /// <summary>The last things go into the file. Without this it cannot be played.</summary>
    public void Finish()
    {
        if (!_begun) return;
        _begun = false;
        if (_sound >= 0) Silence(_ends * SoundRate / Second);
        Com.Check(Com.Call(_writer, 11), "finishing the file");
    }

    public void Dispose()
    {
        Com.Free(ref _writer);
        if (_started) MFShutdown();
        _started = false;
    }
}
