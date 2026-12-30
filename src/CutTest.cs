namespace SwapE;

/// Headless check of the cutscene side: Swap-E.exe --selftest-cutscenes <sound file>. Log in selftest.log. Touches only the cache and
/// a "selftest" cutscene mod; nothing goes into OpenKH.
static class CutTest
{
    public static int Run(string sound)
    {
        using var log = new StreamWriter(Path.Combine(App.Root, "selftest.log")) { AutoFlush = true };
        int bad = 0;
        void L(string s) => log.WriteLine(s);
        void Check(bool ok, string what) { L((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }
        try
        {
            var s = Settings.Load(); s.AutoDetect();
            var ix = CutReader.Build(s, L);
            var lines = ix.Scenes.SelectMany(x => x.Lines).ToList();
            Check(ix.Scenes.Count == 560, $"scenes {ix.Scenes.Count} (560)");
            Check(ix.Scenes.Count(x => x.Title.StartsWith("Scene ")) < 60, $"scenes without a title: {ix.Scenes.Count(x => x.Title.StartsWith("Scene "))}");
            Check(lines.Count(l => l.Text != null) > 5400, $"cues with a subtitle: {lines.Count(l => l.Text != null)} of {lines.Count}");
            var sc = ix.Scenes.First(x => x.Key == "tt02_102");
            Check(sc.Title == "The Stolen Something", "title: " + sc.Title);
            Check(sc.Lines[0].Id == "tt10201hi" && sc.Lines[0].Who == "Hayner" && sc.Lines[0].Text == "Man, doesn't that tick you off?", $"first line: {sc.Lines[0].Who}: {sc.Lines[0].Text}");
            L("codes without a name: " + string.Join(" ", lines.Where(l => l.Who.Length <= 2).GroupBy(l => l.Who).Select(g => g.Key + "x" + g.Count())));
            var missing = CutVoice.Fetch(s, sc.Lines.Select(l => l.Id), L);
            Check(missing.Count == 0, "scene voices fetched, missing: " + string.Join(" ", missing));

            // The encoder: the game's own clip, a short one and a longer one must survive a round trip.
            foreach (var id in new[] { "tt10201hi", "tt10204hi", "tt10221rs" }) RoundTrip(id, Wav.Read(CutVoice.WavPath(id)), "own clip");
            RoundTrip("tt10221rs", Wav.Read(CutVoice.WavPath("tt10201hi")), "longer than the original");
            void RoundTrip(string id, short[] pcm, string what)
            {
                var o = File.ReadAllBytes(CutVoice.ScdPath(id)); var d = CutVoice.Pack(o, pcm);
                var f = Path.Combine(CutIndex.Dir, "test.scd"); File.WriteAllBytes(f, d);
                App.Run(App.Tool("vgmstream", "vgmstream-cli.exe"), $"-i -o \"{f}.wav\" \"{f}\"", CutIndex.Dir, L);
                var b = Wav.Read(f + ".wav"); double sig = 1, err = 1;
                for (int i = 0; i < pcm.Length; i++) { sig += (double)pcm[i] * pcm[i]; err += Math.Pow(b[i] - pcm[i], 2); }
                double snr = 10 * Math.Log10(sig / err);
                Check(b.Length >= pcm.Length && d.Length >= o.Length && snr > 25, $"encoder, {what} ({id}): {snr:0.0} dB clean, {d.Length} bytes (original {o.Length})");
                File.Delete(f); File.Delete(f + ".wav");
            }

            // A long recording (the test sound played over and over) on a tight line, all three ways.
            var p = CutProject.Load("selftest"); p.MatchLoudness = true; p.Swaps.Clear();
            var tight = "tt10210hi"; double room = CutProject.Room(ix, tight);
            var r = p.Assign(s, ix, "tt10201hi", sound, L); Check(r.Speed == 1 && r.Seconds > 0.1, $"short sound: {r.Seconds:0.00} s, gain {r.GainDb:+0.0;-0.0} dB");
            var once = Wav.Read(p.RawPath("tt10201hi")); var many = Enumerable.Range(0, (int)(room * 1.4 * App.Rate / once.Length) + 1).SelectMany(_ => once).ToArray();
            var longWav = Path.Combine(CutIndex.Dir, "long test.wav"); Wav.Write(longWav, many);
            r = p.Assign(s, ix, tight, longWav, L); Check(r.Seconds > room, $"full length: {r.Seconds:0.00} s in {room:0.00} s of room");
            r.Fit = "squeeze"; p.Finish(s, ix, tight, L); Check(r.Speed > 1.2 && r.Seconds <= room + 0.01 && r.Seconds > room - 0.15, $"squeezed: {r.Seconds:0.00} s, {r.Speed:0.00}x");
            r.Fit = "trim"; p.Finish(s, ix, tight, L); Check(r.Speed == 1 && Math.Abs(r.Seconds - room) < 0.02, $"trimmed: {r.Seconds:0.00} s");
            r.Fit = "full"; p.Finish(s, ix, tight, L); Check(r.Seconds > room, $"back to full length: {r.Seconds:0.00} s");
            double lo = Loudness.GatedRmsDb(Wav.Read(CutVoice.WavPath(tight))), ln = Loudness.GatedRmsDb(Wav.Read(p.NewPath(tight)));
            Check(Math.Abs(lo - ln) < 2.5, $"loudness: original {lo:0.0} dB, new {ln:0.0} dB");
            p.MakeSilent("tt10202pz");
            var prev = Wav.Read(p.Preview(sc, out _)); Check(prev.Length > 60 * App.Rate, $"whole scene: {prev.Length / App.Rate} s");
            Check(p.Build(s, ix, L) == 3 && File.ReadAllText(Path.Combine(p.OutDir, "mod.yml")).Contains("voice/us/event/tt10210hi.win32.scd"), "mod built with 3 lines");
            File.Delete(longWav);
            L(bad == 0 ? "ALL OK" : bad + " FAILED");
            return bad == 0 ? 0 : 1;
        }
        catch (Exception ex) { L("FAIL: " + ex); return 1; }
    }
}
