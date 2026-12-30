using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;

/// <summary>The updates from USB drives.</summary>
static class UpdateTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static readonly DriveUpdate One = DriveUpdates.All[0], Two = DriveUpdates.All[1];

    private static UpdateFlow Until(UpdateFlow f, UpdateStage stage, float most = 30f)
    {
        for (float t = 0f; t < most && f.Stage != stage; t += 0.02f) f.Step(0.02f, true);
        True(f.Stage == stage, $"{f.Stage}, not {stage}");
        return f;
    }
    private static UpdateFlow Asked() { var f = new UpdateFlow(); f.Plugged(One, false); return f; }
    private static UpdateFlow Loads() { UpdateFlow f = Asked(); True(f.Press() && f.Stage == UpdateStage.Loads, "loads"); return f; }

    public static void Run(Action<string, Action> test)
    {
        test("a release knows no USB drives, and keeps what a dev build has noted down", () =>
        {
            bool dev = DriveUpdates.AreIn;
            try
            {
                DriveUpdate one = DriveUpdates.All[0]; DriveUpdates.AreIn = true; var saved = new InstalledUpdates($"pda={one.Id}"); string text = saved.Text;
                if (DriveUpdates.Of(one.Template) != one || !saved.Has("pda", one) || saved.Version("pda") != "System 1.1") throw new Exception("a dev build has none");
                DriveUpdates.AreIn = false;
                if (DriveUpdates.Of(one.Template) != null || saved.Has("pda", one) || saved.Count("pda") != 0 || saved.Version("pda") != "") throw new Exception("a release has them");
                if (saved.Text != text) throw new Exception("forgotten");
            }
            finally { DriveUpdates.AreIn = dev; }
        });
        test("an update asks, loads, restarts once and is there", () =>
        {
            UpdateFlow f = Asked();
            for (int i = 0; i < 3000; i++) f.Step(0.02f, true);
            True(f.Stage == UpdateStage.Ask, "it waits for the answer"); f.Press();
            float before = -1f; int restarts = 0, shown = 9;
            for (int i = 0; i < 1000 && f.Stage != UpdateStage.Done; i++)
            {
                if (f.Step(0.02f, true)) { restarts++; True(!f.Shows && f.Part == 1f, "nothing on the page while it restarts"); }
                True(f.Part >= before, "never back"); before = f.Part;
                if (f.Stage == UpdateStage.Restarts) { True(f.Left <= shown && f.Left >= 1, "counts down"); shown = f.Left; }
            }
            True(restarts == 1 && f.Stage == UpdateStage.Done && f.Shows && shown == 1, $"{restarts} restarts, {f.Stage}, {shown}");
            Until(f, UpdateStage.None); True(f.What == null, "nothing left");
        });
        test("the download never stops, never goes back, and reaches both ends", () =>
        {
            True(UpdateFlow.Loaded(0f) == 0f && UpdateFlow.Loaded(1f) == 1f, "the ends");
            for (float t = 0.002f; t < 1f; t += 0.002f) True(UpdateFlow.Loaded(t) - UpdateFlow.Loaded(t - 0.002f) > 0.0001f, $"stands at {t}");
        });
        test("an update waits while nobody sees the screen", () =>
        {
            UpdateFlow f = Loads(); f.Step(3f, true); float at = f.Part; f.Step(2f, false, true); True(f.Part > at, "lowered it goes on"); at = f.Part;
            for (int i = 0; i < 100; i++) f.Step(1f, false);
            True(f.Part == at && f.Stage == UpdateStage.Loads, "stays where it was");
        });
        test("pulled out too early nothing is installed, and later it does not matter", () =>
        {
            UpdateFlow f = Loads(); f.Step(5f, true); f.Unplugged(); True(f.Stage == UpdateStage.Stopped, "stopped"); True(f.Press() && f.Stage == UpdateStage.None, "OK closes it");
            f = Asked(); f.Unplugged(); True(f.Stage == UpdateStage.None, "asked only");
            f = Until(Loads(), UpdateStage.Restarts); f.Unplugged(); bool restarts = false;
            for (int i = 0; i < 300; i++) restarts |= f.Step(0.02f, true);
            True(restarts, "goes on without it");
        });
        test("without power an update begins anew, but not one that is installed", () =>
        {
            UpdateFlow f = Loads(); f.Step(5f, true); f.LostPower(); True(f.Stage == UpdateStage.Ask && f.Part == 0f, "asks again");
            f = Until(Loads(), UpdateStage.Restarts); f.Unplugged(); f.LostPower(); True(f.Stage == UpdateStage.Stopped, "the stick is out");
            f = Until(Loads(), UpdateStage.Restarts); while (!f.Step(0.02f, true)) { } f.LostPower(); f.Step(0.02f, true); True(f.Stage == UpdateStage.Done, "installed is installed");
        });
        test("without the drive nothing is installed, but what is there stays", () =>
        {
            UpdateFlow f = Asked(); f.Lost(); True(f.Stage == UpdateStage.None, "asked only");
            f = Loads(); f.Step(5f, true); True(f.NeedsDrive, "needs it"); f.Lost(); True(f.Stage == UpdateStage.Stopped && !f.NeedsDrive, "stopped");
            f = Until(Loads(), UpdateStage.Restarts); True(f.NeedsDrive, "still needs it"); f.Lost(); True(f.Stage == UpdateStage.Stopped, "stopped in the countdown");
            f = Until(Loads(), UpdateStage.Restarts); while (!f.Step(0.02f, true)) { } True(!f.NeedsDrive, "used up"); f.Lost(); f.Step(0.02f, true); True(f.Stage == UpdateStage.Done, "installed is installed");
        });
        test("Later leaves the PDA as it is, and one that is there is not installed twice", () =>
        {
            UpdateFlow f = Asked(); f.Yes = false; f.Press(); True(f.Stage == UpdateStage.None, "later");
            f.Plugged(One, true); True(f.Stage == UpdateStage.Known && f.Yes, "known"); f.Press(); True(f.Stage == UpdateStage.None, "closed");
        });
        test("the icon has one bar for each installed update, however many there will be, and they never get longer than their room", () =>
        {
            True(UpdateMarks.Lay(0).Count == 0 && UpdateMarks.Lay(-1).Count == 0, "no bars");
            for (int n = 1; n <= 12; n++)
            {
                var bars = UpdateMarks.Lay(n); True(bars.Count == n, "as many");
                True(bars[0].X == 0f && bars[^1].X + bars[^1].Width <= UpdateMarks.Room + 0.01f && bars.All(b => b.Width >= 1f), $"{n} bars");
                for (int i = 1; i < n; i++) True(bars[i].X >= bars[i - 1].X + bars[i - 1].Width + 0.99f, $"{n}: bar {i} touches the one before");
            }
            True(UpdateMarks.Lay(3)[2].Width == UpdateMarks.Width, "three have their full width");
        });
        test("updates belong to one PDA and are read again as they were written", () =>
        {
            var all = new InstalledUpdates(null); True(all.Text == "" && all.Version("a") == "", "as it came");
            all.Add("a", One); all.Add("a", One); all.Add("b", Two); all.Add("a", Two);
            var read = new InstalledUpdates(all.Text);
            True(read.Text == all.Text && read.Has("a", One) && read.Has("a", Two) && read.Has("b", Two) && !read.Has("b", One) && !read.Has("c", One), read.Text);
            True(read.Version("a") == "System 1.2" && read.Version("b") == "System 1.1", "the version");
            foreach (string odd in new[] { ";;=", "a", "a=", "=one", "a=b=c", " ; a = one + ;" }) _ = new InstalledUpdates(odd).Text;
            True(new InstalledUpdates(" a = one + ;x").Has("a", One), "spaces do not matter");
        });
        test("updates of lost PDAs are forgotten, the latest are kept", () =>
        {
            var all = new InstalledUpdates("");
            for (int i = 0; i < 100; i++) { all.Add("own", i == 0 ? One : Two); all.Add($"p{i}", One); if (i == 1) True(all.Has("own", One) && all.Has("own", Two), "both"); }
            True(all.Text.Split(';').Length == InstalledUpdates.Most && all.Has("p99", One) && !all.Has("p0", One), "the oldest go");
        });
        test("a recording is loaded at once and without a restart, and needs the drive until then", () =>
        {
            Recording said = Recordings.All[0];
            var flow = new UpdateFlow(); flow.Plugged(said, false); True(flow.Stage == UpdateStage.Loads && flow.Shows && flow.NeedsDrive && !flow.Press(), "loads by itself");
            int done = 0; float took = 0f, before = 0f; while (flow.Stage == UpdateStage.Loads && took < 20f) { True(flow.Part >= before && flow.What == said, "goes back"); before = flow.Part; if (flow.Step(0.05f, false, true)) done++; took += 0.05f; }
            True(done == 1 && flow.Stage == UpdateStage.None && !flow.Shows && MathF.Abs(took - UpdateFlow.LoadingAudio) < 0.11f && before > 0.95f, $"{done} {flow.Stage} {took} {before}"); True(!flow.Step(1f, true, true), "once more");
            flow.Plugged(said, false); flow.Step(1f, false, false); True(flow.Part == 0f, "in the pocket"); flow.Step(1f, true, true); flow.Unplugged(); True(flow.Stage == UpdateStage.Stopped && flow.What == said && !flow.NeedsDrive, "pulled out"); True(flow.Press() && flow.Stage == UpdateStage.None, "read");
            flow.Plugged(said, false); flow.LostPower(); True(flow.Stage == UpdateStage.None, "no power"); flow.Plugged(said, false); flow.Lost(); True(flow.Stage == UpdateStage.Stopped, "dropped");
        });
        test("the drive with something new goes in first", () =>
        {
            True(DriveUpdates.Choose([], _ => false) == -1, "none"); True(DriveUpdates.Choose([One, Two], u => u == One) == 1, "the new one");
            True(DriveUpdates.Choose([Two, One], _ => true) == 0, "any"); True(DriveUpdates.Choose([Two, One], _ => false) == 0, "the first");
        });
        test("every drive has its own item, and both kinds are there", () =>
        {
            True(DriveUpdates.All.Select(u => u.Template).Distinct().Count() == DriveUpdates.All.Count && DriveUpdates.All.All(u => u.Template.Length == 24), "the items");
            foreach (UsbDrive drive in Enum.GetValues(typeof(UsbDrive))) True(DriveUpdates.All.Count(u => u.Drive == drive) == 1, drive.ToString());
            True(DriveUpdates.Of(null) == null && DriveUpdates.Of("x") == null && DriveUpdates.All.All(u => u.Id.IndexOfAny([';', '=', '+']) < 0), "others are not");
        });
    }
}
