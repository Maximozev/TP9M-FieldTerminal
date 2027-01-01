using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>What the player does with a button. Which one that is depends on the device.</summary>
public enum Deed
{
    Ok, Up, Down, Left, Right,
    /// <summary>The mouse: on the map or on nothing, and on something that it drags.</summary>
    Click,
    /// <summary>The mouse on something that is switched, opened or picked.</summary>
    Choose,
    Page, Diary, Stats, Settings, Layers, Back, Follow, Camera,
    /// <summary>The wheel.</summary>
    ScrollUp, ScrollDown, ZoomIn, ZoomOut,
}

/// <summary>A key beside the pad.</summary>
/// <param name="Part">Its name in the mesh.</param>
/// <param name="Left">The left thumb presses it.</param>
/// <param name="X">Its place on the front, in metres from the middle of the case.</param>
/// <param name="Travel">How far it goes in, in metres.</param>
/// <param name="Tilt">How far it leans to the side that is pressed, in degrees.</param>
/// <param name="Slide">How far the hand goes up along the edge of the case to reach it, in metres.</param>
/// <param name="Over">The thumb above it: over its middle, and if it has sides also up, down, left and right.</param>
/// <param name="On">The same, pressing it.</param>
public sealed record DeviceKey(string Part, bool Left, float X, float Y, float Travel, float Tilt, float Slide, ThumbAt[] Over, ThumbAt[] On);

public sealed partial record DeviceUnit
{
    public IReadOnlyList<DeviceKey> Keys { get; init; } = [];
    /// <summary>The key that the thumb steers the pointer on. -1: it does that on the pad.</summary>
    public int Steers { get; init; } = -1;
    /// <summary>The key that is a touch pad to swipe over, see PadThumb. -1: none.</summary>
    public int Swipes { get; init; } = -1;

    /// <summary>The page that a deed opens.</summary>
    public static Deed For(PdaPage page) => page switch { PdaPage.Notices => Deed.Diary, PdaPage.Stats => Deed.Stats, PdaPage.Settings => Deed.Settings, _ => Deed.Page };

    /// <summary>Which button that is on this device: a key beside the pad and the side of it, or with -1 a side of the pad.</summary>
    public (int Key, ThumbSpot Spot) Button(Deed deed)
    {
        ThumbSpot way = deed switch
        {
            Deed.Up or Deed.ScrollUp or Deed.ZoomIn => ThumbSpot.Up, Deed.Down or Deed.ScrollDown or Deed.ZoomOut => ThumbSpot.Down, Deed.Left => ThumbSpot.Left, Deed.Right => ThumbSpot.Right, _ => ThumbSpot.Ok,
        };
        return Kind switch
        {
            // The arrows and OK are keys. Everything else is done on the touch pad above them: a tap, or a swipe for the wheel and to go back.
            PdaUnit.RuggedTablet => deed switch
            {
                Deed.Up or Deed.Down or Deed.Left or Deed.Right or Deed.Ok => (-1, way), Deed.Back => (Find("Touch"), ThumbSpot.Left), _ => (Find("Touch"), way),
            },
            PdaUnit.HandheldConsole => deed switch
            {
                Deed.Up or Deed.Down or Deed.Left or Deed.Right => (Find("Cross"), way),
                Deed.ScrollUp or Deed.ScrollDown => (Find("TouchLeft"), way),
                Deed.ZoomIn or Deed.ZoomOut => (-1, way), // the right stick
                Deed.Click => (Find("TouchRight"), way),
                Deed.Back => (Find("RoundRight"), way), Deed.Layers => (Find("RoundLeft"), way), Deed.Follow => (Find("RoundUp"), way),
                Deed.Page => (Find("SmallRight"), way), Deed.Diary => (Find("SmallLeft"), way), Deed.Stats => (Find("OblongLeft"), way), Deed.Settings => (Find("OblongRight"), way),
                _ => (Find("RoundDown"), way),
            },
            _ => deed switch
            {
                Deed.Page or Deed.Diary or Deed.Stats or Deed.Settings or Deed.Layers => (Find("KeyMenu"), way),
                Deed.Choose => (Find("KeyPlus"), way), Deed.Back => (Find("KeyRound"), way), Deed.Camera => (Find("KeyTool"), way),
                _ => (-1, way),
            },
        };
    }

    private int Find(string part)
    {
        for (int i = 0; i < Keys.Count; i++) if (Keys[i].Part == part) return i;
        return -1;
    }
}
