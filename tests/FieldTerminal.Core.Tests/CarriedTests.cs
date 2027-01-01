using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FieldTerminal.Core;

/// <summary>The two PDAs as items: which one comes out, how long a battery lasts in it, and what the server part sells.</summary>
static class CarriedTests
{
    private const PdaUnit First = PdaUnit.FieldPda, V2 = PdaUnit.RuggedTablet;
    private static void Eq<T>(T expected, T actual, string what) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}"); }

    private static CarriedOne One(string id, PdaUnit unit, float charge = 50f, PowerSource? source = null) => new(id, unit, source ?? (charge > 0f ? PowerSource.Charged : charge < 0f ? PowerSource.None : PowerSource.Empty), charge);
    private static string? Pick(IReadOnlyList<CarriedOne> carried, string? asked = null, PdaUnit? inHands = null, string? last = null) => PdaItem.Choose(carried, asked, inHands, last) is >= 0 and var i ? carried[i].Id : null;

    private static string Text(string file)
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "Directory.Build.props"))) return File.ReadAllText(Path.Combine(d.FullName, file));
        throw new FileNotFoundException(file);
    }

    public static void Run(Action<string, Action> test)
    {
        test("of two PDAs the one used last comes out, or the only one that works, or the one found first", () =>
        {
            CarriedOne a = One("a", First), b = One("b", V2);
            Eq(null, Pick([]), "none carried"); Eq("b", Pick([b]), "only the TP-9M2");
            Eq("a", Pick([a, b]), "found first"); Eq("b", Pick([b, a]), "the TP-9M2 found first");
            Eq("b", Pick([a, b], last: "b"), "used last"); Eq("a", Pick([a, b], last: "gone"), "the last one is gone");
            foreach (float flat in new[] { 0f, -1f }) { Eq("b", Pick([One("a", First, flat), b], last: "a"), "only the TP-9M2 works"); Eq("a", Pick([a, One("b", V2, flat)], last: "b"), "only the first works"); }
            Eq("b", Pick([One("a", First, 80f, PowerSource.NotAccepted), b], last: "a"), "a battery that is not accepted does not count");
            Eq("b", Pick([One("a", First, 0f), One("b", V2, 0f)], last: "b"), "none works: the last one"); Eq("a", Pick([One("a", First, 0f), One("b", V2, 0f)]), "none works: the first one");
        });
        test("of several of one kind the fullest comes out, and an unused fuller one of the other kind changes nothing", () =>
        {
            Eq("b", Pick([One("a", First, 20f), One("b", First, 60f), One("c", V2, 90f)]), "fullest of the kind found first");
            Eq("a", Pick([One("a", First, 20f), One("b", First, 60f)], last: "a"), "the last one while it works");
            Eq("b", Pick([One("a", First, 0f), One("b", First, 60f)], inHands: First, last: "a"), "run down in the hands: another of its kind");
        });
        test("what is in the hands is never exchanged for the other device by itself", () =>
        {
            CarriedOne empty = One("a", First, 0f), b = One("b", V2);
            Eq("a", Pick([empty, b], inHands: First, last: "a"), "run down"); Eq(null, Pick([b], inHands: First, last: "a"), "dropped"); Eq("b", Pick([empty, b], last: "a"), "once it is away");
        });
        test("with an empty one in the hands, its battery is changed and not that of the other one, which works", () =>
        {
            foreach ((PdaUnit mine, PdaUnit other) in new[] { (First, V2), (V2, First) })
                foreach (float flat in new[] { 0f, -1f })
                    foreach (string? last in new[] { "mine", "other", null }) Eq("mine", Pick([One("other", other, 97f), One("mine", mine, flat)], inHands: mine, last: last), $"{mine}, last {last}");
            string carried = Text("src/FieldTerminal/CarriedPda.cs");
            if (Regex.IsMatch(carried, "Look\\([^)]*inHands")) throw new Exception("a look at what is carried must ask for itself what is in the hands");
        });
        test("a number key brings out the one that lies on it, also with an empty battery", () =>
        {
            CarriedOne a = One("a", First), empty = One("b", V2, 0f);
            Eq("b", Pick([a, empty], asked: "b", last: "a"), "asked for"); Eq("a", Pick([a, empty], asked: "b", inHands: First, last: "a"), "the one in the hands is read until it is away"); Eq("a", Pick([a], asked: "b"), "it is gone");
        });
        test("the TP-9M2 lasts half as long again on every battery", () =>
        {
            Eq(1.5f, PdaItem.LifeV2, "constant"); Eq(1f, PdaItem.Life(First), "the first"); Eq(1f, PdaItem.Life(null), "none"); Eq(1.5f, PdaItem.Life(V2), "the TP-9M2");
            foreach (BatteryType b in Batteries.All)
            {
                float one = 100f, two = 100f;
                for (int i = 0; i < b.Minutes * 60; i++) { one = PdaItem.Drain(one, 100f, 1f, b.Minutes * PdaItem.Life(First)); two = PdaItem.Drain(two, 100f, 1f, b.Minutes * PdaItem.Life(V2)); }
                if (one > 0.2f || Math.Abs(two - 100f / 3f) > 0.2f) throw new Exception($"{b.Name}: {one} and {two} left");
            }
            Eq(First, PdaItem.UnitOf(PdaItem.Template), "template"); Eq(V2, PdaItem.UnitOf(PdaItem.TemplateV2), "template"); Eq(false, PdaItem.Is("5783c43d2459774bbe137486") || PdaItem.Is(null), "a wallet is no PDA");
        });
        test("the server part sells the two PDAs, the TP-9M2 for twice as much, and the drives of all updates, and no ID is used twice", () =>
        {
            string server = Text("src/FieldTerminal.Server/ItemSetup.cs");
            var rows = Regex.Matches(server, "new\\(\"([0-9a-f]{24})\", \"([0-9a-f]{24})\", \"([0-9a-f]{24})\", \"([0-9a-f]{24})\", \"(\\w+)\", \"([^\"]+)\", \"([^\"]+)\", \"([^\"]+)\", ([0-9_]+),").Cast<Match>().ToList();
            Eq(2, rows.Count, "items"); Eq(PdaItem.Template, rows[0].Groups[1].Value, "first"); Eq(PdaItem.TemplateV2, rows[1].Groups[1].Value, "v2");
            Eq("TP-9M Field Terminal", rows[0].Groups[6].Value, "name"); Eq("TP-9M2 Field Terminal", rows[1].Groups[6].Value, "name");
            Eq("100_000", rows[0].Groups[9].Value, "price"); Eq("200_000", rows[1].Groups[9].Value, "price");
            Eq(true, server.Contains("item_fieldterminal.bundle\", 100_000, 1,") && server.Contains("item_fieldterminal_v2.bundle\", 200_000, 2,") && server.Contains("LoyalLevelItems[id] = level;"), "the TP-9M2 from loyalty level 2");
            // These are in the profiles.
            Eq("6b2fa3d45e81c07b92f4d001 6b2fa3d45e81c07b92f4d002 6b2fa3d45e81c07b92f4d0a1 6b2fa3d45e81c07b92f4d0a4", string.Join(" ", Enumerable.Range(1, 4).Select(i => rows[0].Groups[i].Value)), "the first PDA's own");
            // A release knows the same drives, but nothing of what is on them, and nobody sells them.
            int from = server.IndexOf("// A release has no games and no firmware."), to = server.IndexOf("#endif", from); string release = server.Substring(from, to - from); server = server.Remove(from, to - from);
            string[] left = [.. Regex.Matches(release, "Left\\(\"([0-9a-f]{24})\"").Cast<Match>().Select(m => m.Groups[1].Value)], had = [.. Regex.Matches(server, "new\\(\"([0-9a-f]{24})\", \"[0-9a-f]*\", \"item_fieldterminal_").Cast<Match>().Select(m => m.Groups[1].Value)];
            had = [.. had.Take(5)]; Eq(string.Join(" ", had), string.Join(" ", left), "the drives a release knows"); Eq(18, Regex.Matches(server, "_recording[0-9]+\"").Count, "recordings, in every build");
            Eq(false, release.Contains("Snake\"") || release.Contains("Thermal") || release.Contains("items/fieldterminal"), "what is on a drive, in a release");
            var ids = Regex.Matches(server, "\"(6b2fa3d45e81c07b92f4d[0-9a-f]{3})\"").Cast<Match>().Select(m => m.Value).ToList(); Eq(37, ids.Count, "own IDs"); Eq(37, ids.Distinct().Count(), "different ones");
            // The USB drives: what the client part knows them by, and the game's own models.
            var drives = Regex.Matches(server, "new\\(\"([0-9a-f]{24})\", \"([0-9a-f]{24}|)\", \"(\\w+)\", \"([^\"]+)\", \"([^\"]+)\", \"([^\"]+)\", ([0-9_]+), (?:Drive|Recording|Snake|Game|Thermal)Text(?:, \"([0-9a-f]{24})\")?\\)").Cast<Match>().ToList();
            Eq(string.Join(" ", DriveUpdates.All.Concat(Recordings.All).Select(u => u.Template)), string.Join(" ", drives.Select(d => d.Groups[1].Value)), "the drives"); Eq(string.Join(" ", DriveUpdates.All.Select(_ => true).Concat(Recordings.All.Select(_ => false))), string.Join(" ", drives.Select(d => d.Groups[2].Length > 0)), "only the updates are sold");
            Eq(string.Join(" ", DriveUpdates.All.Select(_ => "").Concat(Recordings.All.Select(r => r.Tape))), string.Join(" ", drives.Select(d => d.Groups[8].Value)), "their cassettes");
            foreach (Match drive in drives) if (!drive.Groups[6].Value.StartsWith("assets/content/items/infosubject/item_flash_card_") && !Text("src/FieldTerminal.Server/bundles.json").Contains($"\"{drive.Groups[6].Value}\"")) throw new Exception($"{drive.Groups[6].Value} is not one of the game's flash drives");
            // The two that had an update on them that did nothing: still made, or a profile with one could not be loaded, and not sold.
            foreach (string gone in new[] { "6b2fa3d45e81c07b92f4d021", "6b2fa3d45e81c07b92f4d031" }) if (!Regex.IsMatch(server, $"new\\(\"{gone}\".*EmptyText, IsGone: true\\),")) throw new Exception($"{gone} is sold, or missing");
            if (!server.Contains("if (!AreSold || drive.IsGone")) throw new Exception("the empty ones are sold");
            string bundles = Text("src/FieldTerminal.Server/bundles.json"), pack = Text("tools/package.py");
            foreach (Match row in rows) if (!bundles.Contains($"\"{row.Groups[8].Value}\"")) throw new Exception($"{row.Groups[8].Value} is not in bundles.json");
            if (!pack.Contains("(\"\", \"_v2\", *((\"_snake\", \"_blocks\", \"_thermal\") if has_drives else ()))")) throw new Exception("the zip has no bundle for the TP-9M2");
        });
    }
}
