using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The damage on one screen: a picture over the page, and the glass with cracks in it. Both are made in the background and only when it got worse.</summary>
internal sealed class ScreenCracks
{
    private readonly record struct Wanted(string Id, int Step);
    private sealed record Made(Wanted Of, byte[] Page, byte[]? Glass);

    private static byte[]? _dust;
    private static bool _reported;

    private readonly RawImage? _over;
    private Texture2D? _page, _glass;
    private Task<Made>? _making;
    private bool _glassDone;
    private Wanted _shown = new("", 0);
    private float _seen = -1f;

    /// <summary>The glass with its cracks. Null: it has none.</summary>
    public Texture2D? Glass => _shown.Step > 0 ? _glass : null;

    /// <param name="canvas">Goes on top of what is on it by now.</param>
    public ScreenCracks(Transform canvas)
    {
        _over = PdaScreen.Picture(canvas, Texture2D.whiteTexture, 0f, 0f, PdaScreen.PageWidth, PdaScreen.PageHeight, Color.white);
        if (_over != null) _over.enabled = false;
    }

    /// <summary>The clean glass, how bright and how well it mirrors. The one that is drawn cannot be read any more.</summary>
    public static void LoadPictures()
    {
        byte[] file = DeviceModel.Bytes("glass_dust.png");
        var read = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            if (!ImageConversion.LoadImage(read, new Il2CppStructArray<byte>(file), false) || read.width != ScreenDamage.GlassWide || read.height != ScreenDamage.GlassHigh) throw new InvalidDataException("the dust has another size");
            // It is up to the game where it puts the alpha.
            int alpha = read.format switch { TextureFormat.ARGB32 => 0, TextureFormat.RGBA32 or TextureFormat.BGRA32 => 3, _ => throw new InvalidDataException($"the dust came as {read.format}") };
            byte[] all = Compat.Bulk.Read(read.GetRawTextureData());
            var dust = new byte[ScreenDamage.GlassWide * ScreenDamage.GlassHigh * 2];
            for (int i = 0; i < dust.Length; i += 2) (dust[i], dust[i + 1]) = (all[i * 2 + 1], all[i * 2 + alpha]); // it is grey, so any colour will do
            _dust = dust;
        }
        finally { UnityEngine.Object.Destroy(read); }
    }

    /// <summary>Every frame. Returns true when the page looks different.</summary>
    /// <param name="id">Which PDA it is.</param>
    /// <param name="wear">0 to 1.</param>
    /// <param name="lit">How much of the page is to be seen, 0 to 1.</param>
    /// <param name="glassChanged">There is another Glass now.</param>
    public bool Update(string id, float wear, float lit, out bool glassChanged)
    {
        glassChanged = false;
        bool changed = false;
        var wanted = new Wanted(id, Plugin.Settings.ScreenDamage.Value ? ScreenDamage.StepOf(wear) : 0);
        if (_making is { IsCompleted: true } done)
        {
            try
            {
                if (done.Result.Of.Id != id || wanted.Step == 0) _making = null; // nobody wants it any more
                // One of them in a frame, they are large.
                else if (!_glassDone) { ShowGlass(done.Result); _glassDone = true; }
                else
                {
                    ShowPage(done.Result);
                    _making = null;
                    changed = glassChanged = true;
                }
            }
            catch (Exception e)
            {
                _making = null;
                Fail(e.GetBaseException());
            }
        }
        if (wanted != _shown)
        {
            // Another PDA, or this one was repaired: what is there does not belong to it.
            if (_shown.Step > 0 && (wanted.Step == 0 || wanted.Id != _shown.Id)) { _shown = wanted with { Step = 0 }; changed = glassChanged = true; }
            if (wanted.Step == 0) _shown = wanted;
            else if (_making == null && !_failed)
            {
                byte[]? dust = _dust;
                _glassDone = false;
                _making = Task.Run(() =>
                {
                    DamageLook look = DamageLook.Of(wanted.Id);
                    using var file = new MemoryStream(DeviceModel.Bytes($"screen_{look.Set}.bin"));
                    var damage = new ScreenDamage(file);
                    return new Made(wanted, damage.Page(wanted.Step, look), dust == null ? null : damage.Glass(wanted.Step, look, dust));
                });
            }
        }
        if (_over == null) return changed;
        float seen = _shown.Step > 0 ? lit : 0f;
        if (Mathf.Approximately(seen, _seen)) return changed;
        _seen = seen;
        _over.enabled = seen > 0f;
        _over.color = new Color(1f, 1f, 1f, seen);
        return true;
    }

    private bool _failed;

    private void Fail(Exception e)
    {
        _failed = true; // not again and again
        if (!_reported) Plugin.Logger.LogWarning($"The damage on the screen could not be made: {e}");
        _reported = true;
    }

    private void ShowGlass(Made made)
    {
        if (made.Glass == null) return;
        if (_glass == null) _glass = New("FieldTerminal cracked glass", ScreenDamage.GlassWide, ScreenDamage.GlassHigh, true);
        Fill(_glass, made.Glass);
    }

    private void ShowPage(Made made)
    {
        if (_page == null) _page = New("FieldTerminal cracks", ScreenDamage.Wide, ScreenDamage.High, false);
        Fill(_page, made.Page);
        if (_over != null) _over.texture = _page;
        _shown = made.Of;
    }

    /// <param name="glass">Seen from far and near, so with smaller copies. Its numbers are no colours.</param>
    private static Texture2D New(string name, int wide, int high, bool glass)
    {
        var texture = new Texture2D(wide, high, TextureFormat.RGBA32, glass, glass)
        {
            name = name, hideFlags = HideFlags.DontUnloadUnusedAsset, filterMode = glass ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = glass ? 8 : 1, wrapMode = TextureWrapMode.Clamp,
        };
        Compat.FullSize.Keep(texture);
        return texture;
    }

    private static void Fill(Texture2D texture, byte[] data)
    {
        var all = new Il2CppStructArray<byte>(data.Length);
        Compat.Bulk.Copy(data, all);
        texture.LoadRawTextureData(all);
        texture.Apply(false, false);
    }

    public void Destroy()
    {
        foreach (Texture2D? texture in new[] { _page, _glass }) if (texture != null) UnityEngine.Object.Destroy(texture);
        _page = _glass = null;
    }
}
