using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SwapE;

// Cutscene voices (2026-12-29). How it all hangs together: CUTSCENE-VOICES.md.
// One file per line: voice/us/event/<id>.win32.scd. Scenes, start frames and subtitle ids come from ard/us/<map>.ard, the
// text from msg/us/<world>.bar, and the scene titles from Theater mode's own list (eventviewer.bar).

public class CutLine
{
    public string Id { get; set; }           // tt10201hi
    public string Who { get; set; }
    public string Text { get; set; }         // the subtitle; null = none found
    public int Frame { get; set; }           // start in the scene, 30 per second
    public double Gap { get; set; }          // seconds until the next line starts (last line: until the scene ends)
}
public class CutScene
{
    public string World { get; set; }        // tt
    public string Map { get; set; }          // tt02
    public string Event { get; set; }        // 102
    public string Title { get; set; }
    public int Order { get; set; }           // Theater mode's order
    public List<CutLine> Lines { get; set; } = new();
    public string Key => Map + "_" + Event;
}

public class CutIndex
{
    public const int CurrentFormat = 1;
    public int Format { get; set; }
    public List<CutScene> Scenes { get; set; } = new();

    public static string Dir => Path.Combine(App.Root, "cache", "cutscenes");
    static string FilePath => Path.Combine(Dir, "index.json");
    public static CutIndex Load()
    {
        try
        {
            var i = File.Exists(FilePath) ? JsonSerializer.Deserialize<CutIndex>(File.ReadAllText(FilePath)) : null;
            return i?.Format == CurrentFormat ? i : null;
        }
        catch { return null; }
    }
    public void Save() { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, App.Json)); }

    /// The room a line has: the shortest wait for the next line over every scene that uses it.
    public double GapOf(string id) => Scenes.SelectMany(s => s.Lines).Where(l => l.Id == id).Select(l => l.Gap).DefaultIfEmpty(0).Min();
    public int UsesOf(string id) => Scenes.Count(s => s.Lines.Any(l => l.Id == id));

    public static readonly Dictionary<string, string> Worlds = new()
    {
        ["tt"] = "Twilight Town", ["hb"] = "Hollow Bastion", ["bb"] = "Beast's Castle", ["mu"] = "Land of Dragons", ["he"] = "Olympus Coliseum",
        ["dc"] = "Disney Castle", ["wi"] = "Timeless River", ["lm"] = "Atlantica", ["ca"] = "Port Royal", ["al"] = "Agrabah",
        ["nm"] = "Halloween Town", ["lk"] = "Pride Lands", ["tr"] = "Space Paranoids", ["po"] = "100 Acre Wood",
        ["eh"] = "The World That Never Was", ["di"] = "Destiny Islands", ["es"] = "Start and ending",
    };

    /// Speaker codes at the end of the file names, worked out from the subtitles. Codes not listed show as they are.
    static readonly Dictionary<string, string> People = ("sr Sora,do Donald,go Goofy,rs Roxas,rk Riku,kr Kairi,mm King Mickey,pe Pete,ma Maleficent,na Naminé,dz DiZ,an Ansem,"
        + "x1 Xemnas,x2 Xigbar,x3 Xaldin,x4 Vexen,x6 Zexion,x7 Saïx,x8 Axel,x9 Demyx,x0 Luxord,xn Xehanort,ie Yen Sid,ji Jiminy,pl Pluto,"
        + "hi Hayner,pz Pence,or Olette,sp Seifer,ra Rai,fu Fuu,vi Vivi,se Setzer,f1 Flora,f2 Fauna,f3 Merryweather,sl Selphie,"
        + "le Leon,yu Yuffie,ea Aerith,sd Cid,mn Merlin,cl Cloud,tf Tifa,sf Sephiroth,yn Yuna,rc Rikku,pa Paine,ss Stitch,"
        + "ha Hades,hc Hercules,me Megara,ph Phil,ao Auron,tr Tron,mc MCP,sk Sark,cm Computer,"
        + "jc Jack Skellington,sa Sally,st Santa,bo Oogie Boogie,so Shock,ro Lock,ba Barrel,my Mayor,fi Dr. Finkelstein,"
        + "cj Jack Sparrow,wl Will,el Elizabeth,bs Barbossa,mu Mulan,ms Mushu,sh Shang,em Emperor,sy Shan-Yu,ya Yao,ri Ling,ce Chien-Po,"
        + "si Simba,nr Nala,sc Scar,tm Timon,pu Pumbaa,rp Rafiki,mf Mufasa,sz Shenzi,bz Banzai,ed Ed,be Beast,bl Belle,co Cogsworth,lu Lumiere,pt Mrs. Potts,ch Chip,"
        + "sb Sebastian,ar Ariel,er Eric,ur Ursula,fl Flounder,tt King Triton,mi Queen Minnie,da Daisy,"
        + "ad Aladdin,js Jasmine,ge Genie,ia Iago,ja Jafar,ab Abu,dl Peddler,"
        + "po Pooh,pi Piglet,ti Tigger,ey Eeyore,rb Rabbit,ka Kanga,ru Roo,ow Owl,gf Gopher").Split(',')
        .ToDictionary(x => x[..2], x => x[3..]);

    public static string WhoOf(string id)
    {
        var m = Regex.Match(id, @"\d[A-Z]?([a-z][a-z0-9])(_\w+)?$");
        if (!m.Success) return "?";
        var c = m.Groups[1].Value;
        if (c == "ci") return id.StartsWith("dc") ? "Chip (squirrel)" : c;
        if (c == "de") return id.StartsWith("dc") ? "Dale" : c;
        return People.TryGetValue(c, out var n) ? n : $"other ({c})";
    }
}

// ---------- pulling files out of the game (read-only, same cut-down index trick as Extractor) ----------
public static class GameFiles
{
    /// Extracts exactly these game files into outDir\original\... Returns how many index entries matched.
    public static int Pull(Settings s, IEnumerable<string> names, string outDir, Action<string> log)
    {
        if (!Settings.IsGame(s.GamePath)) throw new Exception("Kingdom Hearts HD 1.5+2.5 folder not set (Settings).");
        if (!File.Exists(s.IdxImgPath)) throw new Exception("OpenKh.Command.IdxImg.exe not set (Settings). It comes with OpenKH.");
        var wanted = names.Select(n => Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes(n)))).ToHashSet();
        Directory.CreateDirectory(outDir);
        int found = 0;
        var heds = Directory.GetFiles(Path.Combine(s.GamePath, "Image"), "kh2_*.hed", SearchOption.AllDirectories).OrderBy(f => f).ToArray();
        // look first, so the loading bar knows how many archives to open (each one takes about as long as the next)
        var cut = new Dictionary<string, byte[]>();
        int at = 0, steps = 0;
        foreach (var hed in heds)
        {
            Work.Tick(at++, heds.Length * 5);        // looking = the first fifth
            var data = File.ReadAllBytes(hed);
            using var keep = new MemoryStream();
            for (int i = 0; i + 0x20 <= data.Length; i += 0x20)
                if (wanted.Contains(Convert.ToHexString(data, i, 16))) { keep.Write(data, i, 0x20); found++; }
            if (keep.Length > 0) cut[hed] = keep.ToArray();
        }
        foreach (var (hed, bytes) in cut)
        {
            Work.Tick(cut.Count + 4 * steps++, cut.Count * 5);
            var pkg = Path.ChangeExtension(hed, ".pkg");
            var tmp = Path.Combine(Path.GetPathRoot(pkg), "Swap-E temp " + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(tmp);
            try
            {
                var tHed = Path.Combine(tmp, Path.GetFileName(hed));
                File.WriteAllBytes(tHed, bytes);
                if (!App.CreateHardLink(Path.Combine(tmp, Path.GetFileName(pkg)), pkg, IntPtr.Zero))
                    throw new Exception($"Couldn't hardlink {pkg} (error {Marshal.GetLastWin32Error()}).");
                App.Run(s.IdxImgPath, $"hed extract \"{tHed}\" -o \"{outDir}\"", Path.GetDirectoryName(s.IdxImgPath), log);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
        return found;
    }
}

// ---------- reading scenes, subtitles and titles ----------
public static class CutReader
{
    record Entry(int Type, string Name, byte[] Data);
    static List<Entry> Bar(byte[] d)
    {
        var r = new List<Entry>();
        if (d.Length < 16 || d[0] != 'B' || d[1] != 'A' || d[2] != 'R') return r;
        int n = BitConverter.ToInt32(d, 4);
        for (int i = 0; i < n; i++)
        {
            int p = 16 + 16 * i, o = BitConverter.ToInt32(d, p + 8), l = BitConverter.ToInt32(d, p + 12);
            if (o < 0 || l < 0 || o + (long)l > d.Length) continue;
            r.Add(new Entry(BitConverter.ToUInt16(d, p), CStr(d, p + 4, 4), d[o..(o + l)]));
        }
        return r;
    }
    static string CStr(byte[] d, int p, int max)
    {
        int e = p; while (e < p + max && e < d.Length && d[e] != 0) e++;
        return Encoding.Latin1.GetString(d, p, e - p);
    }

    // KH2's own text encoding (OpenKH: InternationalSystemDecode). Bytes below 0x20 are commands, some with arguments.
    static readonly Dictionary<int, int> Args = new() { [4] = 1, [5] = 6, [6] = 1, [7] = 4, [8] = 3, [9] = 1, [0xa] = 1, [0xb] = 1, [0xc] = 1, [0xe] = 1, [0xf] = 5,
        [0x11] = 4, [0x12] = 2, [0x13] = 4, [0x14] = 2, [0x15] = 2, [0x16] = 1, [0x17] = 2, [0x18] = 2, [0x19] = 1, [0x1a] = 1, [0x1b] = 1, [0x1c] = 1, [0x1d] = 1, [0x1e] = 1, [0x1f] = 1 };
    static readonly string[] Glyph = MakeGlyphs();
    static string[] MakeGlyphs()
    {
        var g = new string[256];
        void Run(int at, string s) { foreach (var c in s) g[at++] = c.ToString(); }
        g[1] = g[2] = g[0x10] = " ";
        Run(0x2b, "+-"); Run(0x2e, "ABCDEFGHIJKLMNOPQRSTUVWXYZ!?%/"); Run(0x4f, ".,;:"); g[0x53] = "..."; Run(0x54, "--~'"); Run(0x5a, "()"); Run(0x60, "\"\"[]<>--");
        Run(0x74, "I"); g[0x75] = "II"; g[0x76] = "III"; g[0x77] = "IV"; g[0x78] = "V"; g[0x79] = "VI"; g[0x7a] = "VII"; g[0x7b] = "VIII"; g[0x7c] = "IX"; g[0x7d] = "X"; g[0x7e] = "XIII"; g[0x84] = "XI"; g[0x85] = "XII";
        Run(0x86, "&#"); Run(0x90, "0123456789abcdefghijklmnopqrstuvwxyz"); Run(0xb4, "Ææßàáâäèéêëìíîïñòóôöùúûüº-»«ÀÁÂÄÈÉÊËÌÍÎÏÑÒÓÔÖÙÚÛÜ¡¿Çç"); Run(0xe9, "''`'\"'");
        return g;
    }
    static string Text(byte[] d, int p)
    {
        var sb = new StringBuilder();
        while (p < d.Length && d[p] != 0) { int c = d[p]; sb.Append(Glyph[c]); p += 1 + Args.GetValueOrDefault(c); }
        return Regex.Replace(sb.ToString(), " +", " ").Trim();
    }
    static Dictionary<int, string> Messages(string file)
    {
        var r = new Dictionary<int, string>();
        if (!File.Exists(file)) return r;
        foreach (var e in Bar(File.ReadAllBytes(file)).Where(e => e.Type == 2 && e.Data.Length > 8 && BitConverter.ToInt32(e.Data, 0) == 1))
        {
            int n = BitConverter.ToInt32(e.Data, 4);
            for (int i = 0; i < n && 16 + 8 * i <= e.Data.Length; i++)
                r[BitConverter.ToInt32(e.Data, 8 + 8 * i) & 0xffff] = Text(e.Data, BitConverter.ToInt32(e.Data, 12 + 8 * i));
        }
        return r;
    }

    public static CutIndex Build(Settings s, Action<string> log)
    {
        var tmp = Path.Combine(CutIndex.Dir, "scripts");
        var worlds = CutIndex.Worlds.Keys.ToArray();
        var names = worlds.SelectMany(w => Enumerable.Range(0, 100).Select(i => $"ard/us/{w}{i:00}.ard"))
            .Concat(worlds.Select(w => $"msg/us/{w}.bar")).Concat(new[] { "msg/us/title.bar", "eventviewer.bar" });
        using (Work.Part(0, 0.9, "Opening the game files (read-only)")) GameFiles.Pull(s, names, tmp, log);
        var root = Path.Combine(tmp, "original");
        var ards = Directory.Exists(Path.Combine(root, "ard", "us")) ? Directory.GetFiles(Path.Combine(root, "ard", "us"), "*.ard") : Array.Empty<string>();
        if (ards.Length == 0) throw new Exception("Couldn't read the cutscene scripts out of the game.");
        var text = worlds.ToDictionary(w => w, w => Messages(Path.Combine(root, "msg", "us", w + ".bar")));

        var index = new CutIndex { Format = CutIndex.CurrentFormat };
        var programs = new Dictionary<(string world, int id), HashSet<string>>();      // map program -> scene keys it starts
        using var part = Work.Part(0.9, 1, "Finding every line and subtitle"); int at = 0;
        foreach (var f in ards)
        {
            Work.Tick(at++, ards.Length);
            var map = Path.GetFileNameWithoutExtension(f); var w = map[..2];
            foreach (var e in Bar(File.ReadAllBytes(f)))
            {
                if (e.Type == 13) ReadPrograms(e.Data, w, map, programs);
                if (e.Type == 22 && ReadScene(e.Data, text[w]) is { Count: > 0 } lines)
                    index.Scenes.Add(new CutScene { World = w, Map = map, Event = e.Name, Lines = lines });
            }
        }
        Titles(index, Path.Combine(root, "eventviewer.bar"), Messages(Path.Combine(root, "msg", "us", "title.bar")), programs);
        index.Scenes = index.Scenes.OrderBy(x => x.Order).ThenBy(x => x.Map).ThenBy(x => x.Event).ToList();
        index.Save();
        try { Directory.Delete(tmp, true); } catch { }
        var ids = index.Scenes.SelectMany(x => x.Lines).Select(l => l.Id).Distinct().Count();
        log($"{index.Scenes.Count} cutscenes, {ids} voice lines, {index.Scenes.Count(x => x.Order < Untitled)} scenes with their Theater mode title.");
        return index;
    }

    /// Voices (0x23) with their start frames, subtitles (0x15), end frame (8). A subtitle belongs to the voice starting within half a second.
    static List<CutLine> ReadScene(byte[] b, Dictionary<int, string> text)
    {
        var voices = new List<CutLine>(); var subs = new List<(int frame, int msg)>(); int end = 0;
        for (int p = 0; p + 4 <= b.Length;)
        {
            int len = BitConverter.ToUInt16(b, p), type = BitConverter.ToInt16(b, p + 2), q = p + 4;
            if (len == 0xffff || len < 4 || p + len > b.Length) break;
            if (type == 8 && len >= 6) end = BitConverter.ToInt16(b, q);
            if (type == 0x15 && len >= 12 && BitConverter.ToInt16(b, q + 6) == 0) subs.Add((BitConverter.ToInt16(b, q), BitConverter.ToUInt16(b, q + 4)));
            if (type == 0x23)
                for (int i = 0, n = BitConverter.ToUInt16(b, q); i < n && q + 4 + 32 * i + 8 <= b.Length; i++)
                {
                    int v = q + 4 + 32 * i;
                    var id = CStr(b, v + 7, 25).Replace('\\', '/'); id = id[(id.LastIndexOf('/') + 1)..];
                    if (id.Contains('.')) id = id[..id.IndexOf('.')];
                    if (Regex.IsMatch(id, @"^[\w-]+$")) voices.Add(new CutLine { Id = id, Frame = BitConverter.ToInt16(b, v + 4), Who = CutIndex.WhoOf(id) });
                }
            p += len;
        }
        voices = voices.OrderBy(v => v.Frame).ToList();
        for (int i = 0; i < voices.Count; i++)
        {
            var v = voices[i];
            var next = voices.Skip(i + 1).FirstOrDefault(x => x.Frame > v.Frame)?.Frame ?? Math.Max(end, v.Frame);
            v.Gap = Math.Round((next - v.Frame) / 30.0, 3);
            var near = subs.Where(x => Math.Abs(x.frame - v.Frame) <= 15).OrderBy(x => Math.Abs(x.frame - v.Frame)).Select(x => text.GetValueOrDefault(x.msg)).FirstOrDefault();
            v.Text = string.IsNullOrWhiteSpace(near) ? null : near;
        }
        return voices;
    }

    static void ReadPrograms(byte[] b, string world, string map, Dictionary<(string, int), HashSet<string>> into)
    {
        for (int p = 0; p + 4 <= b.Length;)
        {
            int id = BitConverter.ToInt16(b, p), len = BitConverter.ToInt16(b, p + 2);
            if (id == -1 || len < 4 || p + len > b.Length) break;
            for (int q = p + 4; q + 4 <= p + len;)
            {
                int op = BitConverter.ToInt16(b, q), n = BitConverter.ToInt16(b, q + 2);
                if (n < 0 || q + 4 + 4 * n > p + len) break;
                if (op == 12 && n > 0)
                    foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(b, q + 4, 4 * n), @"(?<!\w)\d{3}[a-z]?(?!\w)"))
                    {
                        if (!into.TryGetValue((world, id), out var set)) into[(world, id)] = set = new();
                        set.Add(map + "_" + m.Value);
                    }
                q += 4 + 4 * n;
            }
            p += len;
        }
    }

    const int Untitled = 100000;
    static readonly string[] WorldIds = "zz es tt di hb bb he al mu po lk lm dc wi nm wm ca tr eh".Split(' ');
    static void Titles(CutIndex index, string viewer, Dictionary<int, string> titles, Dictionary<(string, int), HashSet<string>> programs)
    {
        var byKey = index.Scenes.ToDictionary(s => s.Key);
        var list = new List<(int order, string title, string world, int first, int last)>();
        var d = File.Exists(viewer) ? Bar(File.ReadAllBytes(viewer)).FirstOrDefault()?.Data : null;
        if (d != null)
            for (int i = 0, n = BitConverter.ToInt32(d, 4); i < n && 8 + 12 * i + 12 <= d.Length; i++)
            {
                ushort U(int k) => BitConverter.ToUInt16(d, 8 + 12 * i + 2 * k);
                if (U(0) == 1 && U(2) < WorldIds.Length && titles.TryGetValue(U(1), out var t)) list.Add((i, t, WorldIds[U(2)], U(3), U(4)));
            }
        void Give((int order, string title, string world, int first, int last) t, int program)
        {
            if (!programs.TryGetValue((t.world, program), out var keys)) return;
            foreach (var k in keys)
                if (byKey.TryGetValue(k, out var s) && s.Title == null) { s.Title = t.title; s.Order = t.order; }
        }
        foreach (var t in list) Give(t, t.first);                                                    // exact starts win,
        foreach (var t in list) Give(t, t.last);                                                     // then exact ends,
        foreach (var t in list) for (int k = t.first + 1; k < t.last && t.last - t.first <= 4; k++) Give(t, k);   // then short runs
        foreach (var s in index.Scenes.Where(s => s.Title == null))
        {
            // 206 and 206v are takes of the same scene: borrow the title.
            string Num(CutScene x) => x.Map + x.Event[..Math.Min(3, x.Event.Length)];
            var kin = index.Scenes.FirstOrDefault(x => x.Title != null && x.Order < Untitled && !x.Title.EndsWith(')') && Num(x) == Num(s));
            s.Title = kin != null ? $"{kin.Title} (other version)" : $"Scene {s.Event} ({s.Map})";
            s.Order = kin?.Order ?? Untitled;
        }
    }
}

// ---------- the game's voice files: get, decode, write ----------
public static class CutVoice
{
    public static string ScdPath(string id) => Path.Combine(CutIndex.Dir, "voices", "original", "voice", "us", "event", id + ".win32.scd");
    public static string WavPath(string id) => Path.Combine(CutIndex.Dir, "wav", id + ".wav");
    public static string GameName(string id) => $"voice/us/event/{id}.win32.scd";

    /// Make sure these lines are in the local cache, decoded. Returns the ids the game doesn't have.
    public static List<string> Fetch(Settings s, IEnumerable<string> ids, Action<string> log)
    {
        var need = ids.Distinct().Where(i => !File.Exists(WavPath(i))).ToList();
        if (need.Count == 0) return need;
        var pull = need.Where(i => !File.Exists(ScdPath(i))).ToList();
        if (pull.Count > 0) using (Work.Part(0, 0.6, $"Copying {pull.Count} voice lines out of the game")) GameFiles.Pull(s, pull.Select(GameName), Path.Combine(CutIndex.Dir, "voices"), log);
        Directory.CreateDirectory(Path.Combine(CutIndex.Dir, "wav"));
        var vg = App.Tool("vgmstream", "vgmstream-cli.exe");
        int done = 0;
        using (Work.Part(pull.Count > 0 ? 0.6 : 0, 1, "Getting the voices ready to play"))
            Parallel.ForEach(need.Where(i => File.Exists(ScdPath(i))), new ParallelOptions { MaxDegreeOfParallelism = 4 },
                i => { App.Run(vg, $"-i -o \"{WavPath(i)}\" \"{ScdPath(i)}\"", CutIndex.Dir, log); Work.Tick(Interlocked.Increment(ref done), need.Count); });
        return need.Where(i => !File.Exists(WavPath(i))).ToList();
    }

    /// The original file with its sound swapped for pcm (48 kHz mono), as Microsoft ADPCM in the original's own block size.
    /// Never shorter than the original: the rest is silence. Our own encoder, so nothing of Microsoft's has to ship.
    public static byte[] Pack(byte[] o, short[] pcm)
    {
        int e = BitConverter.ToInt32(o, BitConverter.ToInt32(o, 0x3c));
        int size = BitConverter.ToInt32(o, e), ch = BitConverter.ToInt32(o, e + 4), codec = BitConverter.ToInt32(o, e + 12), extra = BitConverter.ToInt32(o, e + 0x18);
        int fmt = e + 0x20, align = BitConverter.ToUInt16(o, fmt + 12), n = BitConverter.ToUInt16(o, fmt + 18), start = fmt + extra;
        if (ch != 1 || codec != 12 || n != (align - 7) * 2 + 2 || BitConverter.ToInt32(o, 0x10) != o.Length)
            throw new Exception("this line is stored in a way Swap-E doesn't know");
        int blocks = Math.Max(size / align, (pcm.Length + n - 1) / n);
        var s = new short[blocks * n]; pcm.CopyTo(s, 0);
        var r = new byte[(start + blocks * align + 15) / 16 * 16];
        Array.Copy(o, r, start);
        Parallel.For(0, blocks, b => Block(s.AsSpan(b * n, n), r.AsSpan(start + b * align, align)));
        BitConverter.GetBytes(blocks * align).CopyTo(r, e);
        BitConverter.GetBytes(r.Length).CopyTo(r, 0x10);
        return r;
    }

    static readonly int[] Adapt = { 230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230 };
    static readonly int[] C1 = { 256, 512, 0, 192, 240, 460, 392 }, C2 = { 0, -256, 0, 64, 0, -208, -232 };
    static void Block(ReadOnlySpan<short> s, Span<byte> dst)
    {
        int n = s.Length; long best = long.MaxValue; int bp = 0, bd = 16;
        Span<byte> cur = stackalloc byte[n], top = stackalloc byte[n]; top.Clear();
        for (int k = 0; k < 7; k++)
        {
            int sum = 0, m = Math.Min(n, 8);
            for (int i = 2; i < m; i++) sum += Math.Abs(s[i] - ((s[i - 1] * C1[k] + s[i - 2] * C2[k]) >> 8));
            int guess = Math.Max(16, sum / (m - 2) / 3);
            for (int t = 0; t < 3; t++)
            {
                int d0 = Math.Clamp(t == 0 ? guess / 2 : t == 1 ? guess : guess * 2, 16, 32767), d = d0, a = s[1], b = s[0]; long err = 0;
                for (int i = 2; i < n && err < best; i++)
                {
                    int p = (a * C1[k] + b * C2[k]) >> 8, q = Math.Clamp((int)Math.Round((s[i] - p) / (double)d), -8, 7);
                    int v = Math.Clamp(p + q * d, -32768, 32767);
                    err += (long)(v - s[i]) * (v - s[i]); cur[i] = (byte)(q & 15); b = a; a = v; d = Math.Max(16, (Adapt[q & 15] * d) >> 8);
                }
                if (err < best) { best = err; bp = k; bd = d0; cur.CopyTo(top); }
            }
        }
        dst[0] = (byte)bp;
        BitConverter.TryWriteBytes(dst[1..], (short)bd); BitConverter.TryWriteBytes(dst[3..], s[1]); BitConverter.TryWriteBytes(dst[5..], s[0]);
        for (int i = 2, o = 7; i < n; i += 2) dst[o++] = (byte)(top[i] << 4 | top[i + 1]);
    }
}

// ---------- a cutscene mod in progress ----------
public class CutSwap
{
    public string Source { get; set; }
    public bool Silent { get; set; }
    public double OffsetDb { get; set; }
    public double GainDb { get; set; }
    public string Fit { get; set; } = "full";     // full | squeeze | trim
    public double Speed { get; set; } = 1;        // what squeezing did (1.25 = 25% faster)
    public double FullSeconds { get; set; }       // the recording without its silent ends
    public double Seconds { get; set; }           // what goes into the game, up to the last word
}

public class CutProject
{
    public string Name { get; set; }
    public bool MatchLoudness { get; set; } = true;
    public Dictionary<string, CutSwap> Swaps { get; set; } = new();

    // Kept apart from battle mods (projects\), so the two tabs can never open each other's.
    static string Root => Path.Combine(App.Root, "projects-cutscenes");
    static string Dir(string name) => Path.Combine(Root, name);
    public string RawPath(string id) => Path.Combine(Dir(Name), "processed", id + ".raw.wav");
    public string NewPath(string id) => Path.Combine(Dir(Name), "processed", id + ".wav");
    public string OutDir => Path.Combine(App.Root, "mods", ModTitle);
    public string ModTitle => Name + " (cutscenes)";

    public static CutProject Load(string name)
    {
        var f = Path.Combine(Dir(name), "project.json");
        var p = File.Exists(f) ? JsonSerializer.Deserialize<CutProject>(File.ReadAllText(f)) : new CutProject { MatchLoudness = false };      // off for a new mod (Samurai, 2026-12-29)
        p.Name = name; return p;
    }
    public void Save() { Directory.CreateDirectory(Dir(Name)); File.WriteAllText(Path.Combine(Dir(Name), "project.json"), JsonSerializer.Serialize(this, App.Json)); }
    public static IEnumerable<string> All() => Directory.Exists(Root) ? Directory.GetDirectories(Root).Select(Path.GetFileName) : Enumerable.Empty<string>();

    public static double SecondsOf(short[] s) => s.Length / (double)App.Rate;

    /// Where the voice starts and ends in a clip (3% of its peak), in samples.
    static (int a, int b) Voiced(short[] s)
    {
        int peak = 0; foreach (var v in s) peak = Math.Max(peak, Math.Abs((int)v));
        int th = Math.Max(100, peak * 3 / 100);
        int a = Array.FindIndex(s, v => Math.Abs((int)v) > th), b = Array.FindLastIndex(s, v => Math.Abs((int)v) > th);
        return a < 0 ? (0, s.Length) : (a, b + 1);
    }

    /// How long a line may last before it talks over the next one, or longer if the original already does.
    public static double Room(CutIndex index, string id) => Math.Max(index.GapOf(id), Voiced(Wav.Read(CutVoice.WavPath(id))).b / (double)App.Rate);

    public CutSwap Assign(Settings s, CutIndex index, string id, string source, Action<string> log)
    {
        if (!File.Exists(s.FfmpegPath)) throw new Exception("ffmpeg.exe not found (Settings).");
        Directory.CreateDirectory(Path.GetDirectoryName(RawPath(id)));
        var tmp = RawPath(id) + ".full.wav";
        if (App.Run(s.FfmpegPath, $"-y -v error -i \"{source}\" -vn -ac 1 -ar {App.Rate} -c:a pcm_s16le \"{tmp}\"", Path.GetTempPath(), log) != 0)
            throw new Exception("ffmpeg couldn't read " + Path.GetFileName(source));
        var pcm = Project.TrimSilence(Wav.Read(tmp));
        File.Delete(tmp);
        if (pcm.Length < App.Rate / 50) throw new Exception(Path.GetFileName(source) + " has no sound in it.");
        Wav.Write(RawPath(id), pcm);
        Swaps[id] = new CutSwap { Source = source, FullSeconds = SecondsOf(pcm) };
        return Finish(s, index, id, log);
    }

    /// raw recording -> squeezed or trimmed if asked -> loudness matched -> lined up with the original's first word.
    public CutSwap Finish(Settings s, CutIndex index, string id, Action<string> log)
    {
        var r = Swaps[id];
        if (r.Silent) return r;
        var orig = Wav.Read(CutVoice.WavPath(id)); var pcm = Wav.Read(RawPath(id));
        int lead = Math.Max(0, Voiced(orig).a - App.Rate / 100);
        int room = Math.Max(App.Rate / 10, (int)(Room(index, id) * App.Rate) - lead);
        r.Speed = 1;
        if (pcm.Length > room && r.Fit == "squeeze")
        {
            double speed = pcm.Length / (double)room; var tmp = RawPath(id) + ".fast.wav";
            // atempo changes the speed but not the pitch, so nobody turns into a chipmunk
            var f = speed.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture);
            if (App.Run(s.FfmpegPath, $"-y -v error -i \"{RawPath(id)}\" -af atempo={f} -ac 1 -ar {App.Rate} -c:a pcm_s16le \"{tmp}\"", Path.GetTempPath(), log) != 0)
                throw new Exception("ffmpeg couldn't squeeze " + Path.GetFileName(r.Source));
            pcm = Wav.Read(tmp); File.Delete(tmp); r.Speed = speed;
            if (pcm.Length > room) pcm = Cut(pcm, room, 5);          // atempo lands a few ms off
        }
        else if (pcm.Length > room && r.Fit == "trim") pcm = Cut(pcm, room, 50);
        if (MatchLoudness) { pcm = Loudness.Match(pcm, orig, r.OffsetDb, out var g); r.GainDb = g; }
        else
        {
            double m = Math.Pow(10, r.OffsetDb / 20); r.GainDb = r.OffsetDb;
            pcm = pcm.Select(v => (short)Math.Clamp(Math.Round(v * m), -32768, 32767)).ToArray();
        }
        var full = new short[lead + pcm.Length]; pcm.CopyTo(full, lead);
        r.Seconds = SecondsOf(full);
        Wav.Write(NewPath(id), full);
        Save();
        return r;
    }
    static short[] Cut(short[] s, int len, int fadeMs)
    {
        var r = s[..len]; int f = Math.Min(App.Rate * fadeMs / 1000, len);
        for (int i = 0; i < f; i++) r[len - 1 - i] = (short)(r[len - 1 - i] * i / f);
        return r;
    }

    public void MakeSilent(string id)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(NewPath(id)));
        Wav.Write(NewPath(id), new short[App.Rate / 10]);
        Swaps[id] = new CutSwap { Silent = true }; Save();
    }
    public void Clear(string id)
    {
        Swaps.Remove(id); Save();
        try { File.Delete(NewPath(id)); File.Delete(RawPath(id)); } catch { }
    }

    /// The whole scene's voices, new where swapped and original elsewhere, at the script's own times.
    public string Preview(CutScene scene, out double startsAt)
    {
        int first = scene.Lines.Min(l => l.Frame), at0 = Math.Max(0, first - 10); startsAt = at0 / 30.0;
        var mix = new List<(int at, short[] s)>();
        foreach (var l in scene.Lines)
        {
            var f = Swaps.ContainsKey(l.Id) ? NewPath(l.Id) : CutVoice.WavPath(l.Id);
            if (File.Exists(f)) mix.Add(((int)((l.Frame - at0) / 30.0 * App.Rate), Wav.Read(f)));
        }
        if (mix.Count == 0) throw new Exception("No voices to play in this scene.");
        var sum = new int[mix.Max(m => m.at + m.s.Length)];
        foreach (var (at, s) in mix) for (int i = 0; i < s.Length; i++) sum[at + i] += s[i];
        var path = Path.Combine(CutIndex.Dir, "scene-preview.wav");
        Wav.Write(path, sum.Select(v => (short)Math.Clamp(v, -32768, 32767)).ToArray());
        return path;
    }

    public int Build(Settings s, CutIndex index, Action<string> log)
    {
        using (Work.Part(0, 0.3, "Checking the original lines")) CutVoice.Fetch(s, Swaps.Keys, log);
        using var part = Work.Part(0.3, 1, "Putting your voices in"); int at = 0;
        var files = Swaps.Keys.OrderBy(k => k).ToDictionary(id => id, id =>
        {
            Work.Tick(at++, Swaps.Count);
            try { return CutVoice.Pack(File.ReadAllBytes(CutVoice.ScdPath(id)), Wav.Read(NewPath(id))); }
            catch (Exception ex) { throw new Exception($"{id}: {ex.Message}"); }
        });
        if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true);
        Directory.CreateDirectory(Path.Combine(OutDir, "voice", "us", "event"));
        static string Esc(string x) => (x ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        var sb = new StringBuilder();
        sb.AppendLine($"title: \"{Esc(ModTitle)}\"").AppendLine($"originalAuthor: \"{Esc(s.Author)}\"");
        sb.AppendLine($"description: \"Cutscene voice swap, made with E-Dustries Swap-E. Lines: {string.Join(", ", files.Keys)}\"").AppendLine("game: kh2").AppendLine("assets:");
        foreach (var (id, data) in files)
        {
            File.WriteAllBytes(Path.Combine(OutDir, "voice", "us", "event", id + ".win32.scd"), data);
            sb.AppendLine($"- name: {CutVoice.GameName(id)}").AppendLine("  method: copy").AppendLine("  source:").AppendLine($"  - name: {CutVoice.GameName(id)}");
        }
        File.WriteAllText(Path.Combine(OutDir, "mod.yml"), sb.ToString());
        log($"Mod written: {OutDir} ({files.Count} lines)");
        return files.Count;
    }

    public string Install(Settings s)
    {
        var dest = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(s.IdxImgPath)), "mods", "kh2", "Swap-E " + ModTitle);
        if (Directory.Exists(dest)) Directory.Delete(dest, true);
        Builder.CopyDir(OutDir, dest);
        return dest;
    }
}
