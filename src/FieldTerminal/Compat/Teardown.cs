using BepInEx;
using BepInEx.Configuration;
using FieldTerminal.Compat;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// On the 4.1 client a plugin can be loaded again while the game runs (ScriptEngine). Then everything the old one has made
// or changed has to go, or it keeps running beside the new one. All of that is here and not spread over the classes.
namespace FieldTerminal;

public sealed partial class Plugin
{
    private readonly HotReloadTeardown _teardown = new();

    private void Undo(Harmony harmony, PdaController pda)
    {
        _teardown.Add(ForgetFiles);
        _teardown.Add(() => { if (pda) Destroy(pda); });
        // One by one, so that one that fails does not keep the others from running.
        foreach (Action step in pda.TearDownSteps().Reverse()) _teardown.Add(step);
        _teardown.Add(harmony.UnpatchSelf); // the steps run backwards: first the game stops calling us
    }

    private void OnDestroy() => _teardown.Run(Logger);

    /// <summary>Our meshes, pictures and sounds are marked to be kept by the game. They have a name of ours or that of a file in this plugin.</summary>
    private static void ForgetFiles()
    {
        var files = new HashSet<string>(typeof(Plugin).Assembly.GetManifestResourceNames().SelectMany(n => new[] { n, Path.GetFileNameWithoutExtension(n) }));
        foreach (Type kind in new[] { typeof(Mesh), typeof(Texture2D), typeof(RenderTexture), typeof(Material), typeof(AudioClip) })
        foreach (Object thing in Resources.FindObjectsOfTypeAll(kind))
            if ((thing.hideFlags & HideFlags.DontUnloadUnusedAsset) != 0 && (thing.name.StartsWith("FieldTerminal", StringComparison.Ordinal) || files.Contains(thing.name))) Destroy(thing);
    }
}

public sealed partial class PdaController
{
    /// <summary>As if the raid was over, and nothing stays ready for the next one.</summary>
    internal IEnumerable<Action> TearDownSteps() =>
    [
        () => { if (Instance == this) Instance = null; enabled = false; },
        EndWarmUp,
        Remove, // gives the arms and the map back
        Drop,
        _lens.Destroy,
        _lamp.Destroy,
        PdaMap.Release,
        OtherPlayers.Stop,
        _sounds.Close,
        () => _nextModel?.Destroy(),
        () => _model?.Destroy(),
        () => Plugin.Settings.Save(true),
    ];

    private void OnDestroy()
    {
        if (Instance != this) return;
        foreach (Action step in TearDownSteps())
            try { step(); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Clean-up: {e}"); }
    }
}

internal sealed partial class PdaSounds
{
    public void Close() { Stop(); _game.Close(); }
}

internal sealed partial class GameClips
{
    /// <summary>A bundle that stays open cannot be opened again, by us or by the game.</summary>
    public void Close()
    {
        foreach (AssetBundle bundle in _open) if (bundle != null) bundle.Unload(true);
        _open.Clear();
        _originals.Clear();
        foreach (AudioClip clip in _clips.Values) if (clip != null) Object.Destroy(clip);
        _clips.Clear();
    }
}

internal sealed partial class DynamicMapsBridge
{
    /// <summary>The map belongs to the player's own map screen again, in its own colours, at once and not a little in every frame.</summary>
    public void Release()
    {
        Hide();
        for (int i = 0; i < 1000 && _paint.IsOn; i++) Paint(null);
        if (_screen is BorrowedMap map && map != null) UnityEngine.Object.Destroy(map);
    }
}
