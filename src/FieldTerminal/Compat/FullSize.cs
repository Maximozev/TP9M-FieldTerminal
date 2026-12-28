using UnityEngine;

namespace FieldTerminal.Compat;

/// <summary>
/// Textures as large as they are made, whatever the game's texture quality is. In Unity 6 (5.0) that is so for every texture a mod makes. In 4.1
/// they follow the quality, and that is its lowest while the game starts: the PDA's lost three quarters of their width and height then, for good,
/// because their data is handed over and not kept.
/// </summary>
internal static class FullSize
{
    /// <summary>Before its data comes.</summary>
    public static void Keep(Texture2D texture)
    {
#if NETFRAMEWORK
        texture.ignoreMipmapLimit = true;
#endif
    }
}
