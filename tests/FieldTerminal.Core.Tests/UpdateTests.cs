using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;

/// <summary>The updates from USB drives.</summary>
static class UpdateTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static readonly DriveUpdate One = DriveUpdates.Thermal, Two = DriveUpdates.Snake;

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
                if (DriveUpdates.Of(one.Template) != one || !saved.Has("pda", one) ) throw new Exception("a dev build has none");
                DriveUpdates.AreIn = false;
                if (DriveUpdates.Of(one.Template) != null || saved.Has("pda", one)) throw new Exception("a release has them");
                if (saved.Text != text) throw new Exception("forgotten");
            }
            finally { DriveUpdates.AreIn = dev; }
        });
        test("firmware asks, loads, restarts once and is there", () =>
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
        test("a game asks, loads and is there, without a restart, and the drive has nothing to do from then on", () =>
        {
            True(DriveUpdates.All.Where(u => u.IsFirmware).SequenceEqual([DriveUpdates.Thermal]), "only the camera has firmware");
            foreach (DriveUpdate game in DriveUpdates.All.Where(u => !u.IsFirmware))
            {
                var f = new UpdateFlow(); f.Plugged(game, false); True(!f.IsThrough && !f.LetsGo, "asks"); f.Press(); int installed = 0;
                for (int i = 0; i < 1000 && f.Stage != UpdateStage.Done; i++) { True(f.Stage == UpdateStage.Loads && f.NeedsDrive && !f.IsThrough && !f.LetsGo, $"{f.Stage}"); if (f.Step(0.02f, true)) installed++; }
                True(installed == 1 && f.What == game && f.Shows && f.IsThrough && f.LetsGo, $"{installed} {f.Stage}");
                f.LostPower(); f.Unplugged(); True(f.Stage == UpdateStage.Done, "stays"); True(!f.Step(1f, true) && f.Press() && f.Stage == UpdateStage.None && f.IsThrough && f.LetsGo, "closed");
            }
            UpdateFlow known = new(); known.Plugged(Two, true); True(known.IsThrough && !known.LetsGo, "one it has: the light is out, and it stays until that was read"); known.Press(); True(known.LetsGo, "read");
            UpdateFlow firm = Until(Loads(), UpdateStage.Restarts); True(!firm.IsThrough && !firm.LetsGo, "firmware needs it until the restart"); while (!firm.Step(0.02f, true)) { } True(firm.IsThrough && !firm.LetsGo, "during the restart"); firm.Step(0.02f, true); True(firm.LetsGo, "after it");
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
        test("a used up drive is known again by its item, and the oldest are forgotten", () =>
        {
            var spent = new SpentDrives(null); True(spent.Text == "" && !spent.Has("a") && !spent.Has(""), "empty");
            spent.Add("a"); spent.Add("a"); spent.Add(""); spent.Add("b"); True(spent.Text == "a b", spent.Text);
            var again = new SpentDrives(" " + spent.Text + "  a "); True(again.Text == "a b" && again.Has("b") && !again.Has("c"), "read again");
            for (int i = 0; i < SpentDrives.Most; i++) again.Add("n" + i); True(!again.Has("a") && !again.Has("b") && again.Has("n0"), "forgotten");
        });
        test("updates belong to one PDA and are read again as they were written", () =>
        {
            var all = new InstalledUpdates(null); True(all.Text == "" && all.About("a") == "Nothing yet. Missing: Snake, Falling Blocks, Thermal camera", all.About("a"));
            all.Add("a", One); all.Add("a", One); all.Add("b", Two); all.Add("a", Two);
            var read = new InstalledUpdates(all.Text);
            True(read.Text == all.Text && read.Has("a", One) && read.Has("a", Two) && read.Has("b", Two) && !read.Has("b", One) && !read.Has("c", One), read.Text);
            True(read.About("a") == "Snake, Thermal camera. Missing: Falling Blocks" && read.About("b") == "Snake. Missing: Falling Blocks, Thermal camera", read.About("a"));
            read = new InstalledUpdates("a=one+snake+two;b=one"); True(read.About("a") == "Snake. Missing: Falling Blocks, Thermal camera" && read.About("b").StartsWith("Nothing yet"), "the two that are gone are not told"); True(new InstalledUpdates("a=snake+blocks+thermal").About("a") == "Snake, Falling Blocks, Thermal camera", "all");
            foreach (string odd in new[] { ";;=", "a", "a=", "=thermal", "a=b=c", " ; a = thermal + ;" }) _ = new InstalledUpdates(odd).Text;
            True(new InstalledUpdates(" a = thermal + ;x").Has("a", One), "spaces do not matter");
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
        test("every drive has its own item, and none has the item of one that is gone", () =>
        {
            True(DriveUpdates.All.Select(u => u.Template).Distinct().Count() == DriveUpdates.All.Count && DriveUpdates.All.All(u => u.Template.Length == 24), "the items"); True(DriveUpdates.Of("6b2fa3d45e81c07b92f4d021") == null && DriveUpdates.Of("6b2fa3d45e81c07b92f4d031") == null, "the empty ones");
            True(DriveUpdates.All.Select(u => u.Drive).SequenceEqual([UsbDrive.Snake, UsbDrive.Blocks, UsbDrive.Thermal]), "the kinds");
            True(DriveUpdates.Of(null) == null && DriveUpdates.Of("x") == null && DriveUpdates.All.All(u => u.Id.IndexOfAny([';', '=', '+']) < 0), "others are not");
        });
    }
}
