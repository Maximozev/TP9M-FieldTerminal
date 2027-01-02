using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace FieldTerminal;

[BepInPlugin(Id, "Maximozev-FieldTerminal", "1.2.0")]
[BepInDependency(DynamicMapsId, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SatelliteId, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(MagazineLoading.Id, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(OtherPlayers.FikaId, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.maximozev.fieldterminal";
    public const string DynamicMapsId = "com.mpstark.dynamicmaps";
    public const string SatelliteId = "com.fums.satellite";

    internal static ManualLogSource Logger = null!;
    internal static Settings Settings = null!;

    /// <summary>Before any setting is asked for: the file may still have the names of Maximozev's version. A copy of it stays beside it.</summary>
    private void CarryOldSettings()
    {
        string path = Config.ConfigFilePath;
        try
        {
            if (!File.Exists(path) || Core.OldSettings.Carry(File.ReadAllText(path), out IReadOnlyList<string> told) is not { } text) return;
            File.Copy(path, path + ".before", true);
            File.WriteAllText(path, text);
            Config.Reload();
            Logger.LogInfo($"Settings carried over from an earlier version, the file before that is {Path.GetFileName(path)}.before:");
            foreach (string line in told) Logger.LogInfo("  " + line);
        }
        catch (Exception e) { Logger.LogWarning($"The settings of the earlier version could not be carried over: {e.Message}"); }
    }

    public override void Load()
    {
        Logger = Log;
        CarryOldSettings();
        Settings.KeepOldNames(Config);
        Settings = new Settings(Config);
        Settings.Arrange();
        Settings.KeepSaved();
        PdaMap.Begin(Config);
        // Before the first one is put on the PDA: a class of ours is unknown to the game until then.
        ClassInjector.RegisterTypeInIl2Cpp<GlassPasses>();
        ClassInjector.RegisterTypeInIl2Cpp<PaintedCase>();
        AddComponent<PdaController>();
        var harmony = new Harmony(Id);
        harmony.PatchAll(typeof(Plugin).Assembly);
        HandRequests.Patch(harmony);
        PdaMouse.Patch(harmony);
        MagazineLoading.Patch(harmony);
        PdaInInventory.Patch(harmony);
        ListenLine.Patch(harmony);
        PdaWear.Patch(harmony); PdaWearLine.Patch(harmony);
        OtherPlayers.Patch(harmony);
        GunGrip.Patch(harmony);
        Compat.EyeLight.Begin(harmony);
#if USB_DRIVES
        Logger.LogInfo("Dev build, with the USB drives");
#endif
        Logger.LogInfo($"Loaded. Dynamic Maps found: {IL2CPPChainloader.Instance.Plugins.ContainsKey(DynamicMapsId)}, Satellite found: {IL2CPPChainloader.Instance.Plugins.ContainsKey(SatelliteId)}");
    }
}
