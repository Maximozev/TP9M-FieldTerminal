using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;
using FieldTerminal.Core.Satellite;

/// <summary>What is on the map, its floors and the size of its names. The first two are JoelHauser's.</summary>
static class MapTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    public static void Run(Action<string, Action> test)
    {
        test("a marker is known by its category and picture, and an unknown one is not lost", () =>
        {
            Eq(MapKind.Pmc, MapKinds.Of("Enemy Player", null));
            Eq(MapKind.LockedDoor, MapKinds.Of("Locked Door", "Markers/door_with_lock.png"));
            Eq(MapKind.KeyDoor, MapKinds.Of("LockedDoor", "Markers/door_with_key.png"));
            Eq(MapKind.Airdrop, MapKinds.Of("Airdrop", "Markers/airdrop.png"));
            Eq(MapKind.Helicopter, MapKinds.Of("Airdrop", "Markers/helicopter.png"));
            Eq(MapKind.ContainerLoot, MapKinds.Of("Loot", "Markers/container.png"));
            Eq(MapKind.Loot, MapKinds.Of("Loot", null));
            Eq(MapKind.Other, MapKinds.Of("None", null)); Eq(MapKind.Other, MapKinds.Of(null, null)); Eq(MapKind.Other, MapKinds.Of("New thing", "x.png"));
            // The list of switches is looked up by the number of the kind.
            Eq(Enum.GetValues<MapKind>().Length, MapKinds.All.Select(k => k.Kind).Distinct().Count());
            Eq(MapKinds.All.Count, MapKinds.All.Select(k => k.Name).Distinct().Count());
        });
        test("Satellite: the keys go through the floors of a building, above the highest lies the view from above", () =>
        {
            int[] floors = [2, 3, 4];
            var seen = new List<string>();
            int now = 2;
            for (int i = 0; i < 4; i++) { now = FloorSteps.Step(floors, now, 1); seen.Add(FloorSteps.Name(floors, 3, now)); }
            for (int i = 0; i < 4; i++) { now = FloorSteps.Step(floors, now, -1); seen.Add(FloorSteps.Name(floors, 3, now)); }
            string all = string.Join(", ", seen);
            True(all == "Ground floor, Floor 2, From above, From above, Floor 2, Ground floor, Basement, Basement", all);
            True(FloorSteps.Step([5], 5, 1) == 0, "floor steps"); True(FloorSteps.Step([5], 0, -1) == 5, "floor steps"); True(FloorSteps.Step([5], 99, -1) == 5, "floor steps"); // one it does not know counts as from above
            True(FloorSteps.Name([1, 2, 3], 3, 1) == "Basement 2", "floor steps"); True(FloorSteps.Name([4, 5], 0, 4) == "Ground floor", "floor steps");
        });
        test("names get smaller the further the map is zoomed out, in few steps, and never flicker between two of them", () =>
        {
            Eq(1f, NameShrink.Of(1f)); Eq(1f, NameShrink.Of(0.6f, 0.7f)); Eq(0.8f, NameShrink.Of(null, 0.8f)); True(NameShrink.Of(0f) is > 0.5f and < 0.6f, "all the way out");
            float now = 1f; int changes = 0; for (float zoom = 1f; zoom >= 0f; zoom -= 0.002f) { float next = NameShrink.Of(zoom, now); True(next <= now, "it only gets smaller"); if (next != now) changes++; now = next; }
            True(changes is > 4 and < 12, $"{changes} changes");
            for (float zoom = 0f; zoom <= 0.55f; zoom += 0.01f) { float size = NameShrink.Of(zoom), a = NameShrink.Of(zoom + 0.004f, size), b = NameShrink.Of(zoom - 0.004f, a); Eq(a, b); }
        });
        test("the pointer stays on the screen, tells how far it really went, and crosses the view as fast as the aim", () =>
        {
            var p = new ScreenPointer(400f, 280f); for (int i = 0; i < 50; i++) p.Move(40f, 0f, 1f / 60f); Eq((397f, 140f, 0f), (p.X, p.Y, p.MovedX)); p.Move(0f, 20f, 1f / 60f); Eq((120f, -20f), (p.Y, p.MovedY));
            float unit = 0.0004f, far = ScreenPointer.PerAxis(0.4f, 0.25f, unit), near = ScreenPointer.PerAxis(0.4f, 0.125f, unit); True(Math.Abs(near * 2f - far) < 0.001f, "closer is slower"); Eq(0f, ScreenPointer.PerAxis(1f, 1f, 0f));
        });
        test("a click finds the task that lies there, and picks a setting or a place on its bar", () =>
        {
            var c = new TaskCursor { View = 50f }; Eq(null, c.At(0f, out _)); c.SetTasks(["a", "b", "c"]); c.SetHeights([30f, 100f, 20f]);
            Eq(0, c.At(0f, out _)); Eq(1, c.At(35f, out float down)); Eq(5f, down); Eq(2, c.At(149f, out _)); Eq(null, c.At(150f, out _)); Eq(null, c.At(-1f, out _)); c.Pick(2); Eq("c", c.Selected); c.Pick(3); Eq("c", c.Selected);
            float value = 1f; bool on = false; PdaOption number = PdaOption.Number("a", "n", 0.5f, 2f, 0.1f, () => value, v => value = v), flip = PdaOption.Switch("a", "s", () => on, v => on = v);
            Eq(true, number.To(1f)); Eq(2f, value); Eq(false, number.To(3f)); Eq(true, number.To(0.21f)); Eq(0.8f, value); Eq(false, flip.To(1f));
            var o = new OptionCursor([number, flip]); o.Press(); Eq(true, o.IsChanging); o.Pick(1); Eq((1, false), (o.Index, o.IsChanging)); o.Pick(9); Eq(1, o.Index);
        });
    }
}
