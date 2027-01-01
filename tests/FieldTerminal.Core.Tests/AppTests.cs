using FieldTerminal.Core;

/// <summary>The apps on the fifth page: which there are, their order, and the keys that go through them.</summary>
internal static class AppTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    private static PdaOption Line(string section, string name) => PdaOption.Switch(section, name, () => true, _ => { });

    public static void Run(Action<string, Action> test)
    {
        test("apps are pinned, taken away and moved, and that is kept as text", () =>
        {
            string text = AppNames.Usual;
            var board = new AppBoard(() => text, t => text = t);
            Same("Camera//Photo or video,Settings,Mouse//Mouse on the PDA,Player,Snake,Falling Blocks,Games", string.Join(",", board.All));
            string sound = AppNames.Of("Sound"), ink = AppNames.Of(Line("General", "ink").In("Map"));
            Same("Sound/", sound); Same("Map/General/ink", ink);
            True(board.Toggle(sound), "pinned"); True(board.Toggle(ink), "pinned too"); Same($"{AppNames.Usual}|{AppNames.Mouse}|Player|Snake|Falling Blocks|Games|Sound/|Map/General/ink", text);
            True(board.Move(ink, AppNames.Camera), "to the front"); Same("Map/General/ink", board.All[0]); Same(AppNames.Camera, board.All[1]);
            True(board.Move(ink, sound), "to the end"); Same("Map/General/ink", board.All[8]); Same(sound, board.All[7]);
            True(!board.Move(ink, ink) && !board.Move("x", ink), "nothing to move");
            True(!board.Toggle(sound), "taken away"); True(!board.Has(sound) && board.All.Count == 8, "gone");
            True(board.Toggle(AppNames.Settings) && board.Has(AppNames.Settings), "the settings stay"); True(board.Toggle(AppNames.Mouse) && board.Has(AppNames.Mouse), "the switch for the mouse too");
        });
        test("the player is in every layout, can be moved and not taken away, and a release has it without the games", () =>
        {
            bool dev = DriveUpdates.AreIn;
            try
            {
                DriveUpdates.AreIn = true;
                string text = "Settings|Sound/"; var board = new AppBoard(() => text, t => text = t); // from before there was a player
                Same("Settings,Mouse//Mouse on the PDA,Sound/,Player,Snake,Falling Blocks,Games", string.Join(",", board.All));
                True(board.Toggle(AppNames.Player) && board.Has(AppNames.Player), "it stays"); True(board.Move(AppNames.Player, AppNames.Settings), "moved"); Same("Player|Settings|Mouse//Mouse on the PDA|Sound/|Snake|Falling Blocks|Games", text);
                DriveUpdates.AreIn = false; text = "Settings|Sound/";
                True(board.Has(AppNames.Player) && !board.Has(AppNames.Snake) && !board.Has(AppNames.Games) && AppNames.Stays(AppNames.Settings), "a release");
            }
            finally { DriveUpdates.AreIn = dev; }
        });
        test("a layout from the file that is empty, doubled or without the settings still has the settings once", () =>
        {
            foreach (string text in new[] { "", "|||", "a|a| a ", "Settings|Settings", "x" })
            {
                var board = new AppBoard(() => text, _ => { });
                Same(1, board.All.Count(a => a == AppNames.Settings)); Same(board.All.Count, board.All.Distinct().Count()); True(board.All.All(a => a.Length > 0), text);
            }
            string read = "a", now = "a"; var follows = new AppBoard(() => now, _ => { }); True(follows.Has(read), "a"); now = "b"; True(follows.Has("b") && !follows.Has("a"), "changed elsewhere");
            True(!AppNames.Of(Line("a|b", "c")).Contains('|'), "the sign between them is in no name");
        });
        test("the keys reach every app, stay on the page, and only leave it to the left of the first column", () =>
        {
            for (int count = 1; count < 30; count++)
            foreach (PdaAppSize size in Enum.GetValues<PdaAppSize>())
            {
                (int columns, int rows) = AppGrid.Of(size);
                var seen = new HashSet<int>(); int first = 0;
                for (int at = 0, n = 0; n <= count; n++) { seen.Add(at); at = AppGrid.Step(at, count, columns, 1, 0)!.Value; }
                Same(count, seen.Count);
                for (int at = 0; at < count; at++)
                {
                    Same(at % columns == 0, AppGrid.Step(at, count, columns, -1, 0) == null);
                    foreach (int d in new[] { -1, 1 }) { int to = AppGrid.Step(at, count, columns, 0, d)!.Value; True(to >= 0 && to < count && Math.Abs(to / columns - at / columns) <= 1, $"{at} {d} of {count}"); }
                    first = AppGrid.Reveal(first, at, count, columns, rows);
                    True(at / columns >= first && at / columns < first + rows, "in view");
                }
                // From the top to the last row with the key down alone.
                int row = 0; for (int i = 0; i < count; i++) row = AppGrid.Step(row, count, columns, 0, 1)!.Value;
                Same((count - 1) / columns, row / columns);
            }
        });
        test("automatic size: normal while all of them fit on the page, small from then on, and a chosen size stays", () =>
        {
            for (int count = 0; count < 40; count++)
            {
                PdaAppSize size = AppGrid.Fitting(PdaAppSize.Automatic, count);
                (int columns, int rows) = AppGrid.Of(size);
                True(size == PdaAppSize.Small ? count > 10 : size == PdaAppSize.Normal && count <= columns * rows, $"{count}: {size}");
                foreach (PdaAppSize own in new[] { PdaAppSize.Large, PdaAppSize.Normal, PdaAppSize.Small }) Same(own, AppGrid.Fitting(own, count));
            }
        });
        test("a key pressed shortly and one that is held are two things, each happens once", () =>
        {
            string Hold(float seconds, float frame = 1f / 60f)
            {
                var key = new HoldKey(); string did = "";
                for (int i = 0; i * frame < 2f; i++) { var does = key.Step(i == 0, i * frame < seconds, i * frame); if (does != HoldKey.Does.Nothing) did += does; }
                return did;
            }
            Same("Short", Hold(0.05f)); Same("Short", Hold(0.4f)); Same("Held", Hold(0.6f)); Same("Held", Hold(1.9f)); Same("Short", Hold(0.05f, 0.1f));
            var left = new HoldKey(); left.Step(true, true, 0f); Same(HoldKey.Does.Nothing, left.Step(false, false, 1f)); // the page was left meanwhile
        });
        test("in the settings the picked line stays in its section", () =>
        {
            var c = new OptionCursor([Line("A", "1"), Line("A", "2"), Line("B", "3"), Line("g", "4").In("C"), Line("h", "5").In("C"), Line("D", "6")]) { KeepsSection = true };
            c.Move(1); True(!c.Move(1), "over the end"); Same("2", c.Selected.Name); True(!c.Jump(1), "jumped out"); c.Open("C"); True(c.Jump(1), "to the next group"); Same("5", c.Selected.Name); True(!c.Move(1) && !c.Jump(1), "out of C"); c.Jump(-1); Same("4", c.Selected.Name); True(!c.Jump(-1) && !c.Move(-1), "back out");
        });
    }
}
