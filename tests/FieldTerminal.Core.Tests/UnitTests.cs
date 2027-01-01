using System.Text.Json;
using FieldTerminal.Core;

/// <summary>The devices to choose from, and changing one for another.</summary>
internal static class UnitTests
{
    private const float Dt = 0.1f;
    private static readonly DeviceUnit[] All = Enum.GetValues<PdaUnit>().Select(DeviceUnit.Of).ToArray();
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    private static void Near(double expected, double actual, string what, double by = 0.00006) => True(Math.Abs(expected - actual) <= by, $"{what}: {expected} and {actual}");

    /// <summary>A file of the repository, seen from wherever the tests run.</summary>
    private static string Repo(string file)
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "Directory.Build.props")) && File.Exists(Path.Combine(d.FullName, file))) return Path.Combine(d.FullName, file);
        throw new FileNotFoundException(file);
    }

    private static string Folder(DeviceUnit unit) => unit.Kind switch { PdaUnit.RuggedTablet => "build_rugged", PdaUnit.HandheldConsole => "build_console", _ => "build" };

    /// <summary>The names of the parts in a mesh file, and how far the body reaches.</summary>
    private static System.Numerics.Vector3 _flash; // the middle of the lamp's window in the mesh that was read last, and its outermost side
    private static (List<string> Parts, float Width, float Height) Mesh(DeviceUnit unit)
    {
        using var reader = new BinaryReader(File.OpenRead(Repo($"assets/model/{Folder(unit)}/{unit.Mesh}")));
        var parts = new List<string>(); float left = 1f, right = -1f, low = 1f, high = -1f;
        for (int n = reader.ReadInt32(); n > 0; n--)
        {
            string name = System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())); parts.Add(name); var least = new System.Numerics.Vector3(9f); var most = -least;
            float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle(); int points = reader.ReadInt32(), corners = reader.ReadInt32();
            for (int i = 0; i < points; i++) { float px = reader.ReadSingle() + x, py = reader.ReadSingle() + y; (left, right, low, high) = (MathF.Min(left, px), MathF.Max(right, px), MathF.Min(low, py), MathF.Max(high, py)); var point = new System.Numerics.Vector3(px, py, reader.ReadSingle() + z); (least, most) = (System.Numerics.Vector3.Min(least, point), System.Numerics.Vector3.Max(most, point)); reader.ReadBytes(20); }
            if (name == "Flash") _flash = new((least.X + most.X) / 2f, (least.Y + most.Y) / 2f, most.Z);
            reader.ReadBytes(corners * 2);
        }
        return (parts, right - left, high - low);
    }

    /// <summary>What the game would do with the steps: how long it is on the way, and what has come out in the end.</summary>
    private sealed class Player
    {
        public readonly UnitSwap Swap = new();
        public PdaUnit Wanted;
        public bool Ready = true, Free = true, Out = true;
        public float Moves; // until it is where it is going
        public readonly List<SwapStep> Steps = [];

        public SwapStep Go(int times = 1)
        {
            SwapStep last = SwapStep.None;
            for (int i = 0; i < times; i++)
            {
                Moves = MathF.Max(0f, Moves - Dt);
                SwapStep step = Swap.Step(Wanted, away: !Out && Moves <= 0f, held: Out && Moves <= 0f, Ready, Free, Dt);
                if (step == SwapStep.None) continue;
                Steps.Add(last = step);
                if (step is SwapStep.PutAway or SwapStep.TakeOut) (Out, Moves) = (step == SwapStep.TakeOut, 1.5f);
            }
            return last;
        }

        public void Did(params SwapStep[] wanted) => Same(string.Join(", ", wanted), string.Join(", ", Steps));
    }

    public static void Run(Action<string, Action> test)
    {
        test("another device: put away, changed out of sight, taken out", () =>
        {
            var p = new Player(); p.Go(20); p.Did(); p.Wanted = PdaUnit.RuggedTablet; p.Go(4); p.Did(); p.Go(60);
            p.Did(SwapStep.PutAway, SwapStep.Change, SwapStep.TakeOut); Same(PdaUnit.RuggedTablet, p.Swap.Shown); True(!p.Swap.IsOn && p.Out, "out, and over");
        });
        test("another device while it is away changes without anything coming out", () =>
        {
            var p = new Player { Out = false, Wanted = PdaUnit.HandheldConsole }; p.Go(60); p.Did(SwapStep.Change); True(!p.Out && !p.Swap.IsOn, "stays away"); Same(PdaUnit.HandheldConsole, p.Swap.Shown);
        });
        test("stepping through the devices moves it once, for the last one", () =>
        {
            var p = new Player(); foreach (PdaUnit u in new[] { PdaUnit.RuggedTablet, PdaUnit.HandheldConsole, PdaUnit.FieldPda, PdaUnit.RuggedTablet, PdaUnit.HandheldConsole }) { p.Wanted = u; p.Go(3); }
            p.Did(); p.Go(60); p.Did(SwapStep.PutAway, SwapStep.Change, SwapStep.TakeOut); Same(PdaUnit.HandheldConsole, p.Swap.Shown);
            p.Steps.Clear(); p.Wanted = PdaUnit.FieldPda; p.Go(3); p.Wanted = PdaUnit.HandheldConsole; p.Go(60); p.Did();
        });
        test("chosen again on the way: the last choice comes out", () =>
        {
            foreach (int after in new[] { 2, 8, 14 })
            {
                var p = new Player { Wanted = PdaUnit.RuggedTablet }; while (p.Steps.Count == 0) p.Go(); p.Go(after); p.Wanted = PdaUnit.HandheldConsole; p.Go(200); Same(PdaUnit.HandheldConsole, p.Swap.Shown); True(p.Out && !p.Swap.IsOn, $"out after {after}");
                p = new Player { Wanted = PdaUnit.RuggedTablet }; while (p.Steps.Count == 0) p.Go(); p.Go(after); p.Wanted = PdaUnit.FieldPda; p.Go(200); Same(PdaUnit.FieldPda, p.Swap.Shown); True(p.Out && !p.Swap.IsOn, $"back after {after}");
            }
        });
        test("cancelled on the way: it stays away, and the new one is ready for the next time", () =>
        {
            var p = new Player { Wanted = PdaUnit.RuggedTablet }; while (p.Steps.Count == 0) p.Go(); p.Go(3); True(p.Swap.Cancel(), "was on"); True(!p.Swap.Cancel(), "only once"); p.Go(200);
            p.Did(SwapStep.PutAway, SwapStep.Change); True(!p.Out, "away"); Same(PdaUnit.RuggedTablet, p.Swap.Shown);
        });
        test("a model that is not there yet is waited for, and never shown before", () =>
        {
            var p = new Player { Wanted = PdaUnit.RuggedTablet, Ready = false }; p.Go(200); p.Did(SwapStep.PutAway); Same(PdaUnit.FieldPda, p.Swap.Shown); p.Ready = true; p.Go(30); p.Did(SwapStep.PutAway, SwapStep.Change, SwapStep.TakeOut);
        });
        test("busy hands are waited for, but not for ever", () =>
        {
            var p = new Player { Wanted = PdaUnit.RuggedTablet }; while (p.Steps.Count == 0) p.Go(); p.Free = false; p.Go(30); p.Free = true; p.Go(20); p.Did(SwapStep.PutAway, SwapStep.Change, SwapStep.TakeOut);
            p = new Player { Wanted = PdaUnit.RuggedTablet }; while (p.Steps.Count == 0) p.Go(); p.Free = false; p.Go(100); p.Free = true; p.Go(100); p.Did(SwapStep.PutAway, SwapStep.Change, SwapStep.GiveUp); True(!p.Out && !p.Swap.IsOn, "stays away");
        });
        test("every device is described, and its screen has the shape of the page", () =>
        {
            Same(3, All.Length); Same(3, All.Select(u => u.Mesh).Distinct().Count()); Same(3, All.Select(u => u.Pictures).Distinct().Count());
            foreach (DeviceUnit u in All)
            {
                Same(u, DeviceUnit.Of(u.Kind)); Near(0.168 / 0.1108, u.Screen.Width / u.Screen.Height, u.Name, 0.001); True(u.Screen.Covers(u.Screen.X, u.Screen.Y) && !u.Screen.Covers(u.Screen.X + u.Screen.Width, u.Screen.Y), "covers");
                True(MathF.Abs(u.Screen.X) + u.Screen.Width / 2f < u.Width / 2f && MathF.Abs(u.Screen.Y) + u.Screen.Height / 2f < u.Height / 2f, "inside the case");
                True(u.Busy.All(b => !u.Screen.Covers(b.X, b.Y)), "no button on the screen");
                foreach (ThumbAt t in new[] { u.Thumbs.LeftRest, u.Thumbs.LeftHover, u.Thumbs.OnPower, u.Thumbs.RightRest, u.Thumbs.OverOk, u.Thumbs.OverUp, u.Thumbs.OverDown, u.Thumbs.OverLeft, u.Thumbs.OverRight, u.Thumbs.OnOk, u.Thumbs.OnUp, u.Thumbs.OnDown, u.Thumbs.OnLeft, u.Thumbs.OnRight })
                    True(MathF.Abs(t.Root.X * t.Root.X + t.Root.Y * t.Root.Y + t.Root.Z * t.Root.Z + t.Root.W * t.Root.W - 1f) < 0.002f && t.Curl1 is > -5f and < 65f && t.Curl2 is > -5f and < 65f, $"{u.Name}: {t}");
                if (u.Grip is { } g) True(g.Closed.Length == 4 && g.Closed.All(f => f.Length == 3 && f.All(c => c is > -12f and < 95f)) && MathF.Abs(g.Hand.X * g.Hand.X + g.Hand.Y * g.Hand.Y + g.Hand.Z * g.Hand.Z + g.Hand.W * g.Hand.W - 1f) < 0.002f, $"{u.Name}: grip");
            }
            // The first one is the PDA as it always was.
            DeviceUnit pda = DeviceUnit.Of(default); Same("pda.mesh", pda.Mesh); Same((0.235f, 0.146f, 0.022f, 0.0118f, 0f), (pda.Width, pda.Height, pda.Depth, pda.Front, pda.Aside)); Same(new Area(-0.0045f, 0.0012f, 0.168f, 0.1108f), pda.Screen); True(pda.Grip == null && pda.Pad == PadKind.Rocker, "held as before");
        });
        test("the descriptions are those of the models and of the hand tools", () =>
        {
            JsonElement tools = JsonDocument.Parse(File.ReadAllText(Repo("tools/hand_preview/units.json"))).RootElement;
            foreach (DeviceUnit u in All)
            {
                JsonElement layout = JsonDocument.Parse(File.ReadAllText(Repo($"assets/model/{Folder(u)}/layout.json"))).RootElement, s = layout.GetProperty("screen"), t = tools.GetProperty(u.Kind switch { PdaUnit.RuggedTablet => "Rugged", PdaUnit.HandheldConsole => "Console", _ => "Pda" });
                Near(s.GetProperty("x").GetDouble(), u.Screen.X, "x"); Near(s.GetProperty("y").GetDouble(), u.Screen.Y, "y"); Near(s.GetProperty("w").GetDouble(), u.Screen.Width, "width"); Near(s.GetProperty("h").GetDouble(), u.Screen.Height, "height"); Near(-s.GetProperty("z").GetDouble(), u.Front, "front");
                foreach (string button in new[] { "power", "pad" }) for (int i = 0; i < 2; i++) Near(layout.GetProperty(button)[i].GetDouble(), t.GetProperty(button)[i].GetDouble(), $"{u.Name} {button}");
                True(u.Busy.Any(b => b.Covers((float)layout.GetProperty("pad")[0].GetDouble(), (float)layout.GetProperty("pad")[1].GetDouble())) && u.Busy.Any(b => b.Covers((float)layout.GetProperty("power")[0].GetDouble(), (float)layout.GetProperty("power")[1].GetDouble())), "drops stay off the buttons");
                Near(u.Width, t.GetProperty("size")[0].GetDouble(), "size"); if (u.Grip is { } g) { Near(t.GetProperty("grip").GetProperty("wrist")[0].GetDouble(), g.X, "wrist"); Near(t.GetProperty("grip").GetProperty("closed")[0][3].GetDouble(), g.Aside, "forefinger", 0.06); }
                (List<string> parts, float wide, float high) = Mesh(u); Near(u.Width, wide, $"{u.Name} is wide", 0.012); if (u.Grip != null) Near(u.Height, high, $"{u.Name} is high", 0.013); // the PDA has an aerial
                foreach ((string there, System.Numerics.Vector3? place, string part) in new[] { ("lens", u.Lens, "Camera"), ("lamp", u.Lamp, "Flash") })
                {
                    Same(u.Kind != PdaUnit.HandheldConsole, place != null); Same(place != null, layout.TryGetProperty(there, out JsonElement q)); Same(place != null, parts.Contains(part));
                    if (place is { } at) { Near(q[0].GetDouble(), at.X, there); Near(q[1].GetDouble(), at.Y, there); Near(q[2].GetDouble(), at.Z, there); True(at.Z > u.Depth / 2f, $"{there} is on the back"); }
                }
                // The light begins where the lamp is seen: on its window, and no deeper.
                if (u.Lamp is { } shines) True(MathF.Abs(shines.X - _flash.X) < 0.0004f && MathF.Abs(shines.Y - _flash.Y) < 0.0004f && MathF.Abs(shines.Z - _flash.Z) < 0.0004f, $"{u.Name}: the light is at {shines}, the lamp at {_flash}");
                foreach (string part in new[] { "Body", "Power", "Pad", "Ok", "LedRed", "LedGreen" }) True(parts.Contains(part), $"{u.Name} has no {part}"); Same(u.Pad == PadKind.Keys, parts.Contains("KeyLeft"));
                foreach (string picture in new[] { "DiffuseSpec", "NormalPacked", "Gloss" }) { using var r = new BinaryReader(File.OpenRead(Repo($"assets/model/{Folder(u)}/{u.Pictures}_{picture}.tex"))); int w = r.ReadInt32(), h = r.ReadInt32(), alpha = r.ReadInt32(); Same(w, h); Same(picture == "Gloss" ? 0 : 1, alpha); int size = 0; for (int e = w; e > 0; e /= 2) size += Math.Max(1, e / 4) * Math.Max(1, e / 4) * (alpha == 1 ? 16 : 8); Same(size, r.ReadInt32()); }
            }
        });
    }
}
