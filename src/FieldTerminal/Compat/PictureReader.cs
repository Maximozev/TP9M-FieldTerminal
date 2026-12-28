using UnityEngine;

namespace FieldTerminal.Compat;

/// <summary>
/// Gets a picture (of half numbers) from the graphics card without making the game wait for all of it. 4.1: the card hands it over when it is
/// done. 5.0 cannot do that, so it is read in strips, one in a frame.
/// By JoelHauser.</summary>
internal sealed class PictureReader
{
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
}
