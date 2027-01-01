using EFT;
using EFT.Interactive;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>A PDA that was dropped with a USB drive in it lies on the ground with the drive in its port.</summary>
internal sealed class DroppedStick
{
    private const float LooksFor = 8f; // it takes a moment until the game has made the thing on the ground
    private const int Newest = 60;

    private LootItem? _loot;
    private GameObject? _part;
    private Renderer? _pda;
    private string _of = "";
    private float _next, _until;

    /// <summary>Every frame of the raid.</summary>
    /// <param name="pda">The PDA with a drive in it that is not in the player's gear any more. Null: there is none.</param>
    public void Update(GameWorld? world, string? pda, DeviceUnit? unit, UsbDrive drive, DeviceModel? model)
    {
        if (_part != null && (pda != _of || _loot == null || _loot.ItemId != _of)) Clear(); // taken again, or its drive is elsewhere now
        if (pda == null || unit == null || world == null) { _of = ""; return; }
        if (pda != _of) (_of, _until, _next) = (pda, Time.time + LooksFor, 0f);
        if (_part != null)
        {
            // The game shows it a little later, and hides it from far away.
            if (_pda != null && _part.activeSelf != _pda.enabled) _part.SetActive(_pda.enabled);
            return;
        }
        if (Time.time < _next || Time.time > _until) return;
        _next = Time.time + 0.2f;
        if (Find(world, pda) is not { } loot) return;
        if (loot.GetComponentInChildren<MeshFilter>() is not { } shape || shape == null) return;
        if (model?.LooseStick(drive) is not { } part) return;
        // The model in the hands has its screen towards -z, the one of the item towards +z.
        part.transform.SetParent(shape.transform, false);
        Vector3 at = ArmPoser.StickAt(unit);
        part.transform.localPosition = new Vector3(-at.x, at.y, -at.z);
        part.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        part.layer = shape.gameObject.layer;
        (_loot, _part, _pda) = (loot, part, shape.GetComponent<MeshRenderer>());
        ActionLog.Did("the PDA on the ground has its USB drive in it");
    }

    private static LootItem? Find(GameWorld world, string id)
    {
        if (world.LootList is not { } all) return null;
        for (int i = all.Count - 1, least = Math.Max(0, all.Count - Newest); i >= least; i--)
            if (all[i]?.TryCast<LootItem>() is { } loot && loot != null && loot.ItemId == id) return loot;
        return null;
    }

    /// <summary>The game uses the thing on the ground again for the next PDA, so nothing of ours may stay on it.</summary>
    public void Clear()
    {
        if (_part != null) UnityEngine.Object.Destroy(_part);
        (_loot, _part, _pda, _of) = (null, null, null, "");
    }
}
