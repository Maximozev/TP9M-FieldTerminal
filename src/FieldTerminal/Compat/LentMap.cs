using UnityEngine;
#if NETFRAMEWORK
using BepInEx.Configuration;
#else
using BepInEx.Unity.IL2CPP.Configuration;
#endif

namespace FieldTerminal.Compat;

/// <summary>What stands behind the map that Dynamic Maps lends: its own screen, and in 4.1 one of ours in front of that.</summary>
internal static class LentMap
{
    /// <summary>The player presses one of its keys just now.</summary>
    public static bool IsPressed(object? shortcut) => shortcut is KeyboardShortcut key && key.MainKey != KeyCode.None && Input.GetKeyDown(key.MainKey) && key.Modifiers.All(m => Input.GetKey(m));

#if NETFRAMEWORK
    public static Behaviour Whole(object lent) => (Behaviour)(lent is BorrowedMap borrowed ? borrowed.Whole : lent);
    /// <summary>Its keys are off for as long as the PDA has the map.</summary>
    public static bool StopsKeys(object lent) => lent is BorrowedMap;
#else
    public static Behaviour Whole(object lent) => (Behaviour)lent;
    public static bool StopsKeys(object lent) => false;
#endif
}
