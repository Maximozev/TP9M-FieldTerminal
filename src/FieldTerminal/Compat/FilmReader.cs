using FieldTerminal.Core;
using UnityEngine;
using UnityEngine.Rendering;
#if NETFRAMEWORK
using Unity.Collections;
using UnityEngine.Experimental.Rendering;
#endif

namespace FieldTerminal.Compat;

/// <summary>
/// Brings the viewfinder's picture from the graphics card to the film, again and again, without the game waiting for it: several are on their way at
/// a time and arrive a few frames later. When none is free, that picture is left out.
/// </summary>
internal sealed unsafe class FilmReader
{
    private const int Many = 8;
    private readonly RenderTexture _from;
    private int _first, _count; // those on their way, in their order

    /// <summary>How many are on their way.</summary>
    public int Coming => _count;

    /// <summary>The picture as it is now belongs there in the film.</summary>
    public void Ask(long place)
    {
        if (_count == Many) return;
        Send((_first + _count) % Many, place);
        _count++;
    }

    /// <summary>Every frame: what has arrived goes into the film.</summary>
    public void Step(FilmMaker film)
    {
        Hurry();
        while (_count > 0 && Arrived(_first, out bool good))
        {
            if (good && film.Room() is { } room) film.Add(Fetch(_first, room));
            _first = (_first + 1) % Many;
            _count--;
        }
    }

#if NETFRAMEWORK
    private readonly NativeArray<byte>[] _seen = new NativeArray<byte>[Many];
    private readonly AsyncGPUReadbackRequest[] _requests = new AsyncGPUReadbackRequest[Many];
    private readonly long[] _places = new long[Many];

    /// <param name="from">With the card's small numbers, four bytes for each point.</param>
    public FilmReader(RenderTexture from)
    {
        _from = from;
        for (int i = 0; i < Many; i++) _seen[i] = new NativeArray<byte>(from.width * from.height * 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
    }

    private void Send(int i, long place)
    {
        _places[i] = place;
        _requests[i] = AsyncGPUReadback.RequestIntoNativeArray(ref _seen[i], _from, 0, GraphicsFormat.B10G11R11_UFloatPack32);
    }

    private static void Hurry() { }

    private bool Arrived(int i, out bool good)
    {
        good = false;
        if (!_requests[i].done) return false;
        good = !_requests[i].hasError;
        return true;
    }

    private long Fetch(int i, byte[] room)
    {
        NativeArray<byte>.Copy(_seen[i], room, _seen[i].Length);
        return _places[i];
    }

    public void Drop()
    {
        for (; _count > 0; _count--, _first = (_first + 1) % Many) _requests[_first].WaitForCompletion();
        foreach (NativeArray<byte> seen in _seen) if (seen.IsCreated) seen.Dispose();
    }
#else
    private readonly CardCopy.One*[] _all = new CardCopy.One*[Many];
    private readonly CommandBuffer _calls = new() { name = "FieldTerminal film" };

    public FilmReader(RenderTexture from)
    {
        _from = from;
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11) throw new NotSupportedException($"not with {SystemInfo.graphicsDeviceType}");
        nint texture = from.GetNativeTexturePtr();
        if (texture == 0) throw new InvalidOperationException("the picture is not on the card");
        for (int i = 0; i < Many; i++)
        {
            _all[i] = CardCopy.Make(texture, from.width, from.height);
            if (_all[i] != null) continue;
            Drop();
            throw new InvalidOperationException("the graphics card does not hand out the picture");
        }
    }

    private void Call(int what, int i) => _calls.IssuePluginEventAndData(CardCopy.Event, what, (nint)_all[i]);

    private void Go()
    {
        Graphics.ExecuteCommandBuffer(_calls);
        _calls.Clear();
    }

    private void Send(int i, long place)
    {
        _all[i]->Place = place;
        Volatile.Write(ref _all[i]->State, CardCopy.Asked);
        Call(CardCopy.CopyIt, i);
        Go();
    }

    /// <summary>The card does not say when it is done, it has to be asked.</summary>
    private void Hurry()
    {
        if (_count == 0) return;
        for (int k = 0; k < _count; k++) Call(CardCopy.FetchIt, (_first + k) % Many);
        Go();
    }

    private bool Arrived(int i, out bool good)
    {
        int state = Volatile.Read(ref _all[i]->State);
        good = state == CardCopy.Here;
        return good || state == CardCopy.Failed;
    }

    private long Fetch(int i, byte[] room)
    {
        new ReadOnlySpan<byte>(_all[i]->Seen, room.Length).CopyTo(room);
        return _all[i]->Place;
    }

    /// <summary>On the other thread, after everything that has been asked for.</summary>
    public void Drop()
    {
        for (int i = 0; i < Many; i++) if (_all[i] != null) { Call(CardCopy.DropIt, i); _all[i] = null; }
        Go();
        _calls.Dispose();
        _count = 0;
    }
#endif
}
