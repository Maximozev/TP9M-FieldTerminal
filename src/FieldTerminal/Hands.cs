using EFT;
using EFT.InventoryLogic;
using FieldTerminal.Core;

namespace FieldTerminal;

/// <summary>What the player holds and carries, and changing it through the game's own weapon switching.</summary>
internal sealed class Hands(Player player)
{
    private Item? _stowed;

    public PlayerContext Read()
    {
        Item? held = Held(), carried = Holstered();
        bool handgun = IsHandgun(held);
        return new PlayerContext(
            HasHandgun: handgun || IsHandgun(carried),
            HoldingHandgun: handgun,
            HoldingOtherItem: held != null && !handgun,
            ShortAction: NeedsBoth(player.HandsController?.TryCast<Player.FirearmController>()) || (handgun && IsVaulting),
            LongAction: player.IsInventoryOpened || IsClimbing,
            Alive: true,
            Inventory: player.IsInventoryOpened);
    }

    private string _doing = "";

    /// <summary>
    /// Something is done with the gun that takes the other hand as well: reloading, looking into the magazine or the chamber,
    /// emptying the chamber, clearing a jam, turning the gun over. Which ones was worked out by JoelHauser.
    /// </summary>
    private bool NeedsBoth(Player.FirearmController? gun)
    {
        string doing = gun == null ? "" : gun.IsInReloadOperation() ? "a reload" : gun.CurrentOperation is not { } now ? ""
            : now.TryCast<Player.FirearmController.UtilityOperation>() is { } looks ? looks._utilityOperationType == Player.FirearmController.UtilityOperation.EUtilityType.CheckFireMode ? "" : "a check"
            : now.TryCast<Player.FirearmController.RepairMalfunction>() != null ? "clearing a jam"
            : now.TryCast<Player.FirearmController.ExamineMalfunctionTypeOperation>() != null ? "a look at a jam"
            : now.TryCast<Player.FirearmController.DischargeOperation>() != null ? "emptying the chamber"
            : now.TryCast<Player.FirearmController.RollCylinderOperation>() != null ? "the cylinder" : "";
        if (doing != _doing) Plugin.Logger.LogInfo(doing.Length > 0 ? $"The gun takes both hands: {doing}" : "The gun is done with both hands");
        _doing = doing;
        return doing.Length > 0;
    }

    public bool AreEmpty => Held() == null;

    /// <summary>A gun was sent away and nothing else is done with it: the left hand can already leave it.</summary>
    public bool IsGunLeaving => _stowed != null && Held() is { } held && held.Pointer == _stowed.Pointer
        && player.HandsController?.TryCast<Player.FirearmController>() is { } gun && !gun.IsInReloadOperation();

    /// <summary>Going over something, with the left hand on it.</summary>
    public bool IsVaulting => player.CurrentStateName == EPlayerState.ClimbOver;

    /// <summary>
    /// Reaching for an item, a door, a container, a body or a switch. The game plays all of them with the same function of
    /// the hands, also while walking, and its state for it can end before the arm is back. So the arm's animation counts too.
    /// </summary>
    public bool IsReaching
    {
        get
        {
            bool now = player.CurrentStateName is EPlayerState.Pickup or EPlayerState.Loot or EPlayerState.Open or EPlayerState.Close or EPlayerState.Unlock
                or EPlayerState.DoorInteraction or EPlayerState.Plant || (player.HandsController?.IsInInteraction() ?? false);
            if (now != _reaching) Plugin.Logger.LogInfo($"Hands {(now ? "start" : "end")} an interaction, state {player.CurrentStateName}");
            return _reaching = now;
        }
    }

    private bool _reaching;

    /// <summary>Pulling oneself up with both hands.</summary>
    public bool IsClimbing => player.CurrentStateName == EPlayerState.ClimbUp;

    public bool IsHolding(Player.FirearmController gun) => player.HandsController is { } hands && hands.Pointer == gun.Pointer;

    /// <summary>Puts away whatever is held and remembers it.</summary>
    public void Empty()
    {
        Item? held = Held();
        if (held == null) return;
        _stowed = held;
        Plugin.Logger.LogInfo("Two hands: putting the weapon away");
        player.SetEmptyHands(null!);
    }

    /// <summary>With the handgun out there is nothing to give back later.</summary>
    public void Forget() => _stowed = null;

    public void TakeHandgun()
    {
        Item? handgun = Holstered();
        if (!IsHandgun(handgun)) handgun = IsHandgun(_stowed) ? _stowed : null;
        if (handgun == null) return;
        Plugin.Logger.LogInfo("One hand: taking the handgun");
        player.TryProceed(handgun, null!, true);
    }

    /// <summary>
    /// Takes the remembered weapon back, unless the player already took something else.
    /// Returns false while that weapon is still on its way out of the hands: try again later.
    /// </summary>
    public bool Restore()
    {
        if (_stowed == null) return true;
        Item? held = Held();
        if (held != null && held.Pointer == _stowed.Pointer) return false;
        _stowed = null;
        if (held != null) return true;
        Plugin.Logger.LogInfo("Taking the weapon back");
        player.TrySetLastEquippedWeapon(true);
        return true;
    }

    private Item? Held()
    {
        var hands = player.HandsController;
        return hands == null || hands.TryCast<Player.EmptyHandsController>() != null ? null : hands.Item;
    }

    private Item? Holstered() => player.Equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem;

    public static bool IsHandgun(Item? item) =>
        item != null && (item.TryCast<Pistol>() != null || item.TryCast<RevolverPistol>() != null);
}
