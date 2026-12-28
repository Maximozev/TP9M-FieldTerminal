using UnityEngine;
#if NETFRAMEWORK
using Unity.Collections;
using UnityEngine.Rendering;
#endif

namespace FieldTerminal.Compat;

/// <summary>
/// Gets a picture (of half numbers) from the graphics card without making the game wait for all of it. 4.1: the card hands it over when it is
/// done. 5.0 cannot do that, so it is read in strips, one in a frame.
/// </summary>
internal sealed class PictureReader
{
#if NETFRAMEWORK
    /// <summary>Seconds between two looks at how bright a picture is.</summary>
    public const float Pause = 0.6f;

    private NativeArray<byte> _data;
    private AsyncGPUReadbackRequest _request;

    public PictureReader(RenderTexture from)
    {
        _data = new NativeArray<byte>(from.width * from.height * 8, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        _request = AsyncGPUReadback.RequestIntoNativeArray(ref _data, from, 0, TextureFormat.RGBAHalf);
    }

    /// <summary>Every frame. True: it is over.</summary>
    /// <param name="read">Gives the bytes, the lowest row first. Call it once, on any thread. Null: it failed.</param>
    public bool Step(out Func<byte[]>? read)
    {
        read = null;
        if (!_request.done) return false;
        NativeArray<byte> data = _data;
        if (_request.hasError) { data.Dispose(); return true; }
        read = () => { try { return data.ToArray(); } finally { data.Dispose(); } };
        return true;
    }

    /// <summary>Nobody wants it any more.</summary>
    public void Drop()
    {
        _request.WaitForCompletion();
        if (_data.IsCreated) _data.Dispose();
    }
#else
    public const float Pause = 3f; // the game waits for it a little
    private const int MostRows = 192;
    private readonly RenderTexture _from;
    private readonly byte[] _all;
    private readonly int _rows;
    private readonly Texture2D _strip;
    private int _next;

    public PictureReader(RenderTexture from)
    {
        _from = from;
        _all = new byte[from.width * from.height * 8];
        _rows = Math.Min(MostRows, from.height);
        _strip = new Texture2D(from.width, _rows, TextureFormat.RGBAHalf, false, true) { hideFlags = HideFlags.HideAndDontSave };
    }

    public bool Step(out Func<byte[]>? read)
    {
        read = null;
        bool done = false;
        RenderTexture before = RenderTexture.active;
        try
        {
            // The last strip may lie over the one before it.
            int from = Math.Min(_next, _from.height - _rows);
            RenderTexture.active = _from;
            _strip.ReadPixels(new Rect(0f, from, _from.width, _rows), 0, 0, false);
            _strip.GetRawTextureData().AsSpan().CopyTo(_all.AsSpan(from * _from.width * 8));
            _next = from + _rows;
            done = _next >= _from.height;
            if (done) read = () => _all;
            return done;
        }
        catch (Exception) { done = true; throw; }
        finally
        {
            RenderTexture.active = before;
            if (done) UnityEngine.Object.Destroy(_strip);
        }
    }

    public void Drop() { if (_strip != null) UnityEngine.Object.Destroy(_strip); }
#endif
}
