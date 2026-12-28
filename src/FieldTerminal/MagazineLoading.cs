using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Continuous Load Ammo, a mod that loads magazines outside the inventory. That takes both hands: the PDA is put away first, then the loading starts, and
/// the weapon comes back when the magazine is done. That mod asks the hands which weapon it is for, and with the PDA they hold none, so it is told here.
/// Without that mod nothing of this happens.
/// </summary>
internal static class MagazineLoading
{
    public const string Id = "com.ozen.continuousloadammo";
    private const string Controller = "ContinuousLoadAmmo.Controllers.LoadAmmoController", Main = "ContinuousLoadAmmo.ContinuousLoadAmmo";

    private static FieldInfo? _key;

    /// <summary>Its key is held: the wheel picks the ammo now, and leaves the PDA alone.</summary>
    public static bool HasKey
    {
        get
        {
            if (_key?.GetValue(null) is not BepInEx.Configuration.ConfigEntryBase { BoxedValue: { } keys }) return false;
            return keys.GetType().GetProperty("MainKey")?.GetValue(keys) is KeyCode key && key != KeyCode.None && Input.GetKey(key);
        }
    }

    public static void Patch(Harmony harmony)
    {
        Type? loads = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(Controller, false)).LastOrDefault(t => t != null);
        if (loads == null) return;
        try
        {
            _key = loads.Assembly.GetType(Main)?.GetField("QuickLoadHotkey", BindingFlags.Public | BindingFlags.Static);
            int found = 0;
            // Its versions start in two ways, and one of them may call the other.
            foreach (MethodInfo start in loads.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (start.Name is not ("LoadMagazine" or "LoadMagazineAsync")) continue;
                if (start.ReturnType == typeof(Task)) harmony.Patch(start, new HarmonyMethod(typeof(MagazineLoading), nameof(BeforeTask)));
                else if (start.ReturnType == typeof(void)) harmony.Patch(start, new HarmonyMethod(typeof(MagazineLoading), nameof(BeforeStart)));
                else continue;
                found++;
            }
            if (found == 0) throw new MissingMethodException(Controller, "LoadMagazine");
            harmony.Patch(AccessTools.Method(loads, "GetCurrentWeaponCaliber") ?? throw new MissingMethodException(Controller, "GetCurrentWeaponCaliber"), postfix: new HarmonyMethod(typeof(MagazineLoading), nameof(AfterCaliber)));
            Plugin.Logger.LogInfo("Continuous Load Ammo found: the PDA makes way for loading a magazine");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Continuous Load Ammo has changed, so the PDA may be in the way of loading a magazine: {e.Message}"); }
    }

    private static bool May(Action start, Action dropped)
    {
        try { return PdaController.Instance is not { } pda || pda.MayLoad(start, dropped); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Checking the loading of a magazine failed, letting it through: {e}");
            return true;
        }
    }

    private static bool BeforeStart(object __instance, MethodBase __originalMethod, object[] __args) =>
        May(() => __originalMethod.Invoke(__instance, __args), () => { });

    private static bool BeforeTask(object __instance, MethodBase __originalMethod, object[] __args, ref Task __result)
    {
        // Whoever asked waits for this one, also when a whole row of cartridges is loaded one after the other. So it always comes to an end.
        var later = new TaskCompletionSource<bool>();
        void Start()
        {
            try
            {
                ((Task)__originalMethod.Invoke(__instance, __args)!).ContinueWith(done =>
                {
                    if (done.IsFaulted) later.TrySetException(done.Exception!.InnerExceptions);
                    else if (done.IsCanceled) later.TrySetCanceled();
                    else later.TrySetResult(true);
                }, TaskContinuationOptions.ExecuteSynchronously);
            }
            catch (Exception e)
            {
                later.TrySetException(e);
                throw;
            }
        }
        if (May(Start, () => later.TrySetCanceled())) return true;
        __result = later.Task;
        return false;
    }

    private static void AfterCaliber(ref string __result)
    {
        if (!string.IsNullOrEmpty(__result)) return;
        try { __result = PdaController.Instance?.StowedCaliber ?? __result; }
        catch (Exception e) { Plugin.Logger.LogWarning($"The weapon behind the PDA is not known: {e.Message}"); }
    }
}
