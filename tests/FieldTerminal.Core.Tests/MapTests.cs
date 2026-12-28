using FieldTerminal.Core;

/// <summary>The map in the colours of a theme.</summary>
internal static class MapTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    private static IEnumerable<(string Name, PageColours Page)> Pages()
    {
        foreach (PdaInterface look in Enum.GetValues<PdaInterface>())
            foreach (PdaTheme theme in Enum.GetValues<PdaTheme>())
                foreach (PdaTone tone in Enum.GetValues<PdaTone>())
                    yield return ($"{look} {theme} {tone}", Themes.Page(look, theme, PdaAccent.Teal, tone));
    }

    private static int Far(int a, int b) => Math.Abs((a >> 16) - (b >> 16)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255));

    public static void Run(Action<string, Action> test)
    {
        test("the colours of the maps stand for the right things, also a little off", () =>
        {
            Same(MapPart.Ground, MapInk.PartOf(0x1F5054));
            Same(MapPart.Rock, MapInk.PartOf(0xDDD6B6));
            Same(MapPart.Water, MapInk.PartOf(0x4B6A97));
            Same(MapPart.Danger, MapInk.PartOf(0xF30000));
            Same(MapPart.Wall, MapInk.PartOf(0x050502));
            Same(MapPart.Water, MapInk.PartOf(0x337BCC));
            Same(MapPart.Other, MapInk.PartOf(0x8C737C));
        });
        test("on paper water is bluer than the ground, whatever the accent is", () =>
        {
            int Blue(int rgb) => (rgb & 255) - (rgb >> 16 & 255);
            foreach (PdaInterface look in Enum.GetValues<PdaInterface>())
            {
                PageColours page = Themes.Page(look, PdaTheme.Original, 0, 0); var ink = new MapInk(page);
                if (page.Light) True(Blue(ink.Land(0x4A6B96)) > Blue(ink.Land(0x1F5054)) + 25, $"{look}: {ink.Land(0x4A6B96):X6} on {ink.Land(0x1F5054):X6}");
            }
        });
        test("roads, water, buildings and minefields can be told from the ground with every theme", () =>
        {
            foreach ((string name, PageColours page) in Pages())
            {
                var ink = new MapInk(page);
                int ground = ink.Land(0x1F5054);
                foreach ((string what, int rgb, int least) in new[] { ("road", 0x888888, 110), ("water", 0x4A6B96, 24), ("building", 0x1A2632, 60), ("floor", 0x70777F, 60), ("mines", 0xFF0000, 100), ("stairs", 0xFFD700, 100), ("rock", 0xDCD5B6, 40), ("forest", 0x144043, 10) })
                    True(Far(ground, ink.Land(rgb)) >= least, $"{name}: {what} {ink.Land(rgb):X6} on {ground:X6}, {Far(ground, ink.Land(rgb))}");
                True(Far(ink.Land(0x70777F), ink.Land(0x000000)) >= 90, $"{name}: walls on a floor");
            }
        });
        test("markers can be seen on the ground, and open, closed and unknown are not the same", () =>
        {
            foreach ((string name, PageColours page) in Pages())
            {
                var ink = new MapInk(page);
                int ground = ink.Land(0x1F5054), open = ink.Marker(0x00FF00), closed = ink.Marker(0xFF0000), other = ink.Marker(0xFFEB03);
                foreach (int marker in new[] { open, closed, other, ink.Marker(0xFFFFFF), ink.Marker(0x1A9999) })
                    True(Math.Abs(MapInk.Light(marker) - MapInk.Light(ground)) > 0.2f, $"{name}: {marker:X6} on {ground:X6}");
                True(Far(open, closed) > 60 && Far(closed, other) > 60 && Far(open, other) > 40, $"{name}: {open:X6} {closed:X6} {other:X6}");
            }
        });
    }
}
