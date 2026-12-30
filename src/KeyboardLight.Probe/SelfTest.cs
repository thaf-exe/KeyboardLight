using System.Numerics;
using KeyboardLight.Core;

static class SelfTest
{
    static int _failed;

    /// <summary>Runs the real engine for a few seconds and reads the keyboard back through a second handle.</summary>
    public static int RunEngine()
    {
        var red = new Rgb(255, 0, 0);
        var s = new Settings { Active = "solid" };
        s.Looks["solid"] = new Look("#FF0000", "#000000", "#000000");
        using var reader = SpectrumDevice.Open();
        var codes = Layout.Keys.Select(k => k.Code).ToArray();
        bool Shows(Rgb c)
        {
            // The reply slot keeps the engine's last answer until it sends another frame, up to a second later.
            Dictionary<ushort, Rgb>? now = null;
            for (var i = 0; now is null; i++)
                try { now = reader.ReadColors(); } catch (IOException) when (i < 20) { }
            return codes.All(k => now.GetValueOrDefault(k) == c);
        }

        using (var engine = new Engine())
        {
            engine.Apply(s);
            engine.Start();
            Thread.Sleep(1200);
            Check("engine connects", engine.Connected, engine.Problem ?? "");
            Check("keyboard shows the effect", Shows(red));
            s.LightsOn = false; engine.Apply(s); Thread.Sleep(700);
            Check("lights off", Shows(Rgb.Black));
            s.LightsOn = true; s.Brightness = 0.5; engine.Apply(s); Thread.Sleep(700);
            Check("half brightness", Shows(new Rgb(128, 0, 0)));
            s.Brightness = 1; engine.Reconnect(); engine.Apply(s); Thread.Sleep(1200);
            Check("recovers after reconnect", engine.Connected && Shows(red));
            reader.SetDirectMode(false, reader.GetProfile()); Thread.Sleep(200); engine.Reconnect(); Thread.Sleep(1200);
            Check("recovers when direct mode is lost, as after sleep", Shows(red));
            var home = reader.GetProfile();
            reader.SwitchProfile(home == 1 ? 2 : 1); Thread.Sleep(1000);
            Check("takes the lights back after Fn+Space", Shows(red));
            reader.SwitchProfile(home); Thread.Sleep(1000);
            Check("and again when switching back", reader.GetProfile() == home && Shows(red));
            var wrong = 0;
            var dropped = false;
            for (var i = 0; i < 400; i++)
            {
                if (reader.TryGetProfile() is { } answer && answer != home) wrong++;
                dropped |= !engine.Connected;
            }
            Check("two programs at once: no wrong answers, no dropout", wrong == 0 && !dropped);
            // Rapid switching, as when holding an arrow key in the list.
            foreach (var x in Enumerable.Range(0, 5).SelectMany(_ => EffectCatalog.All)) { s.Active = x.Id; engine.Apply(s); Thread.Sleep(20); }
            s.Active = "solid"; engine.Apply(s); Thread.Sleep(900);
            Check("settles after rapid switching", engine.Connected && Shows(red));
        }
        Thread.Sleep(300);
        Check("lights are handed back on exit", !Shows(red));
        Console.WriteLine(_failed == 0 ? "all passed" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    static void Check(string name, bool ok, string detail = "")
    {
        if (!ok) _failed++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name} {detail}");
    }

    public static int Run()
    {
        var keys = Layout.Keys;
        Check("layout codes are unique", keys.Select(k => k.Code).Distinct().Count() == keys.Count, $"({keys.Count})");
        Check("layout fits one report", keys.Count <= SpectrumDevice.MaxLeds);
        var overlap = from a in keys from b in keys
                      where a.Code < b.Code && a.X + a.W > b.X + .01 && b.X + b.W > a.X + .01 && a.Y + a.H > b.Y + .01 && b.Y + b.H > a.Y + .01
                      select $"{a.Label}/{b.Label}";
        Check("no overlapping keys", !overlap.Any(), string.Join(' ', overlap));

        Check("effect ids are unique", EffectCatalog.All.Select(e => e.Id).Distinct().Count() == EffectCatalog.All.Count);
        foreach (var info in EffectCatalog.All)
        {
            var effect = info.Create();
            var name = info.Name;
            var palette = info.Default.ToPalette();
            var o = new Vector3[keys.Count];
            var finite = true;
            var peak = new float[keys.Count];
            double lit = 0, change = 0;
            var before = new Vector3[keys.Count];
            const int frames = 40 * 120;
            for (var f = 0; f < frames; f++)
            {
                effect.Render(f / 40.0, 1 / 40.0, palette, o);
                for (var i = 0; i < o.Length; i++)
                {
                    finite &= float.IsFinite(o[i].X + o[i].Y + o[i].Z) && o[i].X >= 0 && o[i].Y >= 0 && o[i].Z >= 0;
                    peak[i] = Math.Max(peak[i], o[i].Length());
                    lit += Math.Min(1, o[i].Length()) / (frames * o.Length);
                    change += (o[i] - before[i]).Length();
                }
                o.CopyTo(before, 0);
            }
            Check(name, finite && peak.Max() > 0.5 && lit > 0.01 && (name == "Solid" || change > 100),
                $"average light {lit:P0}, keys that light up {peak.Count(v => v > 0.2)}/{keys.Count}");
        }

        foreach (var info in EffectCatalog.All.Where(e => e.Uses != Slots.None))
        {
            var good = info.Presets.Count >= 6 && info.Presets.Select(x => x.Name).Distinct().Count() == info.Presets.Count
                && info.Presets.Select(x => (x.Main, x.Accent, x.Background)).Distinct().Count() == info.Presets.Count;
            foreach (var x in info.Presets)
            {
                // Same text form as the color picker writes, so a chosen preset is recognised again.
                good &= new[] { x.Main, x.Accent, x.Background }.All(c => Colors.TryParse(c, out var v) && Colors.ToHex(v) == c);
                var effect = info.Create();
                var o = new Vector3[keys.Count];
                var peak = 0f;
                for (var f = 0; f < 400; f++) { effect.Render(f / 40.0, 1 / 40.0, new Look(x.Main, x.Accent, x.Background).ToPalette(), o); peak = Math.Max(peak, o.Max(c => c.Length())); }
                good &= peak > 0.5;
            }
            Check($"{info.Name} presets", good, $"({info.Presets.Count})");
        }

        // Ambient themes must never flash or jump: no key may change much between two frames.
        foreach (var id in new[] { "moonrise", "nebula", "fireflies", "snowfall", "blossom", "silk", "pearl", "lava-lamp", "sunset", "candlelight" })
        {
            var info = EffectCatalog.Find(id)!;
            var effect = info.Create();
            Vector3[] o = new Vector3[keys.Count], last = new Vector3[keys.Count];
            var jump = 0f;
            for (var f = 0; f < 40 * 180; f++)
            {
                effect.Render(f / 40.0, 1 / 40.0, info.Default.ToPalette(), o);
                for (var i = 0; i < o.Length; i++)
                {
                    var c = Vector3.Clamp(o[i], Vector3.Zero, Vector3.One);
                    if (f > 0) jump = Math.Max(jump, (c - last[i]).Length());
                    last[i] = c;
                }
            }
            Check($"{info.Name} moves smoothly", jump < 0.12, $"(largest step {jump:P0})");
        }

        // Weeks of uptime, long pauses and the slowest and fastest speeds.
        foreach (var info in EffectCatalog.All)
        {
            var effect = info.Create();
            var o = new Vector3[keys.Count];
            var fine = true;
            foreach (var (t0, dt) in new[] { (0.0, 0.0), (0.0, 0.0025), (100.0, 0.3), (5e6, 0.075) })
                for (var f = 0; f < 2000; f++)
                {
                    effect.Render(t0 + f * dt, dt, info.Default.ToPalette(), o);
                    fine &= o.All(c => float.IsFinite(c.X + c.Y + c.Z));
                }
            Check($"{info.Name} at extremes", fine);
        }

        var style = new KeyStyle("#FF0000", 200, 300, 100);
        Check("timing", style.LevelAt(99) == 0 && style.LevelAt(100) == 1 && style.LevelAt(299) == 1 && style.LevelAt(300) == 0 && style.LevelAt(600) == 1);
        Check("always on", new KeyStyle("#FF0000").LevelAt(12345) == 1);

        var folder = Directory.CreateTempSubdirectory("kbl").FullName;
        var path = Path.Combine(folder, "settings.json");
        var s = new Settings { Brightness = 0.5 };
        var design = new Design { Name = "Test" };
        design.Keys[0x6D] = style;
        s.Designs.Add(design);
        s.Active = design.Id;
        s.Looks["rain"] = new Look("#112233", "#445566", "#000000", 2);
        s.Save(path);
        var back = Settings.Load(path);
        Check("settings round trip", back.Active == design.Id && back.Brightness == 0.5 && back.FindDesign(design.Id)!.Keys[0x6D] == style && back.Looks["rain"].Speed == 2);
        Check("duplicate names get a number", back.NewDesignName("Test") == "Test 2");
        Check("copy is independent", design.Copy("x") is var copy && copy.Keys.Remove(0x6D) && design.Keys.Count == 1 && copy.Id != design.Id);
        File.WriteAllText(path, "{\"Active\":\"gone\",\"Brightness\":99,\"Looks\":null,\"Designs\":[null],\"Effect\":\"old pilot field\"}");
        var odd = Settings.Load(path);
        Check("odd values are repaired", odd.Active == EffectCatalog.All[0].Id && odd.Brightness == 1 && odd.Looks.Count == 0 && odd.Designs.Count == 0);
        File.WriteAllText(path, "{ broken");
        foreach (var bad in new[] { "", "null", "[]", "{\"Designs\":3}", "{\"Designs\":[{\"Keys\":{\"abc\":null}}]}" })
        {
            File.WriteAllText(path, bad);
            Check($"loads {(bad == "" ? "an empty file" : bad)}", Settings.Load(path).Active != "");
        }
        File.WriteAllText(path, "{\"Active\":null,\"Designs\":[{\"Id\":\"rain\",\"Name\":null},{\"Id\":\"a\"},{\"Id\":\"a\",\"Keys\":{\"1\":null,\"2\":{\"Color\":null},\"3\":{\"Color\":\"#00FF00\",\"OnMs\":-5,\"OffMs\":9}}}]}");
        odd = Settings.Load(path);
        Check("broken designs are repaired", odd.Designs.Count == 3 && odd.Designs.Select(d => d.Id).Distinct().Count() == 3 && odd.Designs[0].Id != "rain" && odd.Designs[0].Name == "Untitled" && odd.Designs[2].Keys.Count == 1);
        new CustomEffect(odd.Designs[2].Keys).Render(1, 0.02, default, new Vector3[keys.Count]);

        var bak = Path.Combine(folder, "b.json");
        s.Save(bak); s.Brightness = 0.7; s.Save(bak);
        File.WriteAllText(bak, "\0\0\0");
        Check("damaged file falls back to the previous save", Settings.Load(bak).Designs.Count == 1);
        Check("and the backup survives until the next save", Settings.Load(bak).Designs.Count == 1 && File.Exists(bak + ".damaged"));
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var refused = false;
            try { Settings.Load(path); } catch (IOException) { refused = true; }
            Check("a locked file is never replaced by defaults", refused);
        }
        var held = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Task.Delay(300).ContinueWith(_ => held.Dispose());
        Check("a briefly locked file still loads", Settings.Load(path).Designs.Count == 3);
        File.WriteAllText(path, "{ broken");
        Check("damaged settings are kept", Settings.Load(path).Designs.Count == 0 && File.Exists(path + ".damaged"));
        Directory.Delete(folder, true);

        Console.WriteLine(_failed == 0 ? "all passed" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }
}
