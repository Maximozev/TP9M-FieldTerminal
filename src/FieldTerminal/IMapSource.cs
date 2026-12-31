using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>The floor that the map shows now.</summary>
/// <param name="Changed">False: it was the last one in that direction.</param>
internal readonly record struct MapLevel(string Name, bool Changed);

/// <summary>
/// A mod that lends the PDA its map: Dynamic Maps or Satellite. The PDA only talks to the one that is chosen, see PdaMap.
/// Nothing in here may throw; what goes wrong is logged once and ends in Failed.
/// </summary>
internal interface IMapSource
{
    /// <summary>As players know it.</summary>
    string Name { get; }
    bool IsInstalled { get; }
    /// <summary>It is there, but cannot be used. Why says it in a few words for the page.</summary>
    bool Failed { get; }
    string Why { get; }

    /// <summary>Shows the map in this place on the page. False: not yet, asked again a little later.</summary>
    bool TryShow(RectTransform host);
    bool IsVisible { get; }
    void Hide();
    /// <summary>The PDA is put away. What takes long to open again may stay ready, as long as the player's own map does not need it.</summary>
    /// <param name="comesBack">Only for a moment: another device comes out right after it.</param>
    void Rest(bool comesBack);
    /// <summary>The place has another size now. False: it has to be shown again.</summary>
    bool Refit();
    /// <summary>Every frame while the map page is open.</summary>
    void Update(float deltaTime);
    /// <summary>Something on it moves or changed since it was last asked, so the page has to be drawn again.</summary>
    bool IsMoving { get; }

    /// <summary>The player has moved it away from where they stand.</summary>
    bool IsMoved { get; }
    bool Follow();
    /// <param name="right">In units of the page.</param>
    bool Pan(float right, float up);
    /// <param name="right">The point that stays where it is, from the middle of the page.</param>
    bool Zoom(float notches, float right = 0f, float up = 0f);
    bool ZoomTo(float level);
    /// <summary>0 to 1. Null: nothing to zoom.</summary>
    float? ZoomLevel { get; }

    /// <summary>Where a place in the raid is on the page, from its middle. Null: the map cannot say.</summary>
    Vector2? OnPage(Vector3 place);
    /// <summary>What lies at a point of the page: x and z in the raid.</summary>
    Vector2? Under(float right, float up);

    /// <summary>One floor up (1) or down (-1). It stays with that one until it follows the player again. Null: there is only one here.</summary>
    MapLevel? ChangeLevel(int by);

    /// <summary>Every frame, also while it is not shown. Null: its own colours. True when it looks different now.</summary>
    bool Paint(PageColours? page);

    /// <summary>What the player can choose to see on this map, for the PDA's settings page.</summary>
    IReadOnlyList<PdaOption> Options { get; }
}
