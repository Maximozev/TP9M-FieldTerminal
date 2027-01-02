using System.Reflection;
using FieldTerminal.Core;
using UnityEngine;
#if NETFRAMEWORK
using BepInEx.Bootstrap;
#else
using BepInEx.Unity.IL2CPP;
#endif

namespace FieldTerminal;

/// <summary>
/// Shows the stickers and camos that the player has put on the PDA with Camo And Stickers by 7Bpencil on the PDA in the hands too. Its own object stands where the
/// item has its middle: the item shows its front the other way. Without that mod nothing happens here.
/// It has to let go before its object is gone, or that mod goes on drawing on something that is not there.
/// </summary>
internal sealed class PaintedCase(IntPtr pointer) : MonoBehaviour(pointer)
{
    private const byte Hands = 2; // what the case has as _StencilType
    private const float Every = 1f;

    private static StickerMod? _stickers;
    private static CamoMod? _camos;
    private static bool _searched;

    private readonly List<(MeshRenderer Renderer, Vector3 Pivot)> _parts = [];
    private string? _item;
    private Texture? _picture;
    private float _next;
    private int _id;
    private bool _stickersOn, _camosOn;

    /// <summary>A part of the case, without the lights: those have pictures of their own.</summary>
    /// <param name="pivot">Where it is at rest. A sticker stays on its part when a key goes down or the cover slides.</param>
    public void Add(MeshRenderer renderer, Vector3 pivot) => _parts.Add((renderer, pivot));

    /// <summary>In every frame in which the PDA can be seen.</summary>
    /// <param name="item">The item's own ID, or null when the PDA is no item.</param>
    /// <param name="picture">The case's picture as it is now. Camos take the shine from it.</param>
    public void Step(string? item, Texture? picture)
    {
        if (_item == item && _picture == picture && Time.unscaledTime < _next) return;
        if (!_searched) Find();
        if (_stickers == null && _camos == null || !gameObject.activeInHierarchy) return;
        _next = Time.unscaledTime + Every;
        if (_id == 0) _id = gameObject.GetInstanceID();
        if (_item != item) TakeOff();
        if (_picture != picture) TakeCamoOff();
        (_item, _picture) = (item, picture);
        if (item == null) return;
        try { Stick(item); }
        catch (Exception e) { GiveUp(ref _stickers, "stickers", e); _stickersOn = false; }
        try { Paint(item); }
        catch (Exception e) { GiveUp(ref _camos, "camos", e); _camosOn = false; }
    }

    private void Stick(string item)
    {
        if (_stickers == null) return;
        object? entry = _stickers.Of(item);
        if (entry == null) { TakeStickersOff(); return; }
        if (!_stickers.IsOn(entry, _id))
        {
            TakeStickersOff();
            gameObject.layer = _parts[0].Renderer.gameObject.layer; // that mod asks here which cameras see it
            _stickersOn = true;
            _stickers.PutOn(item, entry, _id, transform, _parts.Select(p => new PaintedPart(p.Renderer, ToItem(p.Pivot), p.Renderer.GetComponent<MeshFilter>().sharedMesh.bounds)));
            ActionLog.Did("the stickers of Camo And Stickers are on the PDA");
        }
        _stickers.Mark(entry, _id, Hands);
    }

    private void Paint(string item)
    {
        if (_camos == null) return;
        object? entry = _camos.Of(item);
        if (entry == null) { TakeCamoOff(); return; }
        if (_camos.IsOn(entry, _id)) return;
        TakeCamoOff();
        _camosOn = true;
        _camos.PutOn(item, entry, _id, _parts.Select(p => (object)p.Renderer));
        ActionLog.Did("the camo of Camo And Stickers is on the PDA");
    }

    /// <summary>From a part at rest to the item, which has x and z the other way (make_item_bundle.py).</summary>
    private static Matrix4x4 ToItem(Vector3 pivot)
    {
        Matrix4x4 m = Matrix4x4.identity;
        (m.m00, m.m22) = (-1f, -1f);
        (m.m03, m.m13, m.m23) = (-pivot.x, pivot.y, -pivot.z);
        return m;
    }

    /// <summary>Before the case goes away or becomes that of another PDA.</summary>
    public void TakeOff()
    {
        TakeStickersOff();
        TakeCamoOff();
        _next = 0f;
    }

    private void TakeStickersOff()
    {
        if (!_stickersOn) return;
        _stickersOn = false;
        try { _stickers?.TakeOff(_id); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The stickers could not be taken off the PDA cleanly: {Cause(e)}"); }
    }

    private void TakeCamoOff()
    {
        if (!_camosOn) return;
        _camosOn = false;
        try { _camos?.TakeOff(_id); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The camo could not be taken off the PDA cleanly: {Cause(e)}"); }
    }

    private void OnDestroy() => TakeOff();

    private void GiveUp<T>(ref T? mod, string what, Exception e) where T : PaintMod
    {
        Plugin.Logger.LogWarning($"Camo And Stickers is different from what was expected, its {what} are not shown on the PDA in the hands: {Cause(e)}");
        try { mod?.TakeOff(_id); } catch (Exception) { /* It was told above. */ }
        mod = null;
    }

    private static Exception Cause(Exception e) => e is TargetInvocationException { InnerException: { } inner } ? inner : e;

    private static void Find()
    {
        _searched = true;
        _stickers = Find("7Bpencil.WeaponCamoAndStickers", "stickers", t => new StickerMod(t));
        _camos = Find("7Bpencil.MaterialEditor", "camos", t => new CamoMod(t));
    }

    private static T? Find<T>(string id, string what, Func<Type, T> make) where T : PaintMod
    {
        try
        {
#if NETFRAMEWORK
            if (!Chainloader.PluginInfos.TryGetValue(id, out var mod)) return null;
#else
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(id, out var mod)) return null;
#endif
            if (mod.Instance?.GetType() is not { } plugin) return null;
            T found = make(plugin);
            Plugin.Logger.LogInfo($"Camo And Stickers found: its {what} are shown on the PDA in the hands");
            return found;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"This version of Camo And Stickers does not fit, its {what} are not shown on the PDA in the hands: {e.Message}");
            return null;
        }
    }
}
