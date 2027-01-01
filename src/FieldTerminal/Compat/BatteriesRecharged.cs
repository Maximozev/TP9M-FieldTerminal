using FieldTerminal.Core;
using HarmonyLib;
#if NETFRAMEWORK
using BepInEx.Bootstrap;
#else
using BepInEx.Unity.IL2CPP;
#endif

namespace FieldTerminal.Compat;

/// <summary>
/// Batteries Recharged by OmniArcher. It writes the charge on all batteries itself, and its "Realistic battery charge" hides how full they are. The PDA goes along
/// with that in the inventory and in the window for batteries. Its own screen still shows the battery inside, as a device does.
/// </summary>
internal static class BatteriesRecharged
{
    private const string Id = "com.omnia.batteriesrecharged";
    private static bool _looked, _isThere;
    private static Func<bool>? _hides;

    public static bool IsThere
    {
        get
        {
            if (!_looked) Find();
            return _isThere;
        }
    }

    /// <summary>The player has chosen there not to see how full a battery is. Asked each time, because it can change during a raid.</summary>
    public static bool HidesCharge
    {
        get
        {
            if (!IsThere || _hides == null) return false;
            try { return _hides(); }
            catch (Exception e)
            {
                _hides = null;
                Plugin.Logger.LogWarning($"Batteries Recharged does not say whether it hides the charge, so the PDA shows it: {e}");
                return false;
            }
        }
    }

    private static void Find()
    {
        _looked = true;
        try
        {
#if NETFRAMEWORK
            if (!Chainloader.PluginInfos.TryGetValue(Id, out var mod)) return;
#else
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Id, out var mod)) return;
#endif
            _isThere = true;
            if (mod.Instance?.GetType() is { } plugin && AccessTools.Property(plugin, "ChargeHidden")?.GetGetMethod(true) is { IsStatic: true } hides && hides.ReturnType == typeof(bool))
                _hides = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), hides);
            Plugin.Logger.LogInfo($"Batteries Recharged found: {(_hides == null ? "it does not say whether it hides the charge, so the PDA shows it" : $"the PDA goes by its charge setting, hidden now: {HidesCharge}")}");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Batteries Recharged could not be read, so the PDA always shows the charge: {e}"); }
    }
}
