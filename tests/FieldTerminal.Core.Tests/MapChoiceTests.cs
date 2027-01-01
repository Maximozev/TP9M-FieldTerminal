using FieldTerminal.Core;

/// <summary>Which mod the map comes from, what is seen on it, and the longer settings page that needs.</summary>
internal static class MapChoiceTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    private static PdaOption Line(string section, string name) => PdaOption.Switch(section, name, () => true, _ => { });
    /// <summary>Two plain lines, then a section with a group of 2 and one of 10, then one more.</summary>
    private static List<PdaOption> Page(int loot = 10) =>
        [Line("Look", "a"), Line("Look", "b"), Line("General", "from").In("Map"), Line("General", "ink").In("Map"), .. Enumerable.Range(0, loot).Select(i => Line("Loot", $"loot {i}").In("Map")), Line("Reset", "all")];

    public static void Run(Action<string, Action> test)
    {
        test("automatic takes Satellite when it is there, and a map that fails is replaced by the other one", () =>
        {
            PdaMapFrom? Of(PdaMapFrom wanted, string dm, string sat) => MapChoice.Of(wanted, dm != "no", dm == "yes", sat != "no", sat == "yes");
            foreach (PdaMapFrom any in Enum.GetValues<PdaMapFrom>())
            {
                Same(null, Of(any, "no", "no"));
                Same(PdaMapFrom.DynamicMaps, Of(any, "yes", "no"));
                Same(PdaMapFrom.Satellite, Of(any, "no", "yes"));
                Same(PdaMapFrom.DynamicMaps, Of(any, "yes", "fails"));
                Same(PdaMapFrom.Satellite, Of(any, "fails", "yes"));
                Same(PdaMapFrom.DynamicMaps, Of(any, "fails", "no"));
                Same(PdaMapFrom.Satellite, Of(any, "no", "fails"));
            }
            Same(PdaMapFrom.Satellite, Of(PdaMapFrom.Automatic, "yes", "yes"));
            Same(PdaMapFrom.Satellite, Of(PdaMapFrom.Satellite, "yes", "yes"));
            Same(PdaMapFrom.DynamicMaps, Of(PdaMapFrom.DynamicMaps, "yes", "yes"));
            Same(PdaMapFrom.DynamicMaps, Of(PdaMapFrom.DynamicMaps, "fails", "fails")); // so that the page says why of the chosen one
        });
        test("names on the map get smaller zoomed out, in steps, and do not flicker between two", () =>
        {
            void Near(float a, float b) => True(Math.Abs(a - b) < 0.001f, $"{a} is {b}");
            Near(NameShrink.Of(1f), 1f); Near(NameShrink.Of(0.9f, 0.6f), 1f); Near(NameShrink.Of(0f), 0.5f); True(NameShrink.Of(0.45f) <= 0.76f, "clearly smaller at half zoom"); Near(NameShrink.Of(null, 0.7f), 0.7f);
            float size = 1f;
            var seen = new HashSet<float>();
            for (float zoom = 1f; zoom >= 0f; zoom -= 0.001f) seen.Add(size = NameShrink.Of(zoom, size));
            True(seen.Count <= 11, $"{seen.Count} sizes");
            float there = NameShrink.Of(0.3f, 1f);
            Near(NameShrink.Of(0.31f, there), there); Near(NameShrink.Of(0.29f, there), there);
        });
        test("a marker is known by its category and picture, and an unknown one is not lost", () =>
        {
            Same(MapKind.Pmc, MapKinds.Of("Enemy Player", null));
            Same(MapKind.LockedDoor, MapKinds.Of("Locked Door", "Markers/door_with_lock.png"));
            Same(MapKind.KeyDoor, MapKinds.Of("LockedDoor", "Markers/door_with_key.png"));
            Same(MapKind.Airdrop, MapKinds.Of("Airdrop", "Markers/airdrop.png"));
            Same(MapKind.Helicopter, MapKinds.Of("Airdrop", "Markers/helicopter.png"));
            Same(MapKind.ContainerLoot, MapKinds.Of("Loot", "Markers/container.png"));
            Same(MapKind.Loot, MapKinds.Of("Loot", null));
            Same(MapKind.Other, MapKinds.Of("None", null)); Same(MapKind.Other, MapKinds.Of(null, null)); Same(MapKind.Other, MapKinds.Of("New thing", "x.png"));
            // The list of switches is looked up by the number of the kind.
            Same(Enum.GetValues<MapKind>().Length, MapKinds.All.Select(k => k.Kind).Distinct().Count());
            Same(MapKinds.All.Count, MapKinds.All.Select(k => k.Name).Distinct().Count());
        });
        test("a long group of settings scrolls, and the picked line stays in view", () =>
        {
            var c = new OptionCursor(Page()) { Lines = 5 };
            Same("Look,Map,Reset", string.Join(",", c.Sections)); Same(0, c.Groups.Count);
            True(c.Open("Map"), "open"); Same("General,Loot", string.Join(",", c.Groups)); Same("2 3", string.Join(" ", c.Shown)); Same(1f, c.Size);
            True(c.OpenGroup("Loot"), "group"); Same("4 5 6 7 8", string.Join(" ", c.Shown)); Same(0.5f, c.Size); Same(0f, c.Place);
            for (int i = 0; i < 5; i++) c.Move(1);
            Same("5 6 7 8 9", string.Join(" ", c.Shown)); Same(9, c.Index);
            for (int i = 0; i < 2; i++) c.Move(-1);
            Same("5 6 7 8 9", string.Join(" ", c.Shown)); Same(7, c.Index);
            True(c.ScrollTo(1f), "to the end"); Same("9 10 11 12 13", string.Join(" ", c.Shown)); Same(9, c.Index); Same(1f, c.Place);
            True(!c.ScrollTo(1f), "nothing more"); True(c.ScrollTo(0f), "to the top"); Same(8, c.Index);
            c.Pick(6); True(c.Scroll(1), "the wheel moves the page"); Same("5 6 7 8 9", string.Join(" ", c.Shown)); Same(6, c.Index); Same(1, c.First); Same(5, c.At(c.First));
            c.Scroll(1); c.Scroll(1); Same("7 8 9 10 11", string.Join(" ", c.Shown)); Same(7, c.Index); True(c.Scroll(9), "to the end"); True(!c.Scroll(1), "and no further"); Same("Loot", c.Group); Same(10, c.Count); c.Scroll(-20); Same(0, c.First);
            c.Pick(13); c.Move(1); Same("Reset", c.Section); Same("14", string.Join(" ", c.Shown)); Same(1f, c.Size);
            c.Move(-1); Same("9 10 11 12 13", string.Join(" ", c.Shown));
        });
        test("every line of every section can be seen and picked", () =>
        {
            for (int lines = 1; lines < 8; lines++)
            {
                var c = new OptionCursor(Page()) { Lines = lines };
                do True(c.Shown.Contains(c.Index) && c.Shown.Count <= lines, $"line {c.Index} of {lines}"); while (c.Move(1));
                Same(14, c.Index);
                do True(c.Shown.Contains(c.Index), $"back at {c.Index}"); while (c.Move(-1));
                Same(0, c.Index);
            }
        });
        test("jumping goes to the first line of each group", () =>
        {
            var c = new OptionCursor(Page());
            True(c.Jump(1), "1"); Same(2, c.Index); True(c.Jump(1), "2"); Same(4, c.Index); True(c.Jump(1), "3"); Same(14, c.Index); True(!c.Jump(1), "the end");
            c.Pick(8); True(c.Jump(-1), "to the top of this one"); Same(4, c.Index); True(c.Jump(-1), "before"); Same(2, c.Index); True(c.Jump(-1), "first"); Same(0, c.Index); True(!c.Jump(-1), "the start");
        });
        test("another map brings other lines, and the picked one stays when it still exists", () =>
        {
            var c = new OptionCursor(Page()) { Lines = 5 };
            c.Pick(3); c.Use(Page(2)); Same("ink", c.Selected.Name); Same("2 3", string.Join(" ", c.Shown));
            c.Pick(5); c.Use(Page(0)); Same("Map", c.Section); Same("from", c.Selected.Name); Same(0, c.Groups.Count);
            c.Pick(4); c.Use(Page()); Same("all", c.Selected.Name); Same(14, c.Index);
        });
        test("the short list has what is marked for it, or else every switch", () =>
        {
            PdaOption size = PdaOption.Number("x", "size", 0f, 1f, 0.1f, () => 0f, _ => { });
            Same("a,c", string.Join(",", PdaOption.Short([Line("x", "a"), size, Line("x", "c")]).Select(o => o.Name)));
            Same("size,c", string.Join(",", PdaOption.Short([Line("x", "a"), size.Quick(), Line("x", "c").Quick()]).Select(o => o.Name)));
            PdaOption moved = Line("x", "a").Quick().Noted(() => "why").In("Map");
            Same(("Map", "x", true, "why"), (moved.Section, moved.Group, moved.IsQuick, moved.Note())); Same("", moved.In("Layers", "").Group);
        });
    }
}
