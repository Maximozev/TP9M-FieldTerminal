using System.Text;
using FieldTerminal.Core;
using FieldTerminal.Core.Satellite;

/// <summary>Reading what Satellite's server says, its pictures, and what of it is drawn where.</summary>
internal static class SatelliteTests
{
    // 32 x 16: the left half red (200, 40, 40), the right half blue (30, 60, 190). Made for this test.
    private const string RedAndBlue = "UklGRlwAAABXRUJQVlA4IFAAAADQBACdASogABAAPjEUiEKiISEYBAAgAwS0AE6ZQjgbwD8AP2A/wHIBdgP2AATw4AD+9FEf/l2W6C5//m/4bWoif+sYfJPzCdrWTZk6vxwAAA==";
    private const string Maps = """
        {"print":"p","maps":[
        {"loc":"Woods","v":"1","min":[-100,-200],"tile":64,"px":768,"cols":4,"rows":3,"small":1},
        {"loc":"Woods@snow","v":"2","min":[-100,-200],"tile":64,"px":768,"cols":4,"rows":3},
        {"loc":"factory4_day","v":"3","min":[0,0],"tile":64,"px":768,"cols":2,"rows":2}],
        "addons":[{"loc":"Labyrinth","name":"More maps"}]}
        """;

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    private static void Near(float expected, float actual, float by, string what) { if (Math.Abs(expected - actual) > by) throw new Exception($"{what}: expected {expected}, got {actual}"); }
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static SatelliteReport Report(string text) => SatelliteReport.Read(new JsonText().On(Bytes("{\"sid\":\"s\",\"d\":" + text + "}"))) ?? throw new Exception("no report");
    private static SatelliteReport Raid(float east, string more = "", string loc = "Woods") => Report($"{{\"t\":\"full\",\"seq\":1,\"raid\":true,\"loc\":\"{loc}\",\"sea\":\"Summer\",\"rid\":\"r\",\"me\":[{east},20,3,90,0],\"markers\":[{more}]}}");

    private static SatelliteView View()
    {
        var view = new SatelliteView();
        view.Resize(400f, 200f);
        view.Open(-500f, -500f, 500f, 500f);
        return view;
    }

    public static void Run(Action<string, Action> test)
    {
        test("Satellite: the map of the season is taken, or else the plain one, and a missing add-on is named", () =>
        {
            SatelliteMapInfo? Of(string loc, string season, out string? addon) => SatelliteMapInfo.Read(new JsonText(), Bytes(Maps), loc, season, out addon);
            Same("2", Of("Woods", "Winter", out _)?.Version);
            Same("1", Of("Woods", "Summer", out _)?.Version);
            Same("3", Of("factory4_night", "Winter", out _)?.Version);
            True(Of("Shoreline", "Summer", out string? none) == null && none == null, "a place nobody has a picture of");
            True(Of("Labyrinth", "Summer", out string? addon) == null, "only the add-on has it");
            Same("More maps", addon);
            SatelliteMapInfo woods = Of("woods", "Summer", out _)!;
            Same((156f, -8f), (woods.East, woods.North));
        });

        test("Satellite: a map of nonsense sizes and broken text are refused, and do not hang", () =>
        {
            foreach (string bad in new[] { Maps.Replace("\"cols\":4", "\"cols\":4000000"), Maps.Substring(0, 150), "{\"maps\":[{\"loc\":\"Woods\"", "", "nothing" })
            {
                try { if (SatelliteMapInfo.Read(new JsonText(), Bytes(bad), "Woods", "Summer", out _) is { } map) True(map.Columns <= 200, "too large"); }
                catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { /* The one who asked says so. */ }
            }
        });

        test("Satellite: its pictures are opened in the right colours, and broken ones do no harm", () =>
        {
            byte[] file = Convert.FromBase64String(RedAndBlue);
            var reader = new PhotoReader();
            Photo photo = reader.Read(file, file.Length) ?? throw new Exception("not opened");
            Same((32, 16), (photo.Width, photo.Height));
            var pixels = new uint[32 * 16];
            new PhotoInk(PhotoInk.Ramp(null, 1f), null).Draw(photo, pixels, 32, 0, 0, 1);
            (int R, int G, int B) At(int x, int y) { uint c = pixels[y * 32 + x]; return ((int)(c & 255), (int)(c >> 8 & 255), (int)(c >> 16 & 255)); }
            (int R, int G, int B) red = At(4, 8), blue = At(28, 8);
            if (red.R < red.B) (red, blue) = ((red.B, red.G, red.R), (blue.B, blue.G, blue.R)); // whichever order the packing wants
            True(red.R > 150 && red.B < 90 && blue.B > 130 && blue.R < 90, $"red {red}, blue {blue}");

            var random = new Random(3);
            for (int i = 0; i < 4000; i++)
            {
                var broken = (byte[])file.Clone();
                for (int k = random.Next(1, 6); k > 0; k--) broken[random.Next(broken.Length)] = (byte)random.Next(256);
                int length = random.Next(3) == 0 ? random.Next(broken.Length) : broken.Length;
                try { reader.Read(broken, length); }
                catch (Exception e) when (e is not OutOfMemoryException) { /* Told, and that tile stays empty. */ }
            }
        });

        test("Satellite: a picture that names a wrong length is still opened", () =>
        {
            byte[] file = Convert.FromBase64String(RedAndBlue);
            int at = Array.IndexOf(file, (byte)'8', 14) - 2; // the part with the picture, after the one that only tells its size
            while (file[at + 3] != ' ') at++;
            (file[at + 4], file[at + 5], file[at + 6], file[at + 7]) = (0xF0, 0xFF, 0xFF, 0x7F);
            True(new PhotoReader().Read(file, file.Length) is { Width: 32 }, "opened");
        });

        test("Satellite: after a raid that ended in a building the next map has the zoom from outside", () =>
        {
            SatelliteView view = View();
            view.ZoomTo(0.3f);
            float before = view.Wanted;
            view.Enter(true, true);
            True(view.Wanted > before * 1.1f, "closer indoors");
            view.Open(-500f, -500f, 500f, 500f);
            Near(before, view.Wanted, 0.0001f, "as before");
        });

        test("Satellite: a report puts people on the map, and they glide to the next place", () =>
        {
            var scene = new SatelliteScene();
            True(scene.Take(Raid(10f, "{\"id\":7,\"c\":\"Enemy Player\",\"t\":\"Vasya\",\"p\":[50,60,2],\"r\":10,\"dyn\":1,\"hp\":[220,440]},{\"id\":8,\"c\":\"Extract\",\"t\":\"Gate\",\"p\":[1,2,3],\"st\":1}")), "another raid");
            Same(SatelliteKind.Pmc, scene.Marks[7].Kind);
            Near(0.5f, scene.Marks[7].Health, 0.001f, "health");
            Same(ExitState.Needs, scene.Marks[8].State);
            Same(10f, scene.Me!.Value.East);
            True(!scene.Take(Report("{\"t\":\"fast\",\"seq\":2,\"me\":[12,20,3,90,0],\"m\":[[7,54,60,2,20]]}")), "the same raid");
            scene.Step(0.05f);
            True(scene.Marks[7].East is > 50f and < 54f && scene.Me!.Value.East is > 10f and < 12f, "on the way");
            for (int i = 0; i < 40; i++) scene.Step(0.05f);
            Near(54f, scene.Marks[7].East, 0.01f, "there");
            True(scene.Take(Raid(10f, "", "Shoreline")) && scene.Marks.Count == 0, "nothing of the raid before is left");
            True(scene.Take(Report("{\"t\":\"full\",\"seq\":3,\"raid\":false}")) && !scene.InRaid && scene.Me == null, "the raid is over");
        });

        test("Satellite: a transit says where it goes, and nothing else does", () =>
        {
            SatelliteReport r = Raid(10f, string.Join(",", new[] { ("Transit", "TRANSIT03", "laboratory"), ("Transit", "", "bigmap"), ("Transit", "TRANSIT01", ""), ("Transit", "TRANSIT02", "gone"), ("Extract", "Gate", "bigmap") }
                .Select((m, i) => $"{{\"id\":{i + 1},\"c\":\"{m.Item1}\",\"t\":\"{m.Item2}\",\"p\":[1,2,3],\"st\":2,\"to\":\"{m.Item3}\"}}")));
            r.SayWhereTo(to => to switch { "laboratory" => "The Lab", "bigmap" => "Customs", _ => "" });
            Same("TRANSIT03: The Lab|Customs|TRANSIT01|TRANSIT02|Gate", string.Join("|", r.Marks.Select(m => m.Name)));
            Same(28, "TRANSIT02: Streets of Tarkov".Length); // the longest one still fits, see Cut
        });

        test("Satellite: zooming keeps the place under the pointer, and following goes back to the player", () =>
        {
            SatelliteView view = View();
            var me = new Standing(30f, 40f, 0f, 0f, false);
            view.Step(0.1f, me, 0f);
            Near(30f, view.East, 0.01f, "starts at the player");
            view.Pan(-60f, 10f);
            True(view.IsMoved, "moved by hand");
            (float e, float n) = view.Under(100f, 50f);
            view.Zoom(3f, 100f, 50f);
            for (int i = 0; i < 100; i++) view.Step(0.02f, me, 0f);
            (float e2, float n2) = view.Under(100f, 50f);
            Near(e, e2, 0.6f, "east under the pointer");
            Near(n, n2, 0.6f, "north under the pointer");
            view.ZoomTo(0f);
            Near(0f, view.Level, 0.001f, "all the way out");
            view.ZoomTo(1f);
            Near(1f, view.Level, 0.001f, "all the way in");
            view.Follow();
            for (int i = 0; i < 200; i++) view.Step(0.02f, me, 90f);
            Near(30f, view.East, 0.05f, "back at the player");
            (float x, float y) = view.At(40f, 40f);
            True(y > 1f && Math.Abs(x) < 0.5f, "facing east, east is up");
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

        test("Satellite: at first only what helps to find the way is shown, and everything can be", () =>
        {
            foreach (SatelliteKind kind in new[] { SatelliteKind.Me, SatelliteKind.Friend, SatelliteKind.Extract, SatelliteKind.Transit, SatelliteKind.QuestPlace, SatelliteKind.Airdrop }) True(SatelliteChoice.Has(SatellitePreset.Navigation, kind), kind.ToString());
            foreach (SatelliteKind kind in new[] { SatelliteKind.Pmc, SatelliteKind.Scav, SatelliteKind.Boss, SatelliteKind.Loot, SatelliteKind.Container, SatelliteKind.Corpse, SatelliteKind.Shot }) True(!SatelliteChoice.Has(SatellitePreset.Navigation, kind), kind.ToString());
            foreach (SatelliteKind kind in Enum.GetValues<SatelliteKind>()) True(SatelliteChoice.Has(SatellitePreset.Everything, kind), kind.ToString());
        });

        test("Satellite: signs and names get smaller zoomed out, all of them, and stay as they are when that is switched off", () =>
        {
            (float Sign, float Letters) At(float zoom, bool shrinks)
            {
                var scene = new SatelliteScene();
                SatelliteView view = View();
                view.ZoomTo(zoom);
                string place = (10f + 60f / view.Wanted).ToString(System.Globalization.CultureInfo.InvariantCulture);
                scene.Take(Raid(10f, "{\"id\":10,\"c\":\"Friendly Player\",\"t\":\"pal\",\"p\":[" + place + ",20,3],\"r\":0,\"dyn\":1}"));
                for (int i = 0; i < 100; i++) view.Step(0.1f, scene.Me, 0f);
                Near(zoom, view.LevelNow, 0.01f, "zoom");
                var choice = new SatelliteChoice { Shrinks = shrinks };
                choice[SatelliteKind.Friend] = choice[SatelliteKind.Me] = choice[MapExtra.PlayerNames] = true;
                var sketch = new Sketch();
                new SatellitePlan().Draw(scene, view, choice, null, 0, sketch);
                return (Enumerable.Range(0, sketch.Count).Max(i => sketch.Corners[i * 8 + 4] - sketch.Corners[i * 8]), sketch.Labels.First(l => l.Text.StartsWith("pal")).Size);
            }
            (float Sign, float Letters) near = At(1f, true), half = At(0.45f, true), far = At(0f, true), same = At(0f, false);
            True(half.Sign < near.Sign * 0.8f && far.Sign < half.Sign * 0.75f, $"signs {near.Sign}, {half.Sign}, {far.Sign}");
            True(half.Letters < near.Letters * 0.8f && far.Letters < half.Letters * 0.75f, $"names {near.Letters}, {half.Letters}, {far.Letters}");
            Near(At(1f, false).Letters, same.Letters, 0.001f, "switched off");
        });
        test("Satellite: what is switched off is not drawn, and no name lies under the buttons of the map", () =>
        {
            var scene = new SatelliteScene();
            var marks = new StringBuilder();
            for (int i = 0; i < 60; i++) marks.Append(i > 0 ? "," : "").Append($"{{\"id\":{i + 10},\"c\":\"{(i % 2 == 0 ? "Enemy Player" : "Friendly Player")}\",\"t\":\"{(i % 2 == 0 ? "foe" : "pal")} {i}\",\"p\":[{10 + i % 10 * 12 - 60},{20 + i / 10 * 12 - 40},3],\"r\":0,\"dyn\":1}}");
            scene.Take(Raid(10f, marks.ToString()));
            SatelliteView view = View();
            view.Step(0.1f, scene.Me, 0f);
            var plan = new SatellitePlan();
            var sketch = new Sketch();
            var choice = new SatelliteChoice();
            foreach (MapExtra extra in Enum.GetValues<MapExtra>()) choice[extra] = SatelliteChoice.Has(SatellitePreset.Everything, extra);
            choice[SatelliteKind.Friend] = true;
            plan.Draw(scene, view, choice, null, 0, sketch);
            True(sketch.Count > 0 && sketch.Labels.Any(l => l.Text.StartsWith("pal")) && !sketch.Labels.Any(l => l.Text.StartsWith("foe")), "only friends");
            choice[SatelliteKind.Pmc] = true;
            plan.Draw(scene, view, choice, null, 0, sketch);
            True(sketch.Labels.Any(l => l.Text.StartsWith("foe")), "enemies as well");
            foreach (MarkLabel label in sketch.Labels) True(label.Right < 200f - plan.Corner || label.Up > plan.CornerHigh - 100f, $"{label.Text} at {label.Right}, {label.Up}");
        });
    }
}
