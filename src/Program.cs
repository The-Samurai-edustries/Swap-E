namespace SwapE;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Headless self-test: Swap-E.exe --selftest <character> <modname> <sound file>
        if (args.Length >= 1 && args[0] == "--selftest") { Environment.Exit(SelfTest.Run(args.Skip(1).ToArray())); return; }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

static class SelfTest
{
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
            var p = Project.Load(mod); p.Character = ch; p.Replacements.Clear();
            p.TimelessFilter = !(a.Length > 3 && a[3] == "nofilter");
            L("timeless filter: " + p.TimelessFilter);
            var first = map.Lines.First(l => l.Uses.Count > 1);
            if (snd != null) { var r = p.Assign(s, first, snd, L); L($"assigned {first.Key}: samples {r.Samples} trimmed {r.Trimmed}"); }
            p.MakeSilent(map.Lines.Last());
            L("banks built: " + Builder.Build(s, p, map, Labels.Load(ch), L));
            return 0;
        }
        catch (Exception ex) { L("FAIL: " + ex); return 1; }
    }
}
