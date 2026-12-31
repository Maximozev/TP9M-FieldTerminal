using FieldTerminal.Core;

/// <summary>Restarting with another interface, the colours of each one, and lowering the PDA.</summary>
internal static class LookTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    /// <summary>The stages it goes through, each once, and how often it said that it is dark.</summary>
    private static (List<BootStage> Stages, int Dark, float Seconds) Restart(float step)
    {
        var boot = new Reboot();
        boot.Start();
        List<BootStage> stages = [boot.Stage];
        int dark = 0;
        float seconds = 0f;
        for (int i = 0; boot.IsOn; i++)
        {
            float before = boot.Part;
            BootStage was = boot.Stage;
            bool now = boot.Update(step);
            seconds += step;
            True(now == (was == BootStage.Closing && boot.Stage == BootStage.Dark), $"dark told at {was} to {boot.Stage}");
            if (now) dark++;
            if (boot.Stage != was) stages.Add(boot.Stage); else True(boot.Part >= before && boot.Part <= 1f, "goes on");
            True(i < 5000, "ends");
        }
        return (stages, dark, seconds);
    }

    public static void Run(Action<string, Action> test)
    {
        test("every pointer points with its own tip, and has its own picture", () =>
        {
            var cells = Enum.GetValues(typeof(PdaPointer)).Cast<PdaPointer>().Select(s => new PagePointer(s, 1f, PdaPointerColour.Light)).ToList();
            Same(cells.Count, cells.Select(c => c.Cell).Distinct().Count()); Same(PagePointer.Columns * PagePointer.Rows, cells.Count);
            foreach (PagePointer c in cells) True(c.TipX > 0f && c.TipX <= c.Side / 2f && c.TipY > 0f && c.TipY <= c.Side / 2f && c.Cell is { U: >= 0f and < 1f, V: >= 0f and < 1f }, $"{c}");
            PagePointer big = new(PdaPointer.Hand, 2f, PdaPointerColour.Theme); Same(2f * (big with { Size = 1f }).TipX, big.TipX); True(big.Colour == null, "the theme's own");
        });
        test("a restart goes through every stage in order, and the page is changed once", () =>
        {
            // The last one is a frame of two seconds, as when the new page takes long to build.
            foreach (float step in new[] { 0.004f, 1f / 60f, 0.09f, 2f })
            {
                (List<BootStage> stages, int dark, _) = Restart(step);
                True(stages.SequenceEqual([BootStage.Closing, BootStage.Dark, BootStage.Loading, BootStage.Opening, BootStage.None]), $"{step}: {string.Join(" ", stages)}");
                Same(1, dark);
            }
            float all = Reboot.Closing + Reboot.Dark + Reboot.Loading + Reboot.Opening, took = Restart(1f / 60f).Seconds;
            True(took >= all - 0.001f && took < all + 0.1f, $"{took} s");
        });
        test("a start-up takes as long as the player wants, and a restart after it as long as ever", () =>
        {
            var boot = new Reboot();
            float Takes() { float t = 0f; while (boot.IsOn) { boot.Update(1f / 120f); t += 1f / 120f; } return t; }
            foreach ((float wanted, float takes) in new[] { (2f, 2f), (1f, 1f), (0.3f, 0.3f), (0.1f, 0.1f), (6f, 2f), (500f, 2f) })
            {
                boot.StartUp(wanted); Same(BootStage.Loading, boot.Stage); float took = Takes(); True(Math.Abs(took - takes) < 0.05f, $"{wanted}: {took} s");
            }
            foreach (float none in new[] { 0f, -1f }) { boot.StartUp(none); True(!boot.IsOn, "0 is at once"); }
            boot.StartUp(0.3f); Takes();
            boot.Start(); float again = Takes(); True(Math.Abs(again - Reboot.Closing - Reboot.Dark - Reboot.Loading - Reboot.Opening) < 0.05f, $"restart: {again} s");
        });
        test("the bar of the start-up screen fills smoothly: no stop, no jump, also when a frame takes long", () =>
        {
            Same(0f, Reboot.Bar(0f)); Same(1f, Reboot.Bar(1f)); Same(1f, Reboot.Bar(0.93f));
            foreach (float seconds in new[] { 2f, 1f, 0.5f })
                foreach (float rate in new[] { 30f, 60f, 144f })
                {
                    var boot = new Reboot(); boot.StartUp(seconds); float before = 0f, step = 1f / rate, even = step / (seconds * 0.86f - 0.3f * 0.86f);
                    for (int i = 0; boot.Stage == BootStage.Loading; i++)
                    {
                        boot.Update(i == 10 ? 0.4f : step); if (boot.Stage != BootStage.Loading) break;
                        float now = Reboot.Bar(boot.Part), moved = now - before; before = now;
                        True(moved >= 0f && moved <= (i == 10 ? 0.05f / step : 1f) * even * 1.5f, $"{seconds} s at {rate}: jumps by {moved}");
                        if (boot.Part > 0.1f && boot.Part < 0.9f) True(moved > even * 0.3f, $"{seconds} s at {rate}: stops at {now}");
                    }
                    True(before > 0.95f, "full before the page opens");
                }
        });
        test("eye adaptation of a mod is evened out, with and without automatic brightness, and nothing changes without one", () =>
        {
            float Seen(bool on, float? exposure) { var glow = new ScreenGlow(); glow.Update(on, -3f, exposure, 0.5f, 1.8f, false, 1f); return glow.Now * (exposure ?? ScreenLight.Usual); }
            True(Math.Abs(Seen(false, null) - ScreenLight.Usual) < 0.01f, "nothing changes");
            foreach (bool on in new[] { false, true }) foreach (float exposure in new[] { 0.5f, 0.7f, 1.4f }) True(Math.Abs(Seen(on, exposure) / Seen(on, null) - 1f) < 0.02f, $"{on}, {exposure}: {Seen(on, exposure)}");
        });
        test("the screen goes from dark to bright with the light around the player", () =>
        {
            float sun = Surroundings.Stops(0.7f, 0f, 1f, true, false), night = Surroundings.Stops(-0.5f, 0f, 1f, false, false), room = Surroundings.Stops(0.7f, 0f, 0f, false, true);
            True(ScreenGlow.Part(sun) > 0.98f && ScreenGlow.Part(night) < 0.02f && ScreenGlow.Part(room) is > 0.1f and < 0.4f, $"{ScreenGlow.Part(sun)} {ScreenGlow.Part(night)} {ScreenGlow.Part(room)}");
        });
        test("a roof that is no building is shade by day and dark at night", () =>
        {
            float Screen(float sun, float clouds, float open, bool sunlit) => ScreenGlow.Level(ScreenGlow.Part(Surroundings.Stops(sun, clouds, open, sunlit, false)), 0.5f, 1.8f);
            float roof = Screen(0.7f, 0f, 0f, false), field = Screen(0.7f, 0f, 1f, true), night = Screen(-0.5f, 0f, 0f, false);
            True(roof is > 0.65f and < 0.9f && roof < field * 0.6f && Math.Abs(night - 0.5f) < 0.01f, $"{roof} {field} {night}");
            for (float open = 0f, before = 0f; open <= 1f; open += 0.03125f) { float now = Screen(0.7f, 0f, open, false); True(now >= before && (before == 0f || now < before * 1.15f), $"{open}: {before} to {now}"); before = now; }
        });
        test("night vision dims the screen, quickly but not at once, and only with automatic brightness", () =>
        {
            float After(bool on, bool night, float seconds) { var glow = new ScreenGlow(); glow.Update(on, -7f, null, 0.5f, 1.8f, false, 0.01f); for (float t = 0f; t < seconds; t += 0.01f) glow.Update(on, -7f, null, 0.5f, 1.8f, night, 0.01f); return glow.Now; }
            True(Math.Abs(After(true, false, 2f) - 0.5f) < 0.01f && Math.Abs(After(true, true, 2f) - 0.25f) < 0.01f && After(true, true, 0.1f) is > 0.3f and < 0.48f && After(false, true, 2f) == 1f, $"{After(true, true, 2f)} {After(true, true, 0.1f)}");
            var worn = new ScreenGlow(); worn.Update(true, -7f, null, 0.5f, 1.8f, true, 0.01f); True(Math.Abs(worn.Now - 0.25f) < 0.01f, "taken out with goggles on: right at once");
        });
        test("with every picked brightness a brighter place is a brighter screen, and never more than the most", () =>
        {
            for (float picked = ScreenLight.Least; picked <= ScreenLight.Most + 0.01f; picked += 0.1f)
                for (float light = 0.25f, before = 0f; light <= 1.81f; light += 0.05f) { float now = ScreenGlow.Fit(light, picked, 3.2f) * picked; True(now > before && now < 3.2f, $"{picked}, {light}: {before} to {now}"); before = now; }
            foreach (float light in new[] { 0.5f, 1f, 1.8f }) Same(light, ScreenGlow.Fit(light, 1f, 3.2f));
            True(ScreenGlow.Fit(1.8f, 3f, 3.2f) > ScreenGlow.Fit(1.25f, 3f, 3.2f) * 1.05f, "sun and a grey day are the same");
        });
        test("steps of the page look equally large, and there are not more of them than before", () =>
        {
            int steps = 0, old = 0; float last = 0f, lastOld = 0f;
            for (float light = 0.5f; light <= 1.8f; light += 0.001f)
            {
                float now = ScreenGlow.Stepped(light), was = MathF.Round(light * 20f) / 20f;
                True(Math.Abs(now / light - 1f) < 0.031f, $"{light}: {now}");
                if (now != last) { True(last == 0f || now / last < 1.061f, $"{last} to {now}"); (last, steps) = (now, steps + 1); }
                if (was != lastOld) (lastOld, old) = (was, old + 1);
            }
            True(steps <= old, $"{steps}, before {old}");
        });
        test("starting a restart again does nothing while it runs, and it can be ended", () =>
        {
            var boot = new Reboot();
            True(!boot.IsOn && !boot.Update(1f) && boot.Part == 0f, "off until it is asked for");
            boot.Start();
            for (int i = 0; i < 60; i++) boot.Update(1f / 60f);
            BootStage stage = boot.Stage;
            float part = boot.Part;
            Same(BootStage.Loading, stage);
            boot.Start();
            Same((stage, part), (boot.Stage, boot.Part));
            boot.End();
            True(!boot.IsOn && !boot.Update(0.1f), "ended");
            boot.Start();
            Same((BootStage.Closing, 0f), (boot.Stage, boot.Part));
        });
        test("one notch below the furthest lowers it, and the first one up only raises it", () =>
        {
            Same((0.2f, false), HoldDistance.Turned(0.4f, false, -1f, 0.2f));
            Same((0f, false), HoldDistance.Turned(0.2f, false, -1f, 0.2f));
            Same((0f, false), HoldDistance.Turned(0.2f, false, -3f, 0.2f)); // a quick turn stops at the furthest first
            Same((0f, true), HoldDistance.Turned(0f, false, -1f, 0.2f));
            Same((0f, true), HoldDistance.Turned(0f, true, -1f, 0.2f));
            Same((0f, true), HoldDistance.Turned(0f, true, 0f, 0.2f));
            Same((0f, false), HoldDistance.Turned(0f, true, 1f, 0.2f));
            Same((0f, false), HoldDistance.Turned(0f, true, 3f, 0.2f));
            Same((0.2f, false), HoldDistance.Turned(0f, false, 1f, 0.2f));
            // Lowered, and the closeness was changed on the settings page meanwhile: it is kept.
            Same((0.6f, false), HoldDistance.Turned(0.6f, true, 1f, 0.2f));
        });
        test("each of the two PDAs has its own themes, and none of the other's", () =>
        {
            List<PdaStyle> Of(PdaUnit unit) => [.. from first in Enum.GetValues<PdaInterface>() from second in Enum.GetValues<PdaSystem>() select Themes.Style(unit, first, second)];
            var first = Of(PdaUnit.FieldPda).Distinct().ToList(); var v2 = Of(PdaUnit.RuggedTablet).Distinct().ToList();
            Same(3, first.Count); Same(3, v2.Count); Same(0, first.Intersect(v2).Count()); Same(Enum.GetValues<PdaStyle>().Length, first.Count + v2.Count);
            True(v2.All(Themes.IsV2) && !first.Any(Themes.IsV2), "whose is it");
            foreach (var one in Enum.GetValues<PdaInterface>()) Same(one.ToString(), Themes.Style(PdaUnit.FieldPda, one, PdaSystem.Slate).ToString());
            foreach (var one in Enum.GetValues<PdaSystem>()) Same(one.ToString(), Themes.Style(PdaUnit.RuggedTablet, PdaInterface.Field, one).ToString());
            var old = Enum.GetValues<PdaTheme>().Select(t => Themes.Page(t, PdaAccent.Teal, PdaTone.Charcoal)).ToList();
            True(v2.All(s => !old.Contains(Themes.Page(s, PdaTheme.Phosphor, default, default))), "its own colours");
        });
        test("the PDA-7M2 has colours of its own for each of its themes: none is on the first PDA, none is green, all can be read", () =>
        {
            float Light(int c) { float P(int s) { float v = (c >> s & 255) / 255f; return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f); } return 0.2126f * P(16) + 0.7152f * P(8) + 0.0722f * P(0); }
            float Contrast(int a, int b) { float x = Light(a) + 0.05f, y = Light(b) + 0.05f; return MathF.Max(x, y) / MathF.Min(x, y); }
            var wrong = new List<string>();
            void Least(float least, int a, int b, string what) { if (Contrast(a, b) < least) wrong.Add($"{what} {Contrast(a, b):F2} of {least}"); }
            var first = Enum.GetValues<PdaTheme>().Select(t => Themes.Page(t, PdaAccent.Teal, PdaTone.Charcoal).Accent).ToList();
            foreach (var look in Enum.GetValues<PdaSystem>())
            {
                Same(Themes.Page(PdaStyle.Command + (int)look, PdaTheme.Own, default, default), Themes.Page(look, PdaShade.Original, PdaAccent.Red, PdaTone.Navy));
                var seen = new HashSet<int>();
                foreach (var shade in Enum.GetValues<PdaShade>())
                {
                    PageColours p = Themes.Page(look, shade, PdaAccent.Red, PdaTone.Navy); string name = $"{look} {shade}";
                    Same(14, p.All.Distinct().Count());
                    foreach (int ground in (int[])[p.Ink, p.Panel, p.Raised, p.Picked]) Least(4.5f, p.Text, ground, $"{name}: text on {ground:X}");
                    Least(4f, p.Soft, p.Panel, $"{name}: soft"); Least(3f, p.Ash, p.Ink, $"{name}: ash"); Least(4.5f, p.Ink, p.Accent, $"{name}: picked line");
                    True(seen.Add(p.Accent), $"{name}: twice");
                    if (shade == PdaShade.Own) { Same(Themes.Page(PdaTheme.Own, PdaAccent.Red, PdaTone.Navy).Accent, p.Accent); continue; }
                    True(!first.Contains(p.Accent), $"{name}: on the first PDA too");
                    True((p.Accent >> 8 & 255) <= Math.Max(p.Accent >> 16 & 255, p.Accent & 255) + 16, $"{name} is green");
                }
                foreach (var accent in Enum.GetValues<PdaAccent>()) foreach (var tone in Enum.GetValues<PdaTone>())
                    { PageColours p = Themes.Page(look, PdaShade.Own, accent, tone); Same(14, p.All.Distinct().Count()); Least(4.5f, p.Ink, p.Accent, $"{look} {accent} on {tone}"); }
            }
            True(wrong.Count == 0, string.Join("; ", wrong));
        });
        test("every interface has 14 different colours of its own and text that can be read, also on what is picked", () =>
        {
            float Light(int c) { float P(int s) { float v = (c >> s & 255) / 255f; return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f); } return 0.2126f * P(16) + 0.7152f * P(8) + 0.0722f * P(0); }
            float Contrast(int a, int b) { float x = Light(a) + 0.05f, y = Light(b) + 0.05f; return MathF.Max(x, y) / MathF.Min(x, y); }
            var wrong = new List<string>();
            void Least(float least, int a, int b, string what) { if (Contrast(a, b) < least) wrong.Add($"{what} {Contrast(a, b):F2} of {least}"); }
            foreach (var look in Enum.GetValues<PdaStyle>())
            {
                PageColours p = Themes.Page(look, PdaTheme.Original, PdaAccent.Red, PdaTone.Navy);
                Same(14, p.All.Distinct().Count());
                foreach (int ground in (int[])[p.Ink, p.Panel, p.Raised, p.Picked]) Least(4.5f, p.Text, ground, $"{look}: text on {ground:X}");
                Least(4f, p.Soft, p.Panel, $"{look}: soft");
                Least(3f, p.Accent, p.Ink, $"{look}: accent");
                Least(3f, p.Ash, p.Ink, $"{look}: ash");
                if (look is PdaStyle.Handheld or >= PdaStyle.Command) Least(4.5f, p.Ink, p.Accent, $"{look}: picked line");
                foreach (var theme in Enum.GetValues<PdaTheme>().Where(t => t != PdaTheme.Original))
                    Same(Themes.IsV2(look) ? p : Themes.Page(theme, PdaAccent.Red, PdaTone.Navy), Themes.Page(look, theme, PdaAccent.Red, PdaTone.Navy));
            }
            True(wrong.Count == 0, string.Join("; ", wrong));
            foreach (var look in Enum.GetValues<PdaStyle>()) { int page = Themes.Page(look, PdaTheme.Original, default, default).Accent; True((page >> 8 & 255) <= Math.Max(page >> 16 & 255, page & 255) + 16, $"{look} is green"); }
            Same(Enum.GetValues<PdaStyle>().Length, Enum.GetValues<PdaStyle>().Select(l => Themes.Page(l, PdaTheme.Original, default, default)).Distinct().Count());
        });
    }
}
