using AnimationSystem;
using EFT;
using EFT.InventoryLogic;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>What the player holds and carries, and changing it through the game's own weapon switching.</summary>
internal sealed class Hands(Player player)
{
    private Item? _stowed;
    private (Animator Arms, int Layer, int Look, int Frame)? _stopped;

    public PlayerContext Read()
    {
        Item? held = Held(), carried = Holstered();
        CheckStopped();
        bool handgun = IsHandgun(held);
        return new PlayerContext(
            HasHandgun: handgun || IsHandgun(carried),
            HoldingHandgun: handgun,
            HoldingOtherItem: held != null && !handgun,
            ShortAction: NeedsBoth(player.HandsController?.TryCast<Player.FirearmController>()) || (handgun && IsVaulting),
            LongAction: player.IsInventoryOpened || IsClimbing || LoadsMagazine(),
            Alive: true);
    }

    /// <summary>Something is done with the gun that takes the other hand as well: reloading, looking into the magazine or the chamber, taking the round out, clearing a jam, folding the stock, turning it over.</summary>
    private static bool NeedsBoth(Player.FirearmController? gun)
    {
        if (gun == null) return false;
        if (gun.IsInReloadOperation()) return true;
        if (gun.CurrentOperation is not { } now) return false;
        // Taken out with an empty chamber, the game loads it in the same movement.
        if (now.TryCast<Player.FirearmController.SpawnOperation>() is { } comes) return comes._ammoFromMagToChamber != null;
        if (now.TryCast<Player.FirearmController.UtilityOperation>() is { } looks) return looks._utilityOperationType != Player.FirearmController.UtilityOperation.EUtilityType.CheckFireMode;
        return now.TryCast<Player.FirearmController.RepairMalfunction>() != null || now.TryCast<Player.FirearmController.ExamineMalfunctionTypeOperation>() != null
            || now.TryCast<Player.FirearmController.RollCylinderOperation>() != null
            // The round out of the chamber, with a magazine in the gun and without, and the stock.
            || now.TryCast<Player.FirearmController.RechamberOperation>() != null || now.TryCast<Player.FirearmController.DischargeOperation>() != null
            || now.TryCast<Player.FirearmController.FoldStockOperation>() != null;
    }

    /// <summary>Closes the inventory as its key does. Only when it is open: the game would open it otherwise.</summary>
    public void CloseInventory()
    {
        if (player.IsInventoryOpened) player.GetComponent<GamePlayerOwner>()?.CloseInventoryIfOpen();
    }

    private float _loadsSince = -1f;

    /// <summary>Before this a loaded magazine has just been put back, and more may follow. Whoever loads it takes the weapon back himself.</summary>
    public float LoadedAt { get; private set; }

    /// <summary>
    /// A magazine is being loaded or unloaded outside the inventory, which only goes on with a mod for it. Anything that comes into the hands would end that.
    /// The game itself stops it as soon as the inventory is closed.
    /// </summary>
    private bool LoadsMagazine()
    {
        if (player.IsInventoryOpened || player.InventoryController?.TryCast<Player.PlayerInventoryController>()?._loadProcess == null) { _loadsSince = -1f; return false; }
        if (_loadsSince < 0f) _loadsSince = Time.time;
        LoadedAt = Mathf.Max(LoadedAt, Time.time + (Time.time - _loadsSince > 0.4f ? 2f : 0.4f));
        return true;
    }

    /// <summary>Of the weapon that was put away for the PDA. Null: none, or one is in the hands.</summary>
    public string? StowedCaliber()
    {
        if (!AreEmpty || (_stowed ?? player.LastEquippedWeaponOrKnifeItem)?.TryCast<Weapon>() is not { } gun) return null;
        string caliber = gun.AmmoCaliber;
        return caliber == "9x18PMM" ? "9x18PM" : caliber; // the cartridges of both have the same name
    }

    /// <summary>
    /// The weapon may come back into the hands. The game does that with the inventory open as well, after a med for example. Only a magazine that is
    /// being loaded there would be broken off.
    /// </summary>
    public bool MayRestore(PlayerContext now) => !now.LongAction || player.IsInventoryOpened && !IsClimbing && player.InventoryController?.TryCast<Player.PlayerInventoryController>()?._loadProcess == null;

    public bool AreEmpty => Held() == null;

    public bool HaveWeapon => player.HandsController?.TryCast<Player.FirearmController>() != null;

    /// <summary>The arms are used up, by whatever it was.</summary>
    public bool AreTired => player.Physical?.HandsStamina is { ForceMode: false } arms && arms.Current < ArmStrain.Tired;

    /// <summary>Of what is in the hands, with all that is on it.</summary>
    public float Weight => Held()?.TotalWeight ?? 0f;

    /// <summary>Takes from the game's own strength of the arms, so its sign shows it, the gun sways and it comes back as after aiming.</summary>
    /// <returns>False: nothing is left.</returns>
    public bool Strain(float weight, float dt)
    {
        // ForceMode: something keeps the player from getting tired at all.
        if (player.Physical?.HandsStamina is not { ForceMode: false } arms) return true;
        int before = (int)arms.Current;
        arms.Current = Mathf.Max(0f, arms.Current - ArmStrain.PerSecond(weight, player.Pose == EPlayerPose.Duck, player.Pose == EPlayerPose.Prone) * arms.Multiplier * dt);
        arms.DisableRestoration = Mathf.Max(arms.DisableRestoration, Time.time + 1f);
        if ((int)arms.Current != before) arms.InvokeChangedAction();
        return arms.Current > 0f;
    }

    /// <summary>At a machine gun that stands there. It needs both hands.</summary>
    public bool IsStationary => player.CurrentStateName == EPlayerState.Stationary;

    /// <summary>Going over something, with the left hand on it.</summary>
    public bool IsVaulting => player.CurrentStateName == EPlayerState.ClimbOver;

    /// <summary>
    /// The game moves the left arm itself: for a door, a key, a container, something on the ground, or a sign with the hand.
    /// True from the key press until the end of that movement. It does not do so while sprinting.
    /// </summary>
    public bool IsReaching => player.MovementContext?.PlayerAnimator?.AnimatedInteractions?.IsInteractionPlaying ?? false;

    /// <summary>How much of that movement the game shows on the left arm, 0 to 1. The rest is the arm at the weapon.</summary>
    public float LeftArmShown => 1f - player._firstPersonLeftHand;

    /// <summary>Pulling oneself up with both hands.</summary>
    public bool IsClimbing => player.CurrentStateName == EPlayerState.ClimbUp;

    /// <summary>The next round has to be loaded by hand when this is taken out.</summary>
    public static bool NeedsLoading(Item item) => item.TryCast<Weapon>() is { HasChambers: true, ChamberAmmoCount: 0 } gun && gun.GetCurrentMagazineCount() > 0;

    public bool IsHeld(Item item) => Held() is { } held && held.Pointer == item.Pointer;

    /// <summary>It is in the hands and has been made ready.</summary>
    public bool IsReady(Item gun) => IsHeld(gun) && player.HandsController.TryCast<Player.FirearmController>()?.CurrentOperation is { } now && now.TryCast<Player.FirearmController.SpawnOperation>() == null;

    public bool IsHolding(Player.FirearmController gun) => player.HandsController is { } hands && hands.Pointer == gun.Pointer;

    /// <summary>Puts away whatever is held and remembers it.</summary>
    public void Empty()
    {
        Item? held = Held();
        if (held == null)
        {
            // The weapon was still on its way back. Without this nothing was given back later, and the hands stayed empty for good.
            _stowed ??= player.LastEquippedWeaponOrKnifeItem;
            // One that the game has been asked for but does not show yet would come up over the PDA.
            if (IsChanging) player.SetEmptyHands(null!);
            return;
        }
        _stowed = held;
        StopInspecting();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        player.SetEmptyHands(null!);
        Plugin.Logger.LogInfo($"Two hands: putting the weapon away, the game took {watch.Elapsed.TotalMilliseconds:F1} ms for it");
    }

    /// <summary>
    /// Turning the weapon over goes on to its end before the game lets it go down, more than three seconds. So it is broken off first, the way the
    /// game does it itself when the trigger is pulled, and the arms ease back to the usual hold on their way down.
    /// </summary>
    private void StopInspecting()
    {
        try
        {
            if (player.HandsController?.TryCast<Player.FirearmController>() is not { } gun) return;
            if (gun.CurrentOperation?.TryCast<Player.FirearmController.UtilityOperation>() is not { } looks) return;
            if (looks._utilityOperationType != Player.FirearmController.UtilityOperation.EUtilityType.ExamineWeapon) return;
            looks.OnUtilityOperationStartEvent();
            looks.OnIdleStartEvent();
            string rest = gun.FirearmsAnimator.FullIdleStateName;
            Animator? arms = gun.FirearmsAnimator.Animator?.TryCast<UnityAnimatorWrapper>()?.Animator;
            // The hands are on the second layer in 4.1 and on the first in 5.0.
            int layer = arms == null ? -1 : arms.layerCount - 1;
            while (layer >= 0 && !arms!.HasState(layer, Animator.StringToHash(rest))) layer--;
            if (layer < 0) { ActionLog.Did($"weapon inspection stopped, but its movement plays on ({(arms == null ? "no animator" : $"no {rest} on {arms.layerCount} layers")})"); return; }
            _stopped = (arms!, layer, arms!.GetCurrentAnimatorStateInfo(layer).fullPathHash, Time.frameCount + 20);
            arms.CrossFadeInFixedTime(rest, 0.15f, layer);
            ActionLog.Did($"weapon inspection stopped, {rest} on layer {layer}");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The weapon inspection could not be stopped, the PDA comes after it: {e.Message}");
        }
    }

    /// <summary>A moment later: for the log, whether the game has not started the movement again.</summary>
    private void CheckStopped()
    {
        if (_stopped is not { } was || Time.frameCount < was.Frame) return;
        _stopped = null;
        if (was.Arms != null && !was.Arms.IsInTransition(was.Layer) && was.Arms.GetCurrentAnimatorStateInfo(was.Layer).fullPathHash == was.Look) Plugin.Logger.LogInfo("The weapon inspection went on although it was stopped");
    }

    /// <summary>With the handgun out there is nothing to give back later.</summary>
    public void Forget() => _stowed = null;

    public void TakeHandgun()
    {
        Item? handgun = Holstered();
        if (!IsHandgun(handgun)) handgun = IsHandgun(_stowed) ? _stowed : null;
        if (handgun == null) return;
        // The game makes the whole gun ready in this call, and that counts as the PDA's own work in the log.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        player.TryProceed(handgun, null!, true);
        Plugin.Logger.LogInfo($"One hand: taking the handgun, the game took {watch.Elapsed.TotalMilliseconds:F1} ms for it");
    }

    /// <summary>
    /// Takes the remembered weapon back, unless the player already took something else.
    /// Returns false while that weapon is still on its way out of the hands: try again later.
    /// </summary>
    public bool Restore()
    {
        Returns = false;
        if (_stowed == null) return true;
        Item? held = Held();
        if (held != null && held.Pointer == _stowed.Pointer) return false;
        // While the game still puts something away it can lose what it is asked for.
        if (held == null && IsChanging) return false;
        _stowed = null;
        if (held != null) return true;
        ActionLog.Did("weapon taken back into the hands");
        player.TrySetLastEquippedWeapon(true);
        return Returns = true;
    }

    /// <summary>The game is busy with a change of what is in the hands.</summary>
    private bool IsChanging => player.ProcessStatus != Player.EProcessStatus.None;

    /// <summary>The game was asked for the weapon, is not busy with it, and still there is nothing in the hands.</summary>
    public bool IsMissing => AreEmpty && !IsChanging;

    /// <summary>Asks once more for the weapon that did not come.</summary>
    public void AskAgain()
    {
        ActionLog.Did("the weapon did not come, asked for it again");
        player.TrySetLastEquippedWeapon(true);
    }

    /// <summary>The last Restore has asked the game for a weapon, so one is on its way into the hands.</summary>
    public bool Returns { get; private set; }

    private Item? Held()
    {
        var hands = player.HandsController;
        return hands == null || hands.TryCast<Player.EmptyHandsController>() != null ? null : hands.Item;
    }

    private Item? Holstered() => player.Equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem;

    public static bool IsHandgun(Item? item) =>
        item != null && (item.TryCast<Pistol>() != null || item.TryCast<RevolverPistol>() != null);
}
