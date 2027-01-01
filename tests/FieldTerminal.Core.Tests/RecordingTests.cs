using FieldTerminal.Core;

/// <summary>The recordings on USB drives, and where the player is in one.</summary>
internal static class RecordingTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    private static readonly Recording Day = Recordings.All[0];
    private static RecordingPlayer Ready()
    {
        var player = new RecordingPlayer();
        player.Put(Day, "a", 20f, [SpokenLine.Read(8f, 12f, "two"), SpokenLine.Read(3f, 7.5f, "<b>One:</b> first"), SpokenLine.Read(12.5f, 19f, "three")]);
        return player;
    }

    public static void Run(Action<string, Action> test)
    {
        test("recordings are drives of their own, are no updates, and a release has them without the updates", () =>
        {
            bool dev = DriveUpdates.AreIn;
            try
            {
                DriveUpdates.AreIn = true;
                var all = DriveUpdates.All.Concat(Recordings.All).ToList();
                Same(all.Count, all.Select(u => u.Template).Distinct().Count()); Same(all.Count, all.Select(u => u.Id).Distinct().Count());
                foreach (Recording r in Recordings.All) { True(DriveUpdates.Of(r.Template) == r && r.Tape.Length == 24 && r.Clip.Length > 0 && r.Id.IndexOfAny([';', '=', '+']) < 0, r.Name); True(!DriveUpdates.All.Contains(r), "an update"); }
                var kept = new InstalledUpdates(""); Same(0, Recordings.On("a", kept).Count); kept.Add("a", Day);
                kept = new InstalledUpdates(kept.Text); Same(Day, Recordings.On("a", kept).Single()); Same(0, Recordings.On("b", kept).Count);
                DriveUpdates.AreIn = false; True(DriveUpdates.Of(Day.Template) == Day && Recordings.On("a", kept).Count == 1 && DriveUpdates.All.All(u => DriveUpdates.Of(u.Template) == null) && DriveUpdates.Any, "a release");
                Same("Settings,Player,Mouse//Mouse on the PDA", string.Join(",", AppNames.Fixed));
                DriveUpdates.HasRecordings = false; True(DriveUpdates.Of(Day.Template) == null && Recordings.On("a", kept).Count == 0 && !DriveUpdates.Any && !AppNames.Stays(AppNames.Player), "none at all");
            }
            finally { (DriveUpdates.AreIn, DriveUpdates.HasRecordings) = (dev, true); }
        });
        test("from one recording to the next and around again, and none when there is only that one", () =>
        {
            Recording a = Recordings.All[0], b = Recordings.All[1];
            Same(b, Recordings.After([a, b], a)); Same(a, Recordings.After([a, b], b)); Same(null, Recordings.After([a], a)); Same(null, Recordings.After([], a)); Same(a, Recordings.After([a, b], null)); Same(a, Recordings.After([a], b));
            True(b.ForQuest && !a.ForQuest && Recordings.All.Select(r => r.Tape).Distinct().Count() == Recordings.All.Count, "the tapes");
        });
        test("all cassettes make room for a drive, each on its own map and nowhere else, and two are made in the hideout", () =>
        {
            Same("day35 bears usecs", string.Join(" ", Recordings.All.Where(r => Recordings.InPlaceOf(r.Tape, "sandbox_start") == r).Select(r => r.Id)));
            foreach (string labs in new[] { "laboratory", "laboratory_dark", "Laboratory" }) Same("ap1 ap2", string.Join(" ", Recordings.All.Where(r => Recordings.InPlaceOf(r.Tape, labs) == r).Select(r => r.Id)));
            foreach (string where in new[] { "Interchange=gnezdo voevoda cultists", "TarkovStreets=victim1 post1 post2 post3", "Lighthouse=victim2", "Labyrinth=scientist", "Shoreline=evidence", "Icebreaker=boreas" }) { string[] at = where.Split('='); Same(at[1], string.Join(" ", Recordings.All.Where(r => Recordings.InPlaceOf(r.Tape, at[0]) == r).Select(r => r.Id))); True(Recordings.AreIn(at[0]) && Recordings.AreIn(at[0]) && !Recordings.AreIn("bigmap"), at[0]); }
            Same(18, Recordings.All.Count); Same("moreman1 moreman2", string.Join(" ", Recordings.All.Where(r => r.Maps.Length == 0).Select(r => r.Id)));
            True(Recordings.All.All(r => r.Maps.Length > 0 || Recordings.InPlaceOf(r.Tape, "") == null && Recordings.InPlaceOf(r.Tape, "Interchange") == null), "a map without a name");
            True(Recordings.AreIn("sandbox_start") && Recordings.AreIn("laboratory_dark") && !Recordings.AreIn("laboratory_event") && !Recordings.AreIn("Sandbox") && !Recordings.AreIn("") && !Recordings.AreIn(null), "maps");
            True(Recordings.All.All(r => Recordings.InPlaceOf(r.Tape, "bigmap") == null && Recordings.InPlaceOf(r.Tape, null) == null && Recordings.InPlaceOf(r.Tape, "") == null) && Recordings.InPlaceOf("x", "Sandbox_start") == null && Recordings.InPlaceOf(null, "Sandbox_start") == null, "elsewhere");
            True(Recordings.ForTests.Count == Recordings.All.Count && Recordings.ForTests[0].ForQuest, "the key");
        });
        test("a folder lies where it is flat: it stays when it can, moves off an edge and out of a wall", () =>
        {
            const float half = 0.15f, deep = 0.11f;
            Same(new FlatPlace(0f, 0f, 0f, 9), FlatPlace.Find(half, deep, (_, _) => 0.003f));
            FlatPlace edge = FlatPlace.Find(half, deep, (x, _) => x < 0.10f ? 0f : null); True(edge.On == 9 && edge.X < 0f && edge.X >= -0.08f, $"edge {edge}");
            FlatPlace wall = FlatPlace.Find(half, deep, (_, z) => z > 0.05f ? 0.2f : 0f); True(wall.On == 9 && wall.Z < 0f, $"wall {wall}");
            FlatPlace turned = FlatPlace.Find(half, deep, (x, z) => MathF.Abs(x) < 0.12f && MathF.Abs(z) < 0.16f ? 0f : null); True(turned.On == 9 && turned.Turn == 90f, $"narrow {turned}");
            FlatPlace small = FlatPlace.Find(half, deep, (x, z) => x * x + z * z < 0.0025f ? 0f : null); True(small.On is > 0 and < 6 && !small.IsGood && edge.IsGood && wall.IsGood && turned.IsGood, $"too small {small}");
            FlatPlace box = FlatPlace.Find(half, deep, (x, z) => MathF.Abs(x) < 0.09f && MathF.Abs(z) < 0.09f ? 0f : 0.2f); True(!box.IsGood && box.In > 0, $"in a narrow box {box}");
            FlatPlace none = FlatPlace.Find(half, deep, (_, _) => null); True(none.On == 0 && !none.IsGood, $"in the air {none}");
        });
        test("what was heard in the tutorial goes onto the PDA that stays, once, and with what is on it already", () =>
        {
            bool dev = DriveUpdates.AreIn;
            try
            {
                DriveUpdates.AreIn = true;
                Recording other = Recordings.All[1];
                string from = Recordings.Tutorial("p1");
                var kept = new InstalledUpdates(""); True(!kept.Move(from, "a"), "from nothing");
                kept.Add(from, Day); kept.Add("a", other); kept = new InstalledUpdates(kept.Text);
                True(kept.Move(from, "a") && kept.Has("a", Day) && kept.Has("a", other) && !kept.Has(from, Day), kept.Text); True(!kept.Move(from, "a"), "twice"); True(!kept.Move("a", "a") && kept.Has("a", Day), "onto itself");
                kept.Add(from, Day); True(kept.Move(from, "a") && kept.Text.Split(';').Single(t => t.StartsWith("a=")).Split('+').Length == 2, "the same again"); kept.Add(from, Day); True(kept.Move(from, "b") && kept.Has("b", Day), "onto one with nothing");
            }
            finally { DriveUpdates.AreIn = dev; }
        });
        test("the speaker is read out of the game's text, and no sign of its format is left", () =>
        {
            SpokenLine line = SpokenLine.Read(1f, 2f, "<b>USEC Operative:</b> Commander!  How <i>much</i> longer?"); Same("USEC Operative", line.Speaker); Same("Commander! How much longer?", line.Text);
            line = SpokenLine.Read(5f, 2f, "Only words: here"); Same("", line.Speaker); Same("Only words: here", line.Text); Same(5f, line.End);
            line = SpokenLine.Read(0f, 0f, null); Same("", line.Text + line.Speaker); Same("x", SpokenLine.Read(0f, 1f, "<b>A</b>: x").Text);
        });
        test("the player plays, stops where it is, ends, and begins anew after its end", () =>
        {
            var none = new RecordingPlayer(); True(!none.Play() && !none.Pause() && !none.Step(1) && !none.Step(-1) && none.At == -1 && none.Part == 0f, "nothing in it");
            RecordingPlayer p = Ready(); True(!p.IsPlaying && p.Time == 0f, "it does not start by itself"); True(p.Play() && !p.Play(), "once");
            True(!p.Heard(4f) && p.At == 0 && p.Part == 0.2f, "in the first line"); True(p.Pause() && !p.Pause() && !p.Heard(9f) && p.Time == 4f, "it stays there"); p.Play(); True(p.Time == 4f, "goes on");
            True(p.Heard(20f) && !p.IsPlaying && p.Time == 20f, "over"); True(p.Play() && p.Time == 0f, "anew"); p.Clear(); True(p.What == null && !p.IsPlaying && p.Lines.Count == 0, "taken out");
        });
        test("the keys go from line to line, back to the beginning of a long one, and stay inside", () =>
        {
            RecordingPlayer p = Ready(); Same("first,two,three", string.Join(",", p.Lines.Select(l => l.Text))); True(p.At == -1 && !p.Step(-1), "before the first");
            True(p.Step(1) && p.Time == 3f && p.Step(1) && p.Time == 8f, "forward"); True(p.Step(-1) && p.Time == 3f, "at once: the one before"); p.To(11f); True(p.Step(-1) && p.Time == 8f, "later: its beginning");
            p.To(3f); True(p.Step(-1) && p.Time == 0f, "to the start"); p.To(15f); True(!p.Step(1) && p.Time == 15f, "nothing behind the last"); p.To(99f); Same(20f, p.Time); p.To(-1f); Same(0f, p.Time);
            Same("0:00 0:09 2:02 0:00", string.Join(" ", new[] { 0f, 9.99f, 122f, -4f }.Select(RecordingPlayer.Clock)));
        });
    }
}
