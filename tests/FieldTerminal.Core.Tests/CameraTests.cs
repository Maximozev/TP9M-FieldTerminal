using System.IO.Compression;
using System.Numerics;
using FieldTerminal.Core;


internal static class CameraTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    private static ushort Half(float v)
    {
        if (float.IsNaN(v)) return 0x7E00;
        if (float.IsInfinity(v)) return 0x7C00;
        if (v <= 0f) return 0;
        int power = (int)MathF.Floor(MathF.Log(v) / MathF.Log(2f));
        return power < -14 ? (ushort)(v / 5.9604645E-08f) : (ushort)(power + 15 << 10 | (int)((v / MathF.Pow(2f, power) - 1f) * 1024f));
    }

    private static byte[] Seen(int wide, int high, Func<int, int, float> light)
    {
        var all = new byte[wide * high * 8];
        for (int y = 0, i = 0; y < high; y++)
        for (int x = 0; x < wide; x++)
        for (int c = 0; c < 4; c++) { ushort h = Half(c == 3 ? 0f : light(x, y)); all[i++] = (byte)h; all[i++] = (byte)(h >> 8); }
        return all;
    }

    private static float Turned(Quaternion a, Quaternion b)
    {
        // By its sine: the cosine of a small angle is too coarse.
        Quaternion way = Quaternion.Conjugate(Quaternion.Normalize(a)) * Quaternion.Normalize(b);
        return 2f * 57.29578f * (float)Math.Asin(Math.Min(1f, new Vector3(way.X, way.Y, way.Z).Length()));
    }

    private static void Same(float now, float wanted) => True(MathF.Abs(now - wanted) < 0.0005f, $"{now} instead of {wanted}");

    public static void Run(Action<string, Action> test)
    {
        test("a gunfight begins at once, goes on while there are shots, and ends softly", () =>
        {
            foreach (int rate in new[] { 30, 144 })
            {
                var fight = new Gunfight();
                float dt = 1f / rate;
                for (int i = 0; i < rate; i++) fight.Update(dt);
                Same(fight.Level, 0f);
                fight.Begin();
                for (float t = 0f; t < 0.2f; t += dt) fight.Update(dt);
                Same(fight.Level, 1f);
                for (float t = 0f; t < 5f; t += dt) fight.Update(dt);
                fight.Begin();
                for (float t = 0f; t < 5f; t += dt) fight.Update(dt);
                Same(fight.Level, 1f);
                float before = 1f;
                for (float t = 0f; t < 5f; t += dt) { float now = fight.Update(dt); True(now <= before && before - now <= dt / 2f, "it ends all at once"); before = now; }
                Same(fight.Level, 0f);
            }
        });
        test("the zoom has a wide lens below 1 and always stops at 1", () =>
        {
            Same(LensZoom.Turned(1f, -1f), 0.5f); Same(LensZoom.Turned(0.5f, -3f), 0.5f); Same(LensZoom.Turned(0.5f, 1f), 1f); Same(LensZoom.Turned(1f, 1f), 1.25f); Same(LensZoom.Turned(5.9f, 4f), 6f); Same(LensZoom.Turned(2f, 0f), 2f);
            float zoom = 6f;
            var seen = new List<float>();
            for (int i = 0; i < 20; i++) seen.Add(zoom = LensZoom.Turned(zoom, -1f));
            True(seen.Contains(1f) && seen[^1] == 0.5f, "passes 1");
            True(PdaCondition.Number(87.3f) == "88/100", "88/100"); True(PdaCondition.Number(100f) == "100/100", "100/100"); True(PdaCondition.Number(10f) == "10/100", "10/100");
        });
        test("one hand films shaky: every shot knocks the lens up, and the hand catches it again", () =>
        {
            foreach (int rate in new[] { 30, 60, 144 })
            {
                var (still, shot) = (new ShakyHand(), new ShakyHand());
                float dt = 1f / rate, most = 0f, up = 0f, late = 0f;
                for (float t = 0f; t < 3f; t += dt)
                {
                    if (t >= 1f && t - dt < 1f) shot.Shot();
                    var a = still.Update(Quaternion.Identity, 0f, dt);
                    var b = shot.Update(Quaternion.Identity, 0f, dt);
                    float off = Turned(a, b);
                    if (t < 1f) True(off < 0.01f, "shakes before the shot");
                    most = Math.Max(most, off);
                    if (t < 1.1f) up = Math.Min(up, b.X);
                    if (t > 2f) late = Math.Max(late, off);
                }
                True(most is > 2f and < 6f, $"{rate} a second, one shot: {most:F1} degrees");
                True(up < -0.015f, $"{rate} a second: not upwards, {up:F3}");
                True(late < 0.5f, $"{rate} a second: still swings after a second, {late:F1}");
            }
        });
        test("one hand films shaky: running shakes far more than walking, and that more than standing", () =>
        {
            float Shakes(float pace, int rate)
            {
                var hand = new ShakyHand();
                double all = 0; int n = 0;
                for (float t = 0f; t < 12f; t += 1f / rate) { float off = Turned(Quaternion.Identity, hand.Update(Quaternion.Identity, pace, 1f / rate)); if (t > 1f) { all += off; n++; } }
                return (float)(all / n);
            }
            foreach (int rate in new[] { 30, 60, 144 })
            {
                float stand = Shakes(0f, rate), walk = Shakes(2.2f, rate), run = Shakes(5.2f, rate);
                True(stand is > 0.1f and < 0.7f, $"standing {stand:F2}");
                True(walk > stand * 1.5f, $"walking {walk:F2}, standing {stand:F2}");
                True(run > walk * 2f && run < 8f, $"running {run:F2}, walking {walk:F2}");
            }
        });
        test("one hand films shaky: many shots and wild turns never throw the lens away, and a new place is no turn", () =>
        {
            var hand = new ShakyHand();
            Quaternion way = Quaternion.Identity;
            float most = 0f;
            for (int i = 0; i < 1200; i++)
            {
                if (i % 5 == 0) hand.Shot();
                way = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Sin(i * 0.05f) * 2.5f);
                Quaternion looks = hand.Update(way, 5.5f, i == 600 ? 0.8f : 1f / 60f);
                True(!float.IsNaN(looks.X + looks.Y + looks.Z + looks.W), "not a number");
                most = Math.Max(most, Turned(way, looks));
            }
            True(most is > 5f and < 22f, $"at most {most:F1} degrees");
            hand.Reset();
            hand.Update(Quaternion.Identity, 0f, 1f / 60f);
            Quaternion there = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2f);
            True(Turned(there, hand.Update(there, 0f, 1f / 60f)) < 1f, "a new place shakes it");
        });
        test("the hand beside the gun turns without a jolt, at any frame rate", () =>
        {
            foreach (float speed in new[] { 60f, 120f, 200f, 350f, -120f, -200f })
            {
                float end = 0f;
                foreach (int rate in new[] { 30, 60, 144 })
                {
                    var trail = new TurnTrail();
                    float before = 0f, slip = 0f, most = 0f, dt = 1f / rate;
                    for (float t = 0f; t < 3f; t += dt)
                    {
                        float view = t < 1f ? speed : 0f;
                        trail.Update(view, 0f, dt);
                        float world = (trail.Yaw - before) / dt + view; // the hand's own speed
                        if (t > 0f && MathF.Abs(speed) <= 200f && rate == 60) most = MathF.Max(most, MathF.Abs(world - slip) / dt);
                        (before, slip) = (trail.Yaw, world);
                        True(trail.Yaw <= TurnTrail.Right * 1.26f && trail.Yaw >= -TurnTrail.Left * 1.26f, $"{speed}: {trail.Yaw} degrees off");
                        if (rate == 60 && MathF.Abs(t - 1.1f) < dt / 2f) end = trail.Yaw;
                    }
                    True(MathF.Abs(trail.Yaw) < 0.05f, $"does not come to rest, {trail.Yaw}");
                    True(most < 3400f, $"{speed}: a jolt of {most} degrees/s2");
                }
                True(MathF.Sign(end) == MathF.Sign(speed), $"{speed}: it stops dead, {end}");
            }
        });
        test("the stabilizer takes the shake away, follows turns, and is the same at any frame rate", () =>
        {
            const float rad = MathF.PI / 180f;
            System.Numerics.Quaternion Way(float yaw, float pitch) => System.Numerics.Quaternion.CreateFromYawPitchRoll(yaw * rad, pitch * rad, 0f);
            foreach (PdaSteady how in new[] { PdaSteady.On, PdaSteady.Strong })
            foreach (float zoom in new[] { 1f, 6f })
            {
                float middle = 0f;
                foreach (int rate in new[] { 30, 60, 144 })
                {
                    var steady = new SteadyView();
                    float dt = 1f / rate, shake = 0f, bob = 0f, lag = 0f, jolt = 0f, over = 0f, before = 0f, speed = 0f, left = 0f;
                    for (int i = 0; i * dt < 14f; i++)
                    {
                        // Walking for six seconds, then a turn by 90 degrees within one, then standing still.
                        float t = i * dt, walks = t < 6f ? 1f : 0f, turn = 90f * Math.Clamp(t - 7f, 0f, 1f);
                        float yaw = turn + walks * 0.7f * MathF.Sin(t * 6.3f), pitch = walks * 0.7f * MathF.Sin(t * 12.6f), high = 1.6f + walks * 0.03f * MathF.Sin(t * 12.6f);
                        var eyes = new System.Numerics.Vector3(t * 3f, high, 0f);
                        System.Numerics.Quaternion way = Way(yaw, pitch);
                        (System.Numerics.Vector3 at, System.Numerics.Quaternion seen) = steady.Update(how, eyes, eyes + System.Numerics.Vector3.Transform(new(0f, -0.1f, 0.4f), way), way, zoom, dt);
                        float off = SteadyView.Angle(seen, way), to = SteadyView.Angle(seen, Way(0f, 0f)), now = (to - before) / dt;
                        if (t is > 2f and < 6f) (shake, bob) = (MathF.Max(shake, to), MathF.Max(bob, MathF.Abs(at.Y - 1.5f)));
                        if (t > 6f) lag = MathF.Max(lag, off);
                        if (t > 7f) (jolt, over) = (MathF.Max(jolt, MathF.Abs(now - speed)), MathF.Max(over, to));
                        if (MathF.Abs(t - 7.5f) < dt / 2f) { if (rate == 30) middle = to; else True(MathF.Abs(to - middle) < 2.5f, $"{how} {zoom}: {to} instead of {middle} at {rate}"); }
                        (before, speed, left) = (to, now, off);
                        True(System.Numerics.Vector3.Distance(at, eyes) < 0.5f, "the lens is not at the hands");
                    }
                    True(shake < (how == PdaSteady.Strong ? 0.2f : 0.35f) * MathF.Sqrt(zoom), $"{how} {zoom} at {rate}: still shakes by {shake} degrees");
                    True(bob < 0.013f, $"{how} at {rate}: goes up and down by {bob}");
                    True(lag < (how == PdaSteady.Strong ? 18f : 12f), $"{how} at {rate}: {lag} degrees behind");
                    True(over < 90.1f && left < 0.4f, $"{how} at {rate}: ends at {over}, {left} degrees off");
                    True(jolt < 45f * MathF.Max(1f, 60f / rate), $"{how} {zoom} at {rate}: a jolt of {jolt} degrees a second");
                }
            }
            var plain = new SteadyView();
            var one = new System.Numerics.Vector3(1f, 2f, 3f);
            (System.Numerics.Vector3 same, System.Numerics.Quaternion looks) = plain.Update(PdaSteady.Off, default, one, Way(40f, 10f), 1f, 0.02f);
            True(same == one && SteadyView.Angle(looks, Way(40f, 10f)) < 0.01f, "switched off it does something");
            // Switched on and off in the middle of a turn: no jump.
            float last = 0f, most = 0f;
            for (int i = 0; i < 240; i++)
            {
                float yaw = i * 0.5f;
                (_, looks) = plain.Update(i is > 60 and < 160 ? PdaSteady.On : PdaSteady.Off, default, one, Way(yaw, 0f), 1f, 1f / 60f);
                float to = SteadyView.Angle(looks, Way(0f, 0f));
                if (i > 0) most = MathF.Max(most, MathF.Abs(to - last - 0.5f));
                last = to;
            }
            True(most < 0.6f, $"it jumps by {most}");
        });
        test("the flash is a steady light for videos", () =>
        {
            True(Darkroom.Shines(PdaFlash.On, 2f, false) && !Darkroom.Shines(PdaFlash.Off, -9f, true), "on or off");
            True(!Darkroom.Shines(PdaFlash.Automatic, -1f, false) && !Darkroom.Shines(PdaFlash.Automatic, null, false) && Darkroom.Shines(PdaFlash.Automatic, -5f, false) && Darkroom.Shines(PdaFlash.Automatic, -1f, true), "automatic");
        });
        test("half numbers", () =>
        {
            foreach (float v in new[] { 0f, 0.0001f, 0.05f, 0.5f, 1f, 3.7f, 900f }) True(MathF.Abs(HalfNumber.Of(Half(v)) - v) <= v * 0.002f + 1e-7f, $"{v} is {HalfNumber.Of(Half(v))}");
            True(HalfNumber.Of(0xBC00) == -1f && float.IsNaN(HalfNumber.Of(0x7E00)) && float.IsPositiveInfinity(HalfNumber.Of(0x7C00)), "the odd ones");
        });
        test("a picture of broken numbers is told from a dark one", () =>
        {
            byte[] dark = Seen(8, 8, (_, _) => 0f), half = Seen(8, 8, (x, _) => x < 4 ? float.NaN : 0.3f), all = Seen(8, 8, (_, _) => float.PositiveInfinity);
            Same(0f, Darkroom.Broken(dark, 64)); Same(0f, Darkroom.Broken(Seen(8, 8, (_, _) => 900f), 64)); Same(0.5f, Darkroom.Broken(half, 64)); Same(1f, Darkroom.Broken(all, 64)); Same(0f, Darkroom.Broken([], 64));
        });
        test("the light around the player: sun, shade, clouds, dusk, night, rooms", () =>
        {
            float sun = Surroundings.Stops(0.7f, 0f, 1f, true, false), shade = Surroundings.Stops(0.7f, 0f, 0.6f, false, false), grey = Surroundings.Stops(0.7f, 1f, 1f, false, false), dusk = Surroundings.Stops(0f, 0f, 1f, false, false),
                night = Surroundings.Stops(-0.5f, 0f, 1f, false, false), window = Surroundings.Stops(0.7f, 0f, 0.2f, false, true), room = Surroundings.Stops(0.7f, 0f, 0f, false, true), dark = Surroundings.Stops(-0.5f, 0f, 0f, false, true);
            float[] order = [sun, shade, window, room]; for (int i = 1; i < order.Length; i++) True(order[i] < order[i - 1] - 0.3f, $"{i}: {string.Join(" ", order)}");
            True(grey < sun - 0.8f && grey > window && dusk < shade && night < dusk && dark >= room - 0.01f, $"{dusk} {night} {dark}");
            for (float s = -1f, before = -99f; s <= 1f; s += 0.01f) { float now = Surroundings.Stops(s, 0.3f, 1f, false, false); True(now >= before - 0.04f && now - before < (before < -90f ? 999f : 1.2f), $"{s}: {before} to {now}"); before = now; }
        });
        test("put away beside the gun, the whole way down is made free first", () =>
        {
            var room = new GunClearance();
            // Nothing is in the way where it is held, but on its way down there is the gun.
            GunClearance.Ball[] gun = [new(new(-0.02f, -0.30f, 0.30f), 0.04f)];
            System.Numerics.Vector3 held = new(-0.087f, -0.125f, 0.328f), size = new(0.13f, 0.08f, 0.02f);
            for (int i = 0; i < 60; i++) room.Update(gun, 1, held, System.Numerics.Quaternion.Identity, size, false, 1f, 1f / 60f);
            True(MathF.Abs(room.Now) < 0.001f, $"held it stays, {room.Now}");
            for (int i = 0; i < 30; i++) room.Update(gun, 1, held, System.Numerics.Quaternion.Identity, size, false, 1f, 1f / 60f, held with { Y = -0.44f }, System.Numerics.Quaternion.Identity);
            True(held.X + room.Now + size.X / 2f < -0.06f && room.Now >= -GunClearance.MostDown, $"to the left by {room.Now}");
        });
        test("flash: off, on, and by itself only in the dark", () =>
        {
            True(!Darkroom.Flashes(PdaFlash.Off, null) && !Darkroom.Flashes(PdaFlash.Off, -9f) && Darkroom.Flashes(PdaFlash.On, 0f), "off and on");
            True(Darkroom.Flashes(PdaFlash.Automatic, -6f) && Darkroom.Flashes(PdaFlash.Automatic, null) && !Darkroom.Flashes(PdaFlash.Automatic, -2f), "automatic");
        });
        test("a bright sky above dark ground keeps its tones", () =>
        {
            byte[] seen = Seen(48, 32, (_, y) => y >= 18 ? 0.8f : 0.04f), photo = Darkroom.Develop(seen, 48, 32)!;
            True(photo[0] is > 200 and < 250, $"the sky is {photo[0]}"); True(photo[photo.Length - 1] > 25, $"the ground is {photo[photo.Length - 1]}");
            True(Darkroom.Exposure(Seen(48, 32, (_, _) => 0.125f), 48 * 32) is { } e && MathF.Abs(e / Darkroom.Exposure(-3f) - 1f) < 0.01f, "an even picture keeps the usual exposure");
        });
        test("photos are neither black nor white, by day and by night, and stand upright", () =>
        {
            foreach (float light in new[] { 0.002f, 0.02f, 0.3f, 3f })
            {
                // Bright above, dark below. The lowest row comes first.
                byte[] photo = Darkroom.Develop(Seen(48, 32, (_, y) => light * (y >= 16 ? 2f : 0.5f)), 48, 32)!;
                True(photo[0] > photo[photo.Length - 1], $"{light} is upside down"); if (light >= 0.02f) True(photo.Average(b => (int)b) is > 60 and < 215, $"{light}: {photo.Average(b => (int)b)}");
            }
            True(Darkroom.Develop(Seen(48, 32, (_, _) => 0f), 48, 32) == null, "nothing seen at all");
            // A thermal picture is as bright as it was made: neither a cold nor a hot one is lifted or lowered.
            byte[] cold = Darkroom.Develop(Seen(48, 32, (_, y) => y >= 16 ? 0.02f : 0.9f), 48, 32, null, Darkroom.Heat)!, hot = Darkroom.Develop(Seen(48, 32, (_, y) => y >= 16 ? 0.9f : 0.9f), 48, 32, null, Darkroom.Heat)!;
            True(cold[48 * 31 * 3] == hot[48 * 31 * 3] && hot[0] is > 225 and < 255 && cold[0] < 70, $"{cold[0]} {cold[48 * 31 * 3]} {hot[0]}");
            for (float x = 0f, before = -1f; x < 4f; x += 0.01f) { float y = Darkroom.Curve(x); True(y >= before && y is >= 0f and <= 1f, $"curve at {x}"); before = y; }
        });
        test("the file is a right PNG, and never takes the place of another", () =>
        {
            const int wide = 31, high = 17;
            var photo = new byte[wide * high * 3];
            new Random(4).NextBytes(photo);
            for (int i = 0; i < photo.Length / 2; i++) photo[i] = (byte)(i / 9);
            using var file = new MemoryStream();
            Darkroom.WritePng(file, photo, wide, high);
            byte[] all = file.ToArray();
            int Read(int at) => all[at] << 24 | all[at + 1] << 16 | all[at + 2] << 8 | all[at + 3];
            Same(wide, Read(16)); Same(high, Read(20)); int length = Read(33); True(all[37] == 'I' && all[38] == 'D', "the data comes next");
            using var unpacked = new MemoryStream();
            using (var inflate = new DeflateStream(new MemoryStream(all, 43, length - 6), CompressionMode.Decompress)) inflate.CopyTo(unpacked);
            byte[] lines = unpacked.ToArray(), back = new byte[photo.Length];
            Same(high * (wide * 3 + 1), lines.Length);
            for (int y = 0; y < high; y++)
            for (int x = 0; x < wide * 3; x++)
            {
                int i = y * wide * 3 + x;
                back[i] = (byte)(lines[y * (wide * 3 + 1) + 1 + x] + (lines[y * (wide * 3 + 1)] == 2 ? y > 0 ? back[i - wide * 3] : 0 : x >= 3 ? back[i - 3] : 0));
            }
            True(back.SequenceEqual(photo), "the same points come out");
            string folder = Path.Combine(Path.GetTempPath(), "fieldterminal-" + Guid.NewGuid().ToString("N"));
            try
            {
                var when = new DateTime(2026, 12, 27, 18, 5, 33);
                Same("2026-12-27_18-05-33_Streets-of-Tarkov.png", Path.GetFileName(Darkroom.Save(photo, wide, high, folder, when, "Streets of Tarkov")));
                Same("2026-12-27_18-05-33_Streets-of-Tarkov_2.png", Path.GetFileName(Darkroom.Save(photo, wide, high, folder, when, "Streets of Tarkov")));
                Same("2026-12-27_18-05-33.png", Darkroom.Name(when, "/:*?"));
            }
            finally { Directory.Delete(folder, true); }
        });
        test("the player's colours are in the picture, and it is crisp without rims", () =>
        {
            const int wide = 1000, high = 640;
            var seen = new byte[wide * high * 4]; var made = new byte[wide * high * 3 / 2];
            uint Point(int red, int green, int blue) => (uint)(red | green << 11 | blue << 22);
            void Fill(Func<int, int, uint> of) { for (int y = 0; y < high; y++) for (int x = 0; x < wide; x++) { uint p = of(x, y); for (int k = 0; k < 4; k++) seen[(y * wide + x) * 4 + k] = (byte)(p >> 8 * k); } }
            unsafe void Make(FilmColours with) { fixed (byte* to = made) with.ToNv12(seen, to, wide, high); }
            int Colour(int k) => made[wide * high + (high / 4) * wide + wide / 2 / 2 * 2 + k];
            Fill((_, _) => Point(900, 800, 380)); Make(new FilmColours());
            True(made.Take(wide * high).Distinct().Count() == 1, "even stays even, in all parts"); int red = Colour(1), light = made[0]; True(red > 135, $"red {red}");
            Make(new FilmColours(new PictureLook(1f, 0f))); Same(128, Colour(0)); Same(128, Colour(1)); Same(light, (int)made[0]);
            Make(new FilmColours(new PictureLook(1f, 1.5f))); True(Math.Abs(Colour(1) - 128 - 1.5 * (red - 128)) <= 1.5, "half as much again");
            Make(new FilmColours(new PictureLook(1.2f, 1f))); True(made[0] > light, "brighter");
            Fill((x, _) => x < 500 ? Point(800, 800, 400) : Point(860, 860, 430)); Make(new FilmColours());
            True(made[300] < made[700] && made[499] < made[300] && made[500] > made[700] && made[300] - made[499] <= 12 && made[500] - made[700] <= 12, $"{made[300]} {made[499]} {made[500]} {made[700]}");
            Same(1f, PictureLook.Of(1f, 1f, 0f).Saturation); True(PictureLook.Of(float.NaN, 99f, -4f).IsPlain, "nonsense changes nothing"); True(PictureLook.Of(1f, 1.15f, 0.16f).Saturation is > 1.15f and < 1.3f, "both together");
            byte[] half = Seen(48, 32, (x, _) => x < 24 ? 0.3f : 0.5f), plain = Darkroom.Develop(half, 48, 32)!, crisp = Darkroom.Sharpened(plain, 48, 32);
            int At(byte[] p, int x) => p[(10 * 48 + x) * 3]; True(At(crisp, 23) < At(plain, 23) && At(crisp, 24) > At(plain, 24) && At(crisp, 5) == At(plain, 5), "a photo too");
        });
        test("a film with sound: an MP4 that ends by itself", () =>
        {
            string? keep = Environment.GetEnvironmentVariable("FT_FILM");
            string folder = keep ?? Path.Combine(Path.GetTempPath(), "fieldterminal-" + Guid.NewGuid().ToString("N"));
            const int wide = 800, high = 600;
            try
            {
                string path = Path.Combine(folder, "film.mp4");
                var film = new FilmMaker(path, wide, high, 60);
                film.Began = FilmMaker.Now;
                uint Small(float v, int fine) { if (v < 6.2E-05f) return 0; int power = (int)MathF.Floor(MathF.Log(v) / MathF.Log(2f)); return (uint)(power + 15 << fine | (int)((v / MathF.Pow(2f, power) - 1f) * (1 << fine))); }
                byte[] Room() { byte[]? room; while ((room = film.Room()) == null) { True(film.Error == null, $"{film.Error}"); Thread.Sleep(1); } return room; }
                for (int i = 0; i < 60; i++)
                {
                    if (i % 10 == 7) continue; // the game was late
                    byte[] room = Room();
                    for (int y = 0, to = 0; y < high; y++)
                    for (int x = 0; x < wide; x++)
                    {
                        bool ball = (x - 100 - i * 10) * (x - 100 - i * 10) + (y - 450) * (y - 450) < 2500;
                        uint point = ball ? Small(1.2f, 6) | Small(0.05f, 6) << 11 | Small(0.02f, 5) << 22 : Small(x / 800f, 6) | Small(y / 600f, 6) << 11 | Small(0.2f, 5) << 22;
                        for (int k = 0; k < 4; k++) room[to++] = (byte)(point >> 8 * k);
                    }
                    film.Add(i);
                }
                Room();
                film.Add(FilmMaker.Longest * 60);
                True(film.IsFull && film.Room() == null, "longer than it may get");
                film.End();
                film.Wait(20000);
                True(film.IsOver && film.Error == null, $"it ends well, {film.Error}");
                Same(54, film.Pictures);
                byte[] file = File.ReadAllBytes(path);
                bool Has(string word) { byte[] w = System.Text.Encoding.ASCII.GetBytes(word); for (int i = 0; i + 4 <= file.Length; i++) if (file[i] == w[0] && file[i + 1] == w[1] && file[i + 2] == w[2] && file[i + 3] == w[3]) return true; return false; }
                True(Has("ftyp") && Has("moov") && Has("avc1"), "a whole file");
                Same(film.Silent == null, Has("mp4a"));
                // Nothing was filmed, so there is no file either.
                string none = Path.Combine(folder, "none.mp4");
                var empty = new FilmMaker(none, wide, high, 60); empty.End(); empty.Wait(20000);
                True(empty.IsOver && !File.Exists(none), $"no empty file, {empty.Error}");
                File.WriteAllText(none, "x"); bool refused = false; try { _ = new FilmMaker(none, wide, high, 60); } catch (IOException) { refused = true; }
                True(refused && File.ReadAllText(none) == "x", "another file is left alone");
                // Where Windows cannot do it, it is an AVI.
                var told = new List<string>();
                Directory.CreateDirectory(Path.Combine(folder, "blocked.mp4"));
                FilmMaker other = FilmMaker.Make(kind => Path.Combine(folder, "blocked" + kind), wide, high, 60, told.Add); other.End(); other.Wait(20000);
                True(other.Path.EndsWith("blocked.avi") && other.IsOver && told.Count == 1, $"the other way: {other.Path}, {other.IsOver}, {other.Error?.Message}, {string.Join(" | ", told)}");
            }
            finally { if (keep == null) Directory.Delete(folder, true); }
        });
        test("a film: the pace, the order and the file", () =>
        {
            foreach (int rate in new[] { 60, 90, 120 })
            foreach (int frames in new[] { 47, 144, 240 })
            {
                var pace = new FilmPace(rate);
                long before = -1;
                int kept = 0;
                for (int i = 0; i < frames * 10; i++) if (pace.At(100.0 + i / (double)frames) is { } at) { True(at > before, "never back"); before = at; kept++; }
                True(Math.Abs(before - 10 * rate) <= rate / frames + 2, $"ten seconds are {before} places at {rate}");
                True(kept >= 10 * Math.Min(rate, frames) * 0.97f, $"{kept} pictures at {rate} from {frames}");
            }
            string? keep = Environment.GetEnvironmentVariable("FT_FILM");
            string folder = keep ?? Path.Combine(Path.GetTempPath(), "fieldterminal-" + Guid.NewGuid().ToString("N"));
            const int wide = 800, high = 600;
            try
            {
                string path = Path.Combine(folder, "film.avi");
                var film = new FilmMaker(path, wide, high, 60);
                uint Small(float v, int fine) { if (v < 6.2E-05f) return 0; int power = (int)MathF.Floor(MathF.Log(v) / MathF.Log(2f)); return (uint)(power + 15 << fine | (int)((v / MathF.Pow(2f, power) - 1f) * (1 << fine))); }
                int given = 0;
                for (int i = 0; i < 60; i++)
                {
                    if (i % 10 == 7) continue; // the game was late
                    byte[]? room;
                    while ((room = film.Room()) == null) Thread.Sleep(1);
                    for (int y = 0, to = 0; y < high; y++)
                    for (int x = 0; x < wide; x++)
                    {
                        bool ball = (x - 100 - i * 10) * (x - 100 - i * 10) + (y - 450) * (y - 450) < 2500; // high up, it goes to the right
                        float r = ball ? 1.2f : x / 800f, g = ball ? 0.05f : y / 600f, b = ball ? 0.02f : 0.2f;
                        uint point = Small(r, 6) | Small(g, 6) << 11 | Small(b, 5) << 22;
                        for (int k = 0; k < 4; k++) room[to++] = (byte)(point >> 8 * k);
                    }
                    film.Add(i);
                    given++;
                }
                var waited = System.Diagnostics.Stopwatch.StartNew();
                film.Wait(300); // not ended yet, so nothing comes
                True(waited.ElapsedMilliseconds is >= 280 and < 550, $"one wait for all of them together, not one for each: {waited.ElapsedMilliseconds} ms");
                film.End();
                film.Wait(20000);
                True(film.IsOver && film.Error == null, $"it ends well, {film.Error}");
                Same(given, film.Pictures);
                byte[] file = File.ReadAllBytes(path);
                int At(int i) => BitConverter.ToInt32(file, i);
                string Word(int i) => System.Text.Encoding.ASCII.GetString(file, i, 4);
                Same(file.Length - 8, At(4));
                Same(60, At(48));
                int movie = 12 + 8 + At(16);
                True(Word(movie) == "LIST" && Word(movie + 8) == "movi", "the pictures are where they belong");
                int list = movie + 8 + At(movie + 4);
                True(Word(list) == "idx1" && At(list + 4) == 60 * 16, "the list");
                for (int i = 0; i < 60; i++)
                {
                    int entry = list + 8 + i * 16, at = movie + 8 + At(entry + 8), length = At(entry + 12);
                    True(Word(at) == "00dc" && At(at + 4) == length, $"picture {i}");
                    if (i % 10 == 7) Same(0, length); else True(file[at + 8] == 0xFF && file[at + 9] == 0xD8 && file[at + 6 + length] == 0xFF && file[at + 7 + length] == 0xD9, $"picture {i} is whole");
                }
            }
            finally { if (keep == null && Directory.Exists(folder)) Directory.Delete(folder, true); }
        });
    }
}
