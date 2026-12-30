namespace SwapE;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Headless self-test: Swap-E.exe --selftest <character> <modname> <sound file> [filter|nofilter] [all]
        if (args.Length >= 1 && args[0] == "--selftest") { Environment.Exit(SelfTest.Run(args.Skip(1).ToArray())); return; }
        // Headless check of the cutscene side: Swap-E.exe --selftest-cutscenes <sound file>
        if (args.Length >= 2 && args[0] == "--selftest-cutscenes") { Environment.Exit(CutTest.Run(args[1])); return; }
        // Headless: Swap-E.exe --rematch <modname>   redo loudness matching for every line of that mod (log in selftest.log)
        if (args.Length >= 2 && args[0] == "--rematch") { Environment.Exit(SelfTest.Rematch(args[1])); return; }
        // Headless: Swap-E.exe --build <modname>   build that mod and put it in OpenKH (like buttons 2 + 3)
        if (args.Length >= 2 && args[0] == "--build") { Environment.Exit(SelfTest.BuildInstall(args[1])); return; }
        ApplicationConfiguration.Initialize();
        if (args.Length >= 2 && args[0] == "--shot")
        {
            Application.Run(new MainForm { ShotPath = args[1], ShotScene = args.Length > 3 ? args[2] : null, ShotLine = args.Length > 3 ? args[3] : null, ShotSearch = args.Length > 4 ? args[4] : null,
                StartPosition = FormStartPosition.Manual, Location = new Point(-10000, 0), ShowInTaskbar = false });
            return;
        }
        Application.Run(new MainForm());
    }
}

static class SelfTest
{
    public static int BuildInstall(string mod)
    {
        var log = new StreamWriter(Path.Combine(App.Root, "selftest.log")) { AutoFlush = true };
        try
        {
            var s = Settings.Load(); s.AutoDetect();
            var p = Project.Load(mod); var map = VoiceMap.Load(p.Character) ?? throw new Exception("no map for " + p.Character);
            log.WriteLine("banks built: " + Builder.Build(s, p, map, Labels.Load(p.Character), log.WriteLine));
            log.WriteLine("installed: " + Builder.Install(s, p));
            return 0;
        }
        catch (Exception ex) { log.WriteLine("FAIL: " + ex); return 1; }
    }

    public static int Rematch(string mod)
    {
        var log = new StreamWriter(Path.Combine(App.Root, "selftest.log")) { AutoFlush = true };
        try
        {
            var s = Settings.Load(); s.AutoDetect();
            var p = Project.Load(mod); var map = VoiceMap.Load(p.Character) ?? throw new Exception("no map for " + p.Character);
            foreach (var l in map.Lines.Where(l => p.Replacements.ContainsKey(l.Key)))
            {
                bool ok = p.Rematch(s, l, log.WriteLine);
                var r = p.Replacements[l.Key];
                log.WriteLine(r.Silent ? $"{l.Key}: silent" : ok ? $"{l.Key}: gain {r.GainDb:+0.0;-0.0} dB" : $"{l.Key}: FAILED (no raw clip, source gone)");
            }
            return 0;
        }
        catch (Exception ex) { log.WriteLine("FAIL: " + ex); return 1; }
    }

    public static int Run(string[] a)
    {
        var log = new StreamWriter(Path.Combine(App.Root, "selftest.log")) { AutoFlush = true };
        void L(string s) { log.WriteLine(s); }
        try
        {
            string ch = a.Length > 0 ? a[0] : "sora", mod = a.Length > 1 ? a[1] : "selftest", snd = a.Length > 2 ? a[2] : null;
            var s = Settings.Load(); s.AutoDetect();
            L("extracted: " + Extractor.Extract(s, ch, L));
            var map = Analyzer.Analyze(ch, L);
            foreach (var l in map.Lines.Where(l => l.Uses.Any(u => u.World == "tt0") && l.Uses.Any(u => u.World == "wi0")).Take(4))
            {
                var tt = l.Uses.First(u => u.World == "tt0"); var wi = l.Uses.First(u => u.World == "wi0");
                var clean = Wav.Read(VoiceMap.ClipPath(ch, "tt0", tt.Slot)); var real = Wav.Read(VoiceMap.ClipPath(ch, "wi0", wi.Slot));
                var ours = Timeless.Apply(clean);
                double sig = 0, err = 0, raw = 0;
                for (int i = 0; i < Math.Min(ours.Length, real.Length); i++)
                { sig += (double)real[i] * real[i]; err += Math.Pow(real[i] - ours[i], 2); raw += Math.Pow(real[i] - clean[i], 2); }
                L($"timeless check {l.Key}: ours vs real {10 * Math.Log10(sig / err):0.0} dB (unfiltered would be {10 * Math.Log10(sig / raw):0.0} dB)");
            }
            var p = Project.Load(mod); p.Character = ch; p.MatchLoudness = true; p.Replacements.Clear();
            p.TimelessFilter = !(a.Length > 3 && a[3] == "nofilter");
            L("timeless filter: " + p.TimelessFilter);
            // A line shared by several worlds if there is one (Sora); characters with one bank (Riku: eh0 only) take the first.
            var first = map.Lines.FirstOrDefault(l => l.Uses.Count > 1) ?? map.Lines.First();
            // 5th arg "all": put the sound on every line (an in-game test you can't miss), no silent line.
            bool all = a.Length > 4 && a[4] == "all";
            if (snd != null)
                foreach (var line in all ? map.Lines : new List<Line> { first })
                {
                    var r = p.Assign(s, line, snd, L);
                    double o = Loudness.GatedRmsDb(Wav.Read(VoiceMap.ClipPath(ch, line.RefWorld, line.RefSlot)));
                    double n = Loudness.GatedRmsDb(Wav.Read(p.ProcessedPath(line.Key)));
                    L($"assigned {line.Key}: samples {r.Samples} trimmed {r.Trimmed}; loudness original {o:0.0} dB, new {n:0.0} dB (gain {r.GainDb:+0.0;-0.0})");
                }
            if (!all) p.MakeSilent(map.Lines.Last());
            L("banks built: " + Builder.Build(s, p, map, Labels.Load(ch), L));
            return 0;
        }
        catch (Exception ex) { L("FAIL: " + ex); return 1; }
    }
}
