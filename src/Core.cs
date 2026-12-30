using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SwapE;

// ---------- settings ----------
public class Settings
{
    public string GamePath { get; set; } = "";
    public string IdxImgPath { get; set; } = "";
    public string FfmpegPath { get; set; } = "";
    public string Author { get; set; } = "Swap-E";
    /// null = not asked yet (Swap-E asks once), true/false = the answer. Only ever asks GitHub for the newest version.
    public bool? CheckUpdates { get; set; }

    static string FilePath => Path.Combine(App.Root, "settings.json");
    string saved;          // what's in the file, so an unchanged Save doesn't touch it
    bool unread;           // the file was there but stayed busy: never write blanks over it

    // Two Swap-Es opened at once used to trip over this file (crash window, 2026-12-29): wait a moment for the other one, then carry on.
    static bool Retry(Action a)
    {
        for (int i = 0; ; i++)
            try { a(); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (i == 9) return false; Thread.Sleep(50); }
    }
    public static Settings Load()
    {
        string text = null; Settings s = null;
        bool ok = Retry(() =>
        {
            if (!File.Exists(FilePath)) return;
            using var r = new StreamReader(new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            text = r.ReadToEnd();
        });
        try { if (text != null) s = JsonSerializer.Deserialize<Settings>(text); } catch (JsonException) { }
        s ??= new Settings();
        s.saved = text; s.unread = !ok;
        return s;
    }
    /// False = the file stayed busy and nothing was saved. Written next to it and swapped in, so nobody ever reads half a file.
    public bool Save(bool force = false)
    {
        var text = JsonSerializer.Serialize(this, App.Json);
        if (text == saved) return true;
        if (unread && !force) return false;
        var tmp = FilePath + "." + Environment.ProcessId + ".tmp";
        bool ok = Retry(() => { File.WriteAllText(tmp, text); File.Move(tmp, FilePath, true); });
        if (ok) { saved = text; unread = false; } else try { File.Delete(tmp); } catch { }
        return ok;
    }

    /// Fill in anything empty by looking in the usual places.
    public void AutoDetect()
    {
        if (!IsGame(GamePath))
        {
            foreach (var lib in SteamLibraries())
            {
                var p = Path.Combine(lib, "steamapps", "common", "KINGDOM HEARTS -HD 1.5+2.5 ReMIX-");
                if (IsGame(p)) { GamePath = p; break; }
            }
        }
        if (!File.Exists(FfmpegPath))
        {
            var cands = new[] {
                Path.Combine(App.Root, "tools", "ffmpeg.exe"),
                Path.Combine(App.Root, "..", "_RE Tools", "ffmpeg-9.0.2-essentials_build", "bin", "ffmpeg.exe"),
            };
            FfmpegPath = cands.Select(Path.GetFullPath).FirstOrDefault(File.Exists) ?? FindOnPath("ffmpeg.exe") ?? "";
        }
    }

    public static bool IsGame(string p) => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "Image"));

    static IEnumerable<string> SteamLibraries()
    {
        var vdf = @"C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf";
        var list = new List<string>();
        if (File.Exists(vdf))
            foreach (var line in File.ReadAllLines(vdf))
            {
                var t = line.Trim();
                if (t.StartsWith("\"path\""))
                    list.Add(t.Substring(6).Trim().Trim('"').Replace(@"\\", @"\"));
            }
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
            list.Add(Path.Combine(d.RootDirectory.FullName, "SteamLibrary"));
        return list.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    static string FindOnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
            .Select(d => { try { return Path.Combine(d.Trim(), exe); } catch { return ""; } })
            .FirstOrDefault(File.Exists);
}

// ---------- shared helpers ----------
public static class App
{
    public static string Root = AppContext.BaseDirectory.TrimEnd('\\') is var b && Path.GetFileName(b).Equals("app", StringComparison.OrdinalIgnoreCase)
        ? Path.GetDirectoryName(b) : b;
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public const int Rate = 48000;

    public static string Tool(params string[] parts)
    {
        var p = Path.Combine(new[] { Root, "tools" }.Concat(parts).ToArray());
        if (!File.Exists(p)) throw new FileNotFoundException("Missing tool: " + p);
        return p;
    }

    public static int Run(string exe, string args, string cwd, Action<string> log, Dictionary<string, string> env = null)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
        using var p = Process.Start(psi);
        var err = new StringBuilder();
        p.OutputDataReceived += (_, e) => { };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        p.WaitForExit();
        if (p.ExitCode != 0) log?.Invoke($"  {Path.GetFileName(exe)} exit {p.ExitCode}: {Tail(err.ToString())}");
        return p.ExitCode;
    }
    static string Tail(string s) { s = s.Trim(); return s.Length > 400 ? "..." + s[^400..] : s; }

    public static string Hash(byte[] data) => Convert.ToHexString(SHA1.HashData(data))[..12].ToLowerInvariant();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool CreateHardLink(string newFile, string existingFile, IntPtr reserved);
}

// ---------- WAV (16-bit PCM mono) ----------
public static class Wav
{
    public static short[] Read(string path)
    {
        var b = File.ReadAllBytes(path);
        int pos = 12, ch = 1, bits = 16;
        while (pos + 8 <= b.Length)
        {
            var id = Encoding.ASCII.GetString(b, pos, 4);
            int len = BitConverter.ToInt32(b, pos + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(b, pos + 10); bits = BitConverter.ToInt16(b, pos + 22); }
            if (id == "data")
            {
                if (bits != 16) throw new InvalidDataException($"{path}: {bits}-bit WAV, expected 16");
                len = Math.Min(len, b.Length - pos - 8);
                int frames = len / 2 / ch;
                var s = new short[frames];
                for (int i = 0; i < frames; i++)
                {
                    int acc = 0;
                    for (int c = 0; c < ch; c++) acc += BitConverter.ToInt16(b, pos + 8 + (i * ch + c) * 2);
                    s[i] = (short)(acc / ch);
                }
                return s;
            }
            pos += 8 + len + (len & 1);
        }
        throw new InvalidDataException(path + ": no data chunk");
    }

    public static byte[] PcmBytes(short[] s) { var b = new byte[s.Length * 2]; Buffer.BlockCopy(s, 0, b, 0, b.Length); return b; }

    public static void Write(string path, short[] s)
    {
        using var w = new BinaryWriter(File.Create(path));
        int data = s.Length * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(App.Rate); w.Write(App.Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
        w.Write(PcmBytes(s));
    }
}

// ---------- the map of a character's voice ----------
public class Use { public string World { get; set; } public int Slot { get; set; } public bool Variant { get; set; } }

public class Line
{
    public string Key { get; set; }          // hash of the audio, stable across PCs
    public int Samples { get; set; }         // max length a replacement may have
    public string RefWorld { get; set; }
    public int RefSlot { get; set; }
    public List<Use> Uses { get; set; } = new();
    public double Seconds => Samples / (double)App.Rate;
}

public class VoiceMap
{
    public string Character { get; set; }
    public Dictionary<string, int> SlotCount { get; set; } = new();  // world (e.g. "tt0") -> clips
    public List<Line> Lines { get; set; } = new();

    public static string CacheDir(string character) => Path.Combine(App.Root, "cache", character);
    /// Pseudo-world for banks with no world prefix (bosses like voice/us/battle/n_roxas.win32.scd). The cache keeps them
    /// as any_<character> so the per-world code works; GameBankName gives the real name back for the mod.
    public const string AnyWorld = "any";
    public static string GameBankName(string character, string world) =>
        world == AnyWorld ? $"{character}.win32.scd" : $"{world}_{character}.win32.scd";

    /// Voices packed inside a character's object file as a PC "remastered" sub-file, not in voice/us/battle.
    /// Boss Roxas (found 2026-12-04 from the RoxasOriginalVoice mod; Samurai heard the swap in-game).
    /// The global voice/us/battle/n_roxas bank does NOT play in that fight.
    public record Embedded(string Obj, string Sub, string Package)
    {
        public string ModPath => $"remastered/{Obj}/{Sub}";
    }
    public static readonly Dictionary<string, Embedded> EmbeddedBanks = new()
    {
        ["roxas_boss"] = new("obj/B_EX390.a.us", "voice/battle/us/n_roxas", "kh2_fifth"),
    };
    public static string BankPath(string character, string world) =>
        Path.Combine(CacheDir(character), "banks", "original", "voice", "us", "battle", $"{world}_{character}.win32.scd");
    public static string ClipPath(string character, string world, int slot) =>
        Path.Combine(CacheDir(character), "wav", world, slot + ".wav");

    public static VoiceMap Load(string character)
    {
        var f = Path.Combine(CacheDir(character), "map.json");
        return File.Exists(f) ? JsonSerializer.Deserialize<VoiceMap>(File.ReadAllText(f)) : null;
    }
    public void Save() => File.WriteAllText(Path.Combine(CacheDir(Character), "map.json"), JsonSerializer.Serialize(this, App.Json));

    public Line LineAt(string world, int slot) => Lines.FirstOrDefault(l => l.Uses.Any(u => u.World == world && u.Slot == slot));
}

// ---------- step 1: pull the banks out of the game ----------
public static class Extractor
{
    public static readonly string[] Worlds = "al bb ca dc eh hb he lk lm mu nm po tr tt wi".Split(' ');

    public static int Extract(Settings s, string character, Action<string> log)
    {
        if (!Settings.IsGame(s.GamePath)) throw new Exception("Kingdom Hearts HD 1.5+2.5 folder not set (Settings).");
        if (!File.Exists(s.IdxImgPath)) throw new Exception("OpenKh.Command.IdxImg.exe not set (Settings). It comes with OpenKH.");

        var wanted = new Dictionary<string, string>();
        VoiceMap.EmbeddedBanks.TryGetValue(character, out var emb);
        if (emb != null) wanted[Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes(emb.Obj)))] = emb.Obj;
        else foreach (var w in Worlds) for (int n = 0; n < 10; n++)
            {
                var name = $"voice/us/battle/{w}{n}_{character}.win32.scd";
                wanted[Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes(name)))] = name;
            }
        var bare = $"voice/us/battle/{character}.win32.scd";
        wanted[Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes(bare)))] = bare;

        var outDir = Path.Combine(VoiceMap.CacheDir(character), "banks");
        Directory.CreateDirectory(outDir);
        int found = 0;
        var heds = Directory.GetFiles(Path.Combine(s.GamePath, "Image"), "kh2_*.hed", SearchOption.AllDirectories).OrderBy(f => f).ToArray(); int at = 0;
        foreach (var hed in heds)
        {
            Work.Tick(at++, heds.Length);
            var data = File.ReadAllBytes(hed);
            using var keep = new MemoryStream();
            int hits = 0;
            for (int i = 0; i + 0x20 <= data.Length; i += 0x20)
                if (wanted.ContainsKey(Convert.ToHexString(data, i, 16))) { keep.Write(data, i, 0x20); hits++; }
            if (hits == 0) continue;
            log($"{Path.GetFileName(hed)}: {hits} {character} bank(s)");

            // Cut-down index + hardlinked pkg on the same drive: the extractor only touches our files.
            var pkg = Path.ChangeExtension(hed, ".pkg");
            var tmp = Path.Combine(Path.GetPathRoot(pkg), "Swap-E temp " + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(tmp);
            try
            {
                var tHed = Path.Combine(tmp, Path.GetFileName(hed));
                File.WriteAllBytes(tHed, keep.ToArray());
                if (!App.CreateHardLink(Path.Combine(tmp, Path.GetFileName(pkg)), pkg, IntPtr.Zero))
                    throw new Exception($"Couldn't hardlink {pkg} (error {Marshal.GetLastWin32Error()}).");
                App.Run(s.IdxImgPath, $"hed extract \"{tHed}\" -o \"{outDir}\"", Path.GetDirectoryName(s.IdxImgPath), log);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            found += hits;
        }
        var bareOut = emb != null
            ? Path.Combine(new[] { outDir, "remastered" }.Concat(emb.Obj.Split('/')).Concat(emb.Sub.Split('/')).ToArray())
            : Path.Combine(outDir, "original", "voice", "us", "battle", $"{character}.win32.scd");
        if (File.Exists(bareOut))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(VoiceMap.BankPath(character, VoiceMap.AnyWorld)));
            File.Move(bareOut, VoiceMap.BankPath(character, VoiceMap.AnyWorld), true);
        }
        else if (emb != null) throw new Exception($"{emb.Obj} has no {emb.Sub} inside.");
        return found;
    }
}

// ---------- step 2: decode + figure out which clip is which ----------
public static class Analyzer
{
    record Clip(string World, int Slot, string Hash, int Samples);

    public static VoiceMap Analyze(string character, Action<string> log)
    {
        var vg = App.Tool("vgmstream", "vgmstream-cli.exe");
        var map = new VoiceMap { Character = character };
        var clips = new List<Clip>();
        var bankDir = Path.GetDirectoryName(VoiceMap.BankPath(character, "xx0"));
        var banks = Directory.GetFiles(bankDir, $"*_{character}.win32.scd").OrderBy(f => f).ToArray(); int at = 0;
        foreach (var bank in banks)
        {
            Work.Tick(at++, banks.Length);
            var world = Path.GetFileName(bank).Split('_')[0];
            var wdir = Path.GetDirectoryName(VoiceMap.ClipPath(character, world, 1));
            if (Directory.Exists(wdir)) Directory.Delete(wdir, true);
            Directory.CreateDirectory(wdir);
            App.Run(vg, $"-i -S 0 -o \"{wdir}\\?s.wav\" \"{bank}\"", wdir, log);
            var files = Directory.GetFiles(wdir, "*.wav");
            map.SlotCount[world] = files.Length;
            foreach (var f in files)
            {
                var pcm = Wav.Read(f);
                clips.Add(new Clip(world, int.Parse(Path.GetFileNameWithoutExtension(f)), App.Hash(Wav.PcmBytes(pcm)), pcm.Length));
            }
            log($"{world}: {files.Length} clips");
        }
        if (clips.Count == 0) throw new Exception("No clips decoded.");

        // Reference world: the one sharing the most clips with others (Twilight Town for Sora).
        var groups = clips.GroupBy(c => c.Hash).ToDictionary(g => g.Key, g => g.ToList());
        string refWorld = map.SlotCount.Keys
            .OrderByDescending(w => clips.Count(c => c.World == w && groups[c.Hash].Count > 1))
            .ThenBy(w => w.StartsWith("tt") ? 0 : 1).First();

        var lines = new Dictionary<string, Line>();
        foreach (var (hash, g) in groups)
        {
            var r = g.FirstOrDefault(c => c.World == refWorld) ?? g.OrderBy(c => c.World).ThenBy(c => c.Slot).First();
            lines[hash] = new Line
            {
                Key = hash, Samples = g.Min(c => c.Samples), RefWorld = r.World, RefSlot = r.Slot,
                Uses = g.Select(c => new Use { World = c.World, Slot = c.Slot }).ToList(),
            };
        }

        // Worlds whose audio is processed (Timeless River's cartoon filter): same lengths, same order
        // rotated. Match lone clips by length, settled by the most common slot offset in that world.
        var shared = lines.Values.Where(l => l.Uses.Count > 1).ToList();
        foreach (var world in map.SlotCount.Keys)
        {
            int n = map.SlotCount[world];
            var lone = clips.Where(c => c.World == world && groups[c.Hash].Count == 1).ToList();
            var present = clips.Where(c => c.World == world && groups[c.Hash].Count > 1).Select(c => c.Hash).ToHashSet();
            var cand = lone.ToDictionary(c => c, c => shared.Where(l => l.Samples == c.Samples && !present.Contains(l.Key) && l.RefWorld == refWorld).ToList());
            var votes = cand.Where(kv => kv.Value.Count == 1)
                .GroupBy(kv => ((kv.Key.Slot - kv.Value[0].RefSlot) % n + n) % n)
                .OrderByDescending(g => g.Count()).FirstOrDefault();
            if (votes == null || votes.Count() < 3) continue;
            int off = votes.Key;
            int matched = 0;
            foreach (var (c, ls) in cand)
            {
                var l = ls.FirstOrDefault(x => ((c.Slot - x.RefSlot) % n + n) % n == off);
                if (l == null) continue;
                lines.Remove(c.Hash);
                l.Uses.Add(new Use { World = c.World, Slot = c.Slot, Variant = true });
                matched++;
            }
            if (matched > 0) log($"{world}: {matched} filtered copies matched by length + order");
        }

        map.Lines = lines.Values
            .OrderBy(l => l.RefWorld == refWorld ? 0 : 1).ThenBy(l => l.RefWorld).ThenBy(l => l.RefSlot).ToList();
        map.Save();
        log($"{map.Lines.Count} different lines across {map.SlotCount.Count} worlds ({clips.Count} clips).");
        return map;
    }
}

// ---------- names people gave the lines ----------
public static class Labels
{
    static string FilePath(string character) => Path.Combine(App.Root, "labels", character + ".json");
    public static Dictionary<string, string> Load(string character)
    {
        try { var f = FilePath(character); if (File.Exists(f)) return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f)); }
        catch { }
        return new();
    }
    public static void Save(string character, Dictionary<string, string> d)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath(character)));
        File.WriteAllText(FilePath(character), JsonSerializer.Serialize(new SortedDictionary<string, string>(d), App.Json));
    }
}

// ---------- Timeless River's old-cartoon sound ----------
/// Measured from Sora's 31 clean (Twilight Town) vs filtered (Timeless River) clip pairs: a short EQ (steep roll-off
/// above ~3 kHz, small mid lift) + a soft limit on loud peaks. Taps live in tools\timeless-river-filter.json.
public static class Timeless
{
    class FilterFile { public int pre { get; set; } public double[] taps { get; set; } }
    static FilterFile f;
    static string FilePath => Path.Combine(App.Root, "tools", "timeless-river-filter.json");
    public static bool Available => File.Exists(FilePath);
    public static bool IsTimelessWorld(string world) => world.StartsWith("wi");

    public static short[] Apply(short[] s)
    {
        f ??= JsonSerializer.Deserialize<FilterFile>(File.ReadAllText(FilePath));
        var h = f.taps; int pre = f.pre;
        var x = new double[s.Length];
        for (int i = 0; i < s.Length; i++) x[i] = s[i] / 32768.0;
        var y = new short[s.Length];                         // same length, so it still fits the slot
        for (int n = 0; n < s.Length; n++)
        {
            int t = n + pre;                                 // output n = full convolution at n + pre
            double acc = 0;
            int kMin = Math.Max(0, t - (s.Length - 1)), kMax = Math.Min(h.Length - 1, t);
            for (int k = kMin; k <= kMax; k++) acc += h[k] * x[t - k];
            double a = Math.Abs(acc);
            if (a > 0.8) acc = Math.Sign(acc) * (0.8 + 0.2 * Math.Tanh((a - 0.8) / 0.2));   // soft limit
            y[n] = (short)Math.Clamp(Math.Round(acc * 32767), -32768, 32767);
        }
        return y;
    }

    /// Preview file next to the processed clip.
    public static string PreviewPath(Project p, string key) => p.ProcessedPath(key).Replace(".wav", ".timeless.wav");
}

// ---------- loudness matching (Samurai's home recordings were ~5 dB quieter than the game's lines, 2026-12-07) ----------
/// The game's battle lines are squashed hot (peaks at 0 dBFS, ~-10..-15 dB RMS). We match a new clip's gated RMS to the
/// original line's, then limit peaks to -1 dBFS with a smooth gain envelope so the boost doesn't clip.
public static class Loudness
{
    const double Ceiling = 0.891;                    // -1 dBFS
    public static double Db(double lin) => 20 * Math.Log10(Math.Max(lin, 1e-9));

    /// How loud it SOUNDS: K-weighted (ITU-R BS.1770, 48 kHz: low rumble counts for less, the speech range for more), then RMS over
    /// 10 ms blocks, keeping blocks within 30 dB of the loudest one (ignores silence and quiet tails). dBFS.
    /// Plain RMS (up to 1.1.0) left deeper voices about 1 dB too quiet: they carry more low energy that the ear hardly hears.
    public static double GatedRmsDb(short[] s) => GatedRmsDb(s.Select(v => v / 32768.0).ToArray());
    static double[] KWeight(double[] x)
    {
        var y = Biquad(x, 1.53512485958697, -2.69169618940638, 1.19839281085285, -1.69065929318241, 0.73248077421585);   // head shelf
        return Biquad(y, 1, -2, 1, -1.99004745483398, 0.99007225036621);                                                  // low cut
    }
    static double[] Biquad(double[] x, double b0, double b1, double b2, double a1, double a2)
    {
        var y = new double[x.Length]; double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < x.Length; i++)
        { double v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v; }
        return y;
    }
    static double GatedRmsDb(double[] raw)
    {
        var y = KWeight(raw);
        const int blk = App.Rate / 100;
        var e = new List<double>();
        for (int i = 0; i + blk <= y.Length; i += blk)
        { double a = 0; for (int k = i; k < i + blk; k++) a += y[k] * y[k]; e.Add(a / blk); }
        if (e.Count == 0) { double a = 0; foreach (var v in y) a += v * v; return Db(Math.Sqrt(a / Math.Max(1, y.Length))); }
        double top = e.Max();
        var keep = e.Where(v => v > top / 1000).ToList();
        return Db(Math.Sqrt(keep.Average()));
    }

    /// Gain x so its loudness = reference's + offsetDb, peaks limited. Returns the result and the gain actually applied.
    public static short[] Match(short[] x, short[] reference, double offsetDb, out double gainDb)
    {
        var y = x.Select(v => v / 32768.0).ToArray();
        double start = GatedRmsDb(y), target = GatedRmsDb(reference) + offsetDb;
        for (int pass = 0; pass < 8; pass++)         // limiting eats a little loudness, so top up a few times
        {
            double g = target - GatedRmsDb(y);
            if (Math.Abs(g) < 0.2) break;
            double m = Math.Pow(10, Math.Min(g, 24) / 20);
            for (int i = 0; i < y.Length; i++) y[i] *= m;
            Limit(y);
        }
        gainDb = GatedRmsDb(y) - start;
        return y.Select(v => (short)Math.Clamp(Math.Round(v * 32767), -32768, 32767)).ToArray();
    }

    /// Peak limiter: needed gain per sample, smoothed with a ~60 ms release (forward) and ~1.5 ms attack (backward,
    /// i.e. it starts turning down just before a peak), then a hard clamp as a safety net.
    static void Limit(double[] y)
    {
        int n = y.Length; if (n == 0) return;
        var g = new double[n];
        for (int i = 0; i < n; i++) g[i] = Math.Abs(y[i]) > Ceiling ? Ceiling / Math.Abs(y[i]) : 1;
        double rel = 1.0 / (0.060 * App.Rate), att = 1.0 / (0.0015 * App.Rate);
        for (int i = 1; i < n; i++) g[i] = Math.Min(g[i], g[i - 1] + rel * (1 - g[i - 1]));
        for (int i = n - 2; i >= 0; i--) g[i] = Math.Min(g[i], g[i + 1] + att * (1 - g[i + 1]));
        for (int i = 0; i < n; i++) y[i] = Math.Clamp(y[i] * g[i], -Ceiling, Ceiling);
    }
}

// ---------- a mod in progress ----------
public class Replacement
{
    public string Source { get; set; }       // file the user dropped (empty = silent)
    public bool Silent { get; set; }
    public int Samples { get; set; }         // length after conversion, before trimming
    public bool Trimmed { get; set; }
    public double OffsetDb { get; set; }     // the user's nudge on top of matching (Louder/Quieter buttons)
    public double GainDb { get; set; }       // gain loudness matching applied last time (for the status column)
}

public class Project
{
    public string Name { get; set; }
    public string Character { get; set; } = "sora";
    public Dictionary<string, Replacement> Replacements { get; set; } = new();
    public bool TimelessFilter { get; set; } = true;     // give Timeless River's copies the old-cartoon sound
    public bool MatchLoudness { get; set; } = true;      // bring new lines to the original line's loudness. New mods start with it off (Load); true here = mods saved before this switch existed

    public static string Dir(string name) => Path.Combine(App.Root, "projects", name);
    public string ProcessedPath(string key) => Path.Combine(Dir(Name), "processed", key + ".wav");
    /// The converted + trimmed clip before loudness matching, so matching can be redone without the source file.
    public string RawPath(string key) => Path.Combine(Dir(Name), "processed", key + ".raw.wav");

    public static Project Load(string name)
    {
        var f = Path.Combine(Dir(name), "project.json");
        return File.Exists(f) ? JsonSerializer.Deserialize<Project>(File.ReadAllText(f)) : new Project { Name = name, MatchLoudness = false };
    }
    public void Save()
    {
        Directory.CreateDirectory(Dir(Name));
        File.WriteAllText(Path.Combine(Dir(Name), "project.json"), JsonSerializer.Serialize(this, App.Json));
    }
    public static IEnumerable<string> All() =>
        Directory.Exists(Path.Combine(App.Root, "projects"))
            ? Directory.GetDirectories(Path.Combine(App.Root, "projects")).Select(Path.GetFileName) : Enumerable.Empty<string>();

    /// Convert any audio file to 48 kHz mono 16-bit, trimmed (with a short fade) to fit the slot.
    public Replacement Assign(Settings s, Line line, string source, Action<string> log, double offsetDb = 0)
    {
        if (!File.Exists(s.FfmpegPath)) throw new Exception("ffmpeg.exe not found (Settings).");
        Directory.CreateDirectory(Path.GetDirectoryName(ProcessedPath(line.Key)));
        var tmp = ProcessedPath(line.Key) + ".full.wav";
        if (App.Run(s.FfmpegPath, $"-y -v error -i \"{source}\" -vn -ac 1 -ar {App.Rate} -c:a pcm_s16le \"{tmp}\"", Path.GetTempPath(), log) != 0)
            throw new Exception("ffmpeg couldn't read " + Path.GetFileName(source));
        var pcm = TrimSilence(Wav.Read(tmp));
        File.Delete(tmp);
        var r = new Replacement { Source = source, Samples = pcm.Length, OffsetDb = offsetDb };
        if (pcm.Length > line.Samples)
        {
            Array.Resize(ref pcm, line.Samples);
            int fade = Math.Min(App.Rate * 30 / 1000, pcm.Length);
            for (int i = 0; i < fade; i++) pcm[pcm.Length - 1 - i] = (short)(pcm[pcm.Length - 1 - i] * i / fade);
            r.Trimmed = true;
        }
        Wav.Write(RawPath(line.Key), pcm);
        Replacements[line.Key] = r;
        Finish(line, r);
        Save();
        return r;
    }

    /// raw clip -> loudness-matched (or just nudged) processed clip.
    void Finish(Line line, Replacement r)
    {
        var raw = Wav.Read(RawPath(line.Key));
        var orig = VoiceMap.ClipPath(Character, line.RefWorld, line.RefSlot);
        if (MatchLoudness && File.Exists(orig))
        {
            Wav.Write(ProcessedPath(line.Key), Loudness.Match(raw, Wav.Read(orig), r.OffsetDb, out var g));
            r.GainDb = g;
        }
        else
        {
            double m = Math.Pow(10, r.OffsetDb / 20);
            Wav.Write(ProcessedPath(line.Key), raw.Select(v => (short)Math.Clamp(Math.Round(v * m), -32768, 32767)).ToArray());
            r.GainDb = r.OffsetDb;
        }
    }

    /// Redo loudness for one line (after the checkbox or a Louder/Quieter nudge). Lines made before matching existed have
    /// no raw clip: they're converted again from their source file if it's still there. False = couldn't.
    public bool Rematch(Settings s, Line line, Action<string> log)
    {
        if (!Replacements.TryGetValue(line.Key, out var r) || r.Silent) return true;
        if (!File.Exists(RawPath(line.Key)))
        {
            if (string.IsNullOrEmpty(r.Source) || !File.Exists(r.Source)) return false;
            Assign(s, line, r.Source, log, r.OffsetDb);
            return true;
        }
        Finish(line, r);
        Save();
        return true;
    }

    /// Cut dead air off both ends (anything ~30 dB under the peak), keeping 10 ms before and 40 ms after the voice,
    /// so the slot's tiny time budget goes to the actual voice.
    public static short[] TrimSilence(short[] s)
    {
        if (s.Length == 0) return s;
        int peak = 0; foreach (var v in s) peak = Math.Max(peak, Math.Abs((int)v));
        int th = Math.Max(300, peak / 30);
        int a = Array.FindIndex(s, v => Math.Abs((int)v) > th), b = Array.FindLastIndex(s, v => Math.Abs((int)v) > th);
        if (a < 0) return s;
        a = Math.Max(0, a - App.Rate / 100); b = Math.Min(s.Length - 1, b + App.Rate / 25);
        return s[a..(b + 1)];
    }

    public void MakeSilent(Line line)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ProcessedPath(line.Key)));
        Wav.Write(ProcessedPath(line.Key), new short[Math.Min(line.Samples, App.Rate / 10)]);
        Replacements[line.Key] = new Replacement { Silent = true };
        try { File.Delete(RawPath(line.Key)); } catch { }
        Save();
    }

    public void Clear(Line line)
    {
        Replacements.Remove(line.Key);
        try { File.Delete(ProcessedPath(line.Key)); File.Delete(RawPath(line.Key)); } catch { }
        Save();
    }
}

// ---------- step 3: build the OpenKH mod ----------
public static class Builder
{
    /// A real adpcmencode3.exe (not the empty placeholder) is there: only then can embedded ADPCM banks (boss Roxas) be built.
    /// The public release leaves Microsoft's tool out, so roxas_boss is hidden there (Samurai, 2026-12-07).
    public static bool HasAdpcmEncoder
    {
        get
        {
            var f = new FileInfo(Path.Combine(App.Root, "tools", "MultiEncoder", "tools", "adpcmencode3", "adpcmencode3.exe"));
            return f.Exists && f.Length > 0;
        }
    }

    public static string OutDir(Project p) => Path.Combine(App.Root, "mods", p.Name);

    public static int Build(Settings s, Project p, VoiceMap map, Dictionary<string, string> labels, Action<string> log)
    {
        var me = Path.Combine(App.Root, "tools", "MultiEncoder");
        if (!File.Exists(Path.Combine(me, "MultiEncoder.exe"))) throw new Exception("tools\\MultiEncoder missing.");
        if (VoiceMap.EmbeddedBanks.ContainsKey(p.Character) && !HasAdpcmEncoder)
            throw new Exception($"{p.Character} is stored as Microsoft ADPCM and needs Microsoft's adpcmencode3.exe in tools\\MultiEncoder\\tools\\adpcmencode3\\ (not included in the public download).");
        var outDir = OutDir(p);
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        var battle = Path.Combine(outDir, "voice", "us", "battle");
        Directory.CreateDirectory(battle);
        var env = new Dictionary<string, string> { ["DOTNET_ROLL_FORWARD"] = "Major" };
        var built = new List<string>();

        int at = 0;
        foreach (var (world, count) in map.SlotCount.OrderBy(kv => kv.Key))
        {
            Work.Tick(at++, map.SlotCount.Count);
            var changed = Enumerable.Range(1, count).Count(slot => map.LineAt(world, slot) is Line l && p.Replacements.ContainsKey(l.Key));
            if (changed == 0) continue;

            var work = Path.Combine(App.Root, "cache", "build", world);
            if (Directory.Exists(work)) Directory.Delete(work, true);
            CopyDir(me, work);
            // MultiEncoder won't start unless tools\adpcmencode3\adpcmencode3.exe exists, even for Ogg banks (all KH2 voices).
            // Microsoft's tool isn't ours to ship, so the release leaves it out and an empty placeholder keeps MultiEncoder happy.
            var adpcm = Path.Combine(work, "tools", "adpcmencode3", "adpcmencode3.exe");
            if (!File.Exists(adpcm)) { Directory.CreateDirectory(Path.GetDirectoryName(adpcm)); File.WriteAllBytes(adpcm, Array.Empty<byte>()); }
            var bankName = VoiceMap.GameBankName(p.Character, world);
            File.Copy(VoiceMap.BankPath(p.Character, world), Path.Combine(work, bankName));
            bool oldTimey = p.TimelessFilter && Timeless.IsTimelessWorld(world) && Timeless.Available;
            for (int slot = 1; slot <= count; slot++)
            {
                var l = map.LineAt(world, slot);
                var dst = Path.Combine(work, slot + ".wav");
                if (l != null && p.Replacements.TryGetValue(l.Key, out var rep))
                {
                    if (oldTimey && !rep.Silent) Wav.Write(dst, Timeless.Apply(Wav.Read(p.ProcessedPath(l.Key))));
                    else File.Copy(p.ProcessedPath(l.Key), dst);
                }
                else File.Copy(VoiceMap.ClipPath(p.Character, world, slot), dst);
            }
            if (oldTimey) log($"{world}: Timeless River old-cartoon filter applied to the new clips");
            // A bank bigger than the original crashes KH2 (tested 2026-11-29: quality-10 banks ~75% bigger -> crash),
            // so encode at Ogg quality 5 (about the game's own quality) and step down until it's no bigger than the original.
            var result = Path.Combine(work, "output", bankName);
            long limit = new FileInfo(VoiceMap.BankPath(p.Character, world)).Length;
            int q = 5;
            for (; q >= 0; q--)
            {
                if (File.Exists(result)) File.Delete(result);
                App.Run(Path.Combine(work, "MultiEncoder.exe"), $"\"{bankName}\" {q}", work, log, env);
                if (!File.Exists(result)) throw new Exception($"MultiEncoder made nothing for {world}.");
                if (new FileInfo(result).Length <= limit) break;
            }
            if (q < 0) throw new Exception($"{world}: the new bank stays bigger than the original even at the lowest quality.");
            var modPath = VoiceMap.EmbeddedBanks.TryGetValue(p.Character, out var emb) ? emb.ModPath : $"voice/us/battle/{bankName}";
            var dest = Path.Combine(new[] { outDir }.Concat(modPath.Split('/')).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(result, dest);
            built.Add(modPath);
            log($"{world}: {changed} of {count} clips swapped (Ogg quality {q}, {new FileInfo(result).Length / 1024} KB of {limit / 1024} KB)");
            try { Directory.Delete(work, true); } catch { }
        }

        var sb = new StringBuilder();
        sb.AppendLine($"title: \"{Esc(p.Name)}\"");
        sb.AppendLine($"originalAuthor: \"{Esc(s.Author)}\"");
        var names = p.Replacements.Keys.Select(k => labels.TryGetValue(k, out var n) && n.Length > 0 ? n : k).OrderBy(x => x);
        sb.AppendLine($"description: \"Battle voice swap for {p.Character}, made with E-Dustries Swap-E. Lines: {Esc(string.Join(", ", names))}\"");
        sb.AppendLine("game: kh2");
        sb.AppendLine("assets:");
        foreach (var b in built)
        {
            sb.AppendLine($"- name: {b}");
            sb.AppendLine("  method: copy");
            if (VoiceMap.EmbeddedBanks.TryGetValue(p.Character, out var e))
            {   // same layout as the community RoxasOriginalVoice mod, which works with Panacea
                sb.AppendLine("  platform: pc");
                sb.AppendLine($"  package: {e.Package}");
            }
            sb.AppendLine("  source:");
            sb.AppendLine($"  - name: {b}");
        }
        File.WriteAllText(Path.Combine(outDir, "mod.yml"), sb.ToString());
        log($"Mod written: {outDir} ({built.Count} banks)");
        return built.Count;
    }

    /// Copy the built mod into OpenKH's kh2 mods folder so the Mods Manager lists it.
    public static string Install(Settings s, Project p)
    {
        var openkh = Path.GetDirectoryName(Path.GetDirectoryName(s.IdxImgPath)); // ...\openkh\Apps\x.exe -> ...\openkh
        var dest = Path.Combine(openkh, "mods", "kh2", "Swap-E " + p.Name);
        if (Directory.Exists(dest)) Directory.Delete(dest, true);
        CopyDir(OutDir(p), dest);
        return dest;
    }

    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    public static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }
}
