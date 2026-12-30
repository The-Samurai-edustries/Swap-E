using System.Media;

namespace SwapE;

/// The Cutscenes tab: world -> scene -> line with its subtitle, drop a sound on it, build a mod. Layout picked by Samurai, 2026-12-29.
public class CutPane : UserControl
{
    readonly Settings settings;
    Action<string> mainLog;
    CutIndex index;
    CutProject project;
    SoundPlayer player;
    int busy;

    readonly ComboBox worldBox = new() { Width = 175, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox whoBox = new() { Width = 135, DropDownStyle = ComboBoxStyle.DropDownList };
    string[] find = Array.Empty<string>();
    readonly ComboBox modBox = new() { Width = 220 };
    readonly CheckBox loudBox = new() { Text = "Match game loudness", AutoSize = true, Margin = new Padding(10, 8, 3, 0) };
    readonly ListView scenes = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Dock = DockStyle.Left, Width = 275, ShowItemToolTips = true };
    readonly ListView list = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, GridLines = true, Dock = DockStyle.Fill, AllowDrop = true, ShowItemToolTips = true };
    readonly TextBox logBox = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    readonly TimePanel time = new() { Dock = DockStyle.Top, Height = 62 };
    readonly List<Control> busyLock = new();
    readonly Button squeezeBtn, trimBtn, fullBtn;

    static readonly Color Bad = Color.FromArgb(200, 40, 30), Good = Color.FromArgb(20, 120, 50), Mute = Color.FromArgb(110, 110, 140);
    static readonly string AllWorlds = "All worlds", Everyone = "Everyone";

    public CutPane(Settings s, Action<string> log)
    {
        settings = s; Dock = DockStyle.Fill;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 6, 6, 0), WrapContents = false };
        top.Controls.Add(Btn("1. Load cutscenes", (_, _) => LoadFromGame(), 135));
        top.Controls.Add(Lbl(" World:")); top.Controls.Add(worldBox);
        top.Controls.Add(Lbl(" Who:")); top.Controls.Add(whoBox);
        top.Controls.Add(Lbl(" Mod name:")); top.Controls.Add(modBox);
        top.Controls.Add(loudBox);

        scenes.Columns.Add("Scene", 182); scenes.Columns.Add("Swapped", 70);
        list.Columns.Add("Who", 90); list.Columns.Add("Line", 252); list.Columns.Add("Original", 60); list.Columns.Add("Next line in", 88);
        list.Columns.Add("Your sound", 100); list.Columns.Add("Status", 142);

        var side = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 190, FlowDirection = FlowDirection.TopDown, Padding = new Padding(6, 2, 6, 0), WrapContents = false, AutoScroll = true };
        side.Controls.Add(Btn("▶  Play original  (Space)", (_, _) => PlayOriginal()));
        side.Controls.Add(Btn("▶  Play new  (Enter)", (_, _) => PlayNew()));
        side.Controls.Add(Btn("▶  Play whole scene", (_, _) => PlayScene()));
        side.Controls.Add(Btn("■  Stop", (_, _) => player?.Stop()));
        side.Controls.Add(Btn("Choose new sound...", (_, _) => ChooseFile()));
        side.Controls.Add(squeezeBtn = Btn("Squeeze to fit", (_, _) => SetFit("squeeze")));
        Control Pair(Button a, Button b)
        {
            var f = new FlowLayoutPanel { Width = 174, Height = 27, Margin = new Padding(0), WrapContents = false };
            f.Controls.Add(a); f.Controls.Add(b); return f;
        }
        side.Controls.Add(Pair(trimBtn = Btn("Trim to fit", (_, _) => SetFit("trim"), 81), fullBtn = Btn("Full length", (_, _) => SetFit("full"), 81)));
        side.Controls.Add(Pair(Btn("Louder", (_, _) => Nudge(+2), 81), Btn("Quieter", (_, _) => Nudge(-2), 81)));
        side.Controls.Add(Btn("Make it silent", (_, _) => SilentSel()));
        side.Controls.Add(Btn("Back to original  (Del)", (_, _) => ClearSel()));
        side.Controls.Add(Btn("2. Build mod", (_, _) => BuildMod()));
        side.Controls.Add(Btn("3. Send to OpenKH", (_, _) => InstallMod()));

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 122, Padding = new Padding(6, 4, 6, 4) };
        bottom.Controls.Add(logBox); bottom.Controls.Add(time);
        Controls.Add(list); Controls.Add(scenes); Controls.Add(side); Controls.Add(bottom); Controls.Add(top);

        foreach (var p in CutProject.All()) if (p != "selftest") modBox.Items.Add(p);
        modBox.Text = modBox.Items.Count > 0 ? (string)modBox.Items[0] : "My cutscene voices";
        OpenProject();

        worldBox.SelectedIndexChanged += (_, _) => FillScenes();
        whoBox.SelectedIndexChanged += (_, _) => FillScenes();
        modBox.SelectedIndexChanged += (_, _) => OpenProject();
        modBox.Leave += (_, _) => OpenProject();
        loudBox.CheckedChanged += (_, _) => LoudChanged();
        scenes.SelectedIndexChanged += (_, _) => { if (scenes.SelectedItems.Count > 0) ShowScene(); };
        list.SelectedIndexChanged += (_, _) => ShowTime();
        list.DoubleClick += (_, _) => PlayOriginal();
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space) { PlayOriginal(); e.Handled = true; }
            if (e.KeyCode == Keys.Enter) { PlayNew(); e.Handled = true; }
            if (e.KeyCode == Keys.Delete) { ClearSel(); e.Handled = true; }
        };
        list.DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        list.DragOver += (_, e) => { var it = At(e); if (it != null) it.Selected = true; e.Effect = it != null && busy == 0 ? DragDropEffects.Copy : DragDropEffects.None; };
        list.DragDrop += (_, e) => { if (At(e)?.Tag is CutLine l && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) AssignFile(l, f[0]); };

        index = CutIndex.Load();
        FillFilters();
        Log(index == null ? "Press \"1. Load cutscenes\" first. It reads the game and takes a few seconds, once."
                          : "Pick a scene, then drop a sound on a line. Movies (opening, endings) can't be swapped: their voices are mixed into the soundtrack.");
        mainLog = log;                                   // from here on, so problem reports include this tab too
        Theme.Stretch(list, 1, 200); Theme.Stretch(scenes, 0, 120);
    }

    // ---------- helpers ----------
    static Label Lbl(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(3, 7, 3, 0) };
    Button Btn(string t, EventHandler h, int w = 168)
    {
        var b = new Button { Text = t, Width = w, Height = 26, Margin = new Padding(3, 1, 3, 0), TextAlign = ContentAlignment.MiddleLeft };
        b.Click += h; busyLock.Add(b); return b;
    }
    ListViewItem At(DragEventArgs e) { var p = list.PointToClient(new Point(e.X, e.Y)); return list.GetItemAt(p.X, p.Y); }
    CutLine Sel => list.SelectedItems.Count > 0 ? (CutLine)list.SelectedItems[0].Tag : null;
    CutScene Scene => scenes.SelectedItems.Count > 0 ? (CutScene)scenes.SelectedItems[0].Tag : null;
    CutSwap SwapOf(CutLine l) => l != null && project.Swaps.TryGetValue(l.Id, out var r) ? r : null;
    void Log(string s)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(s)); return; }
        logBox.AppendText($"{DateTime.Now:h:mm:ss tt}  {s}\r\n"); mainLog?.Invoke("[cutscenes] " + s);
    }
    LoadCard card;
    public bool Working => busy > 0;
    async void Busy(string what, Action work, Action after)
    {
        if (busy > 0) return;
        busy++; card ??= new LoadCard(this); card.Start(what ?? "Putting the scene together", Work.Begin());
        foreach (var c in busyLock.Concat(new Control[] { scenes, modBox, loudBox })) c.Enabled = false;
        if (what != null) Log(what + "...");
        try { await Task.Run(work); if (IsDisposed) return; card.Stop(); after?.Invoke(); }
        catch (Exception ex) { card.Stop(); Log("PROBLEM: " + ex.Message); MessageBox.Show(this, ex.Message, "Swap-E", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally
        {
            busy--;
            foreach (var c in busyLock.Concat(new Control[] { scenes, modBox, loudBox })) c.Enabled = true;
            ShowTime();
        }
    }

    // ---------- lists ----------
    void OpenProject()
    {
        var n = string.Concat((modBox.Text ?? "").Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd('.');
        if (n.Length == 0) n = "My cutscene voices";
        if (project?.Name == n) return;
        project = CutProject.Load(n);
        loudBox.Checked = project.MatchLoudness;
        if (index != null) FillScenes();
    }

    void FillFilters()
    {
        if (index == null) return;
        worldBox.Items.Clear(); whoBox.Items.Clear();
        worldBox.Items.Add(AllWorlds);
        foreach (var w in CutIndex.Worlds.Where(w => index.Scenes.Any(s => s.World == w.Key))) worldBox.Items.Add(w.Value);
        whoBox.Items.Add(Everyone);
        whoBox.Items.AddRange(index.Scenes.SelectMany(s => s.Lines).GroupBy(l => l.Who).OrderByDescending(g => g.Count()).Select(g => (object)g.Key).ToArray());
        whoBox.SelectedIndex = 0;
        worldBox.SelectedItem = CutIndex.Worlds["tt"];
    }

    /// Searching looks in every world, whatever the World box says. "Who" still counts.
    public void SetSearch(string text) { find = Search.Words(text); worldBox.Enabled = find.Length == 0; FillScenes(); }
    public void OpenFirst()
    {
        if (scenes.Items.Count == 0 || busy > 0) return;
        scenes.Items[0].Selected = true; scenes.Items[0].EnsureVisible(); list.Focus();
    }
    bool InTitle(CutScene s) => find.Length > 0 && Search.Hit(find, s.Title);
    bool Filtered => find.Length > 0 || whoBox.SelectedIndex > 0;
    bool Matches(CutLine l) =>
        (whoBox.SelectedIndex <= 0 || l.Who == (string)whoBox.SelectedItem)
        && Search.Hit(find, l.Who, l.Text, l.Id);

    void FillScenes()
    {
        if (index == null || worldBox.SelectedItem == null) return;
        var keep = Scene?.Key;
        scenes.BeginUpdate(); scenes.Items.Clear();
        bool everywhere = find.Length > 0 || worldBox.SelectedIndex == 0;
        // scenes whose title matches come first, then scenes with a matching line
        foreach (var s in index.Scenes.Where(s => (everywhere || CutIndex.Worlds[s.World] == (string)worldBox.SelectedItem)
                     && (!Filtered || s.Lines.Any(Matches) || InTitle(s) && (whoBox.SelectedIndex <= 0 || s.Lines.Any(l => l.Who == (string)whoBox.SelectedItem)))).OrderBy(s => InTitle(s) ? 0 : 1))
        {
            var it = new ListViewItem(s.Title) { Tag = s, ToolTipText = $"{s.Title}\n{CutIndex.Worlds[s.World]}, {s.Map} scene {s.Event}, {s.Lines.Count} lines" };
            it.SubItems.Add(Count(s)); scenes.Items.Add(it);
        }
        scenes.EndUpdate();
        scenes.Columns[0].Text = !Filtered ? "Scene" : scenes.Items.Count == 0 ? "Nothing found" : $"Scenes found: {scenes.Items.Count}";
        list.Items.Clear(); ShowTime();
        var again = scenes.Items.Cast<ListViewItem>().FirstOrDefault(i => ((CutScene)i.Tag).Key == keep);
        if (again != null) { again.Selected = true; again.EnsureVisible(); }
    }
    string Count(CutScene s) { int n = s.Lines.Count(l => project.Swaps.ContainsKey(l.Id)); return n == 0 ? "" : $"{n} of {s.Lines.Count}"; }

    void ShowScene()
    {
        var s = Scene; if (s == null) return;
        void Fill()
        {
            if (Scene != s) return;
            list.BeginUpdate(); list.Items.Clear();
            foreach (var l in s.Lines)
            {
                var it = new ListViewItem(l.Who) { Tag = l, UseItemStyleForSubItems = false, ToolTipText = $"{l.Text ?? "(no subtitle found)"}\n{l.Id}" + (index.UsesOf(l.Id) > 1 ? $", used in {index.UsesOf(l.Id)} scenes" : "") };
                for (int i = 0; i < 5; i++) it.SubItems.Add("");
                it.SubItems[1].Text = l.Text ?? $"(no subtitle: {l.Id})";
                if (l.Text == null) it.SubItems[1].ForeColor = Color.Gray;
                if (Filtered && Matches(l)) it.SubItems[0].BackColor = it.SubItems[1].BackColor = Color.FromArgb(255, 244, 200);
                list.Items.Add(it); Row(it);
            }
            list.EndUpdate();
            var first = list.Items.Cast<ListViewItem>().FirstOrDefault(i => Filtered && Matches((CutLine)i.Tag));
            if (first != null) { first.Selected = true; first.EnsureVisible(); }
            ShowTime();
        }
        if (s.Lines.All(l => File.Exists(CutVoice.WavPath(l.Id)))) { Fill(); return; }
        List<string> missing = null;
        Busy($"Getting \"{s.Title}\" out of the game", () => missing = CutVoice.Fetch(settings, s.Lines.Select(l => l.Id), Log), () =>
        {
            Fill();
            if (missing.Count > 0) Log($"The game has no file for: {string.Join(", ", missing)}. Those can't be swapped.");
        });
    }

    static readonly Dictionary<string, double> lengths = new();
    static double LengthOf(string id)
    {
        if (lengths.TryGetValue(id, out var v)) return v;
        var f = new FileInfo(CutVoice.WavPath(id)); if (!f.Exists) return 0;
        return lengths[id] = Math.Max(0, f.Length - 44) / 2.0 / App.Rate;
    }

    void Row(ListViewItem it)
    {
        var l = (CutLine)it.Tag; var r = SwapOf(l); var len = LengthOf(l.Id); var st = it.SubItems[5];
        it.SubItems[2].Text = len > 0 ? $"{len:0.0} s" : "missing"; it.SubItems[3].Text = $"{l.Gap:0.0} s";
        if (r == null) { it.SubItems[4].Text = ""; st.Text = "original"; st.ForeColor = Color.Gray; return; }
        if (r.Silent) { it.SubItems[4].Text = "(silence)"; st.Text = "silent"; st.ForeColor = Mute; return; }
        it.SubItems[4].Text = Path.GetFileName(r.Source);
        double over = r.Seconds - Room(l);
        st.ForeColor = over > 0.05 ? Bad : Good;
        st.Text = over > 0.05 ? $"runs over by {over:0.0} s" : r.Speed > 1.001 ? $"squeezed {r.Speed:0.00}x" : r.Fit == "trim" && r.FullSeconds > r.Seconds + 0.02 ? $"trimmed from {r.FullSeconds:0.0} s" : $"fits ({r.Seconds:0.0} s)";
    }
    readonly Dictionary<string, double> rooms = new();
    double Room(CutLine l) => rooms.TryGetValue(l.Id, out var v) ? v : rooms[l.Id] = CutProject.Room(index, l.Id);

    void Refresh(string id)
    {
        foreach (ListViewItem it in list.Items) if (((CutLine)it.Tag).Id == id) Row(it);
        foreach (ListViewItem it in scenes.Items) it.SubItems[1].Text = Count((CutScene)it.Tag);
        ShowTime();
    }

    void ShowTime()
    {
        var l = Sel; var r = SwapOf(l); var s = Scene;
        bool sound = r is { Silent: false }, tooLong = sound && l != null && r.FullSeconds > Room(l) + 0.05;
        if (busy == 0) { squeezeBtn.Enabled = tooLong && r.Fit != "squeeze"; trimBtn.Enabled = tooLong && r.Fit != "trim"; fullBtn.Enabled = sound && r.Fit != "full"; }
        var next = l == null || s == null ? null : s.Lines.FirstOrDefault(x => x.Frame > l.Frame);
        time.Set(l, l == null ? 0 : LengthOf(l.Id), sound ? r.Seconds : 0, sound && r.Seconds > Room(l) + 0.05, next);
    }

    // ---------- actions ----------
    public void LoadFromGame() => Busy("Reading the cutscenes out of the game", () => index = CutReader.Build(settings, Log), () => { rooms.Clear(); FillFilters(); FillScenes(); });

    void Play(string path)
    {
        try { player?.Stop(); player = new SoundPlayer(path); player.Play(); }
        catch (Exception ex) { Log("Can't play: " + ex.Message); }
    }
    void PlayOriginal() { if (Sel is CutLine l) Play(CutVoice.WavPath(l.Id)); }
    void PlayNew()
    {
        if (Sel is not CutLine l) return;
        if (SwapOf(l) != null) Play(project.NewPath(l.Id)); else Log("That line has no new sound yet.");
    }
    void PlayScene()
    {
        if (Scene is not CutScene s) { Log("Pick a scene first."); return; }
        string f = null; double at = 0; var p = project;
        Busy(null, () => f = p.Preview(s, out at), () => { Play(f); Log($"Playing the scene's voices with the game's timing (from {at:0} s in). No music or effects."); });
    }
    void ChooseFile()
    {
        if (Sel is not CutLine l) { Log("Pick a line first."); return; }
        using var d = new OpenFileDialog { Title = "Pick the new sound", Filter = "Sound files|*.wav;*.mp3;*.ogg;*.flac;*.m4a;*.aac;*.opus;*.wma;*.mp4;*.mkv;*.webm|All files|*.*" };
        if (d.ShowDialog(this) == DialogResult.OK) AssignFile(l, d.FileName);
    }
    void AssignFile(CutLine l, string file)
    {
        if (!File.Exists(CutVoice.WavPath(l.Id))) { Log("The game has no file for that line, so it can't be swapped."); return; }
        var p = project; CutSwap r = null;
        Busy("Converting " + Path.GetFileName(file), () => r = p.Assign(settings, index, l.Id, file, Log), () =>
        {
            Refresh(l.Id); if (!modBox.Items.Contains(p.Name)) modBox.Items.Add(p.Name);
            double over = r.Seconds - Room(l);
            Log(over > 0.05 ? $"Your clip is {over:0.0} s too long and will probably talk over the next line. Keep it, press Squeeze to fit, or press Trim to fit." : $"Fits ({r.Seconds:0.0} s). Press Enter to hear it.");
            int uses = index.UsesOf(l.Id); if (uses > 1) Log($"The game uses this line in {uses} scenes, so it changes in all of them.");
        });
    }
    void SetFit(string fit)
    {
        if (Sel is not CutLine l || SwapOf(l) is not { Silent: false } r) { Log("Pick a line with a new sound first."); return; }
        var p = project; r.Fit = fit;
        Busy(fit == "squeeze" ? "Squeezing" : fit == "trim" ? "Trimming" : "Back to full length", () => p.Finish(settings, index, l.Id, Log), () =>
        {
            Refresh(l.Id);
            if (fit == "squeeze") Log($"Sped up {r.Speed:0.00}x at the same pitch." + (r.Speed > 1.5 ? " That's a lot: it may sound rushed, a shorter take would be better." : "") + " Press Enter to hear it.");
        });
    }
    void Nudge(double db)
    {
        if (Sel is not CutLine l || SwapOf(l) is not { Silent: false } r) { Log("Pick a line with a new sound first."); return; }
        var p = project; r.OffsetDb += db;
        Busy($"{(db > 0 ? "Louder" : "Quieter")} ({r.OffsetDb:+0;-0;0} dB)", () => p.Finish(settings, index, l.Id, Log), () => { Refresh(l.Id); Log("Press Enter to hear it."); });
    }
    void SilentSel()
    {
        if (busy > 0 || Sel is not CutLine l) return;
        if (!File.Exists(CutVoice.WavPath(l.Id))) { Log("The game has no file for that line, so it can't be swapped."); return; }
        project.MakeSilent(l.Id); Refresh(l.Id);
    }
    void ClearSel() { if (busy == 0 && Sel is CutLine l) { player?.Stop(); project.Clear(l.Id); Refresh(l.Id); } }
    void LoudChanged()
    {
        if (project == null || index == null || project.MatchLoudness == loudBox.Checked) return;
        var p = project; p.MatchLoudness = loudBox.Checked; p.Save();
        Busy(p.MatchLoudness ? "Matching your lines to the game's loudness" : "Putting your lines back to their own loudness",
            () => { int at = 0; foreach (var id in p.Swaps.Keys.ToList()) { Work.Tick(at++, p.Swaps.Count); p.Finish(settings, index, id, Log); } }, () => Log("Done. Build the mod again to hear it in the game."));
    }
    void BuildMod()
    {
        if (index == null) { Log("Load the cutscenes first."); return; }
        if (project.Swaps.Count == 0) { Log("Nothing swapped yet: drop a sound on a line first."); return; }
        var p = project; Busy($"Building \"{p.ModTitle}\"", () => p.Build(settings, index, Log), () => Log("Done. Now press \"3. Send to OpenKH\"."));
    }
    void InstallMod()
    {
        if (!File.Exists(Path.Combine(project.OutDir, "mod.yml"))) { Log("Build the mod first."); return; }
        if (!File.Exists(settings.IdxImgPath)) { Log("Set the OpenKH extractor in Settings first."); return; }
        try
        {
            Log("Copied to " + project.Install(settings));
            Log(System.Diagnostics.Process.GetProcessesByName("OpenKh.Tools.ModsManager").Length > 0 ? "OpenKH Mods Manager is open: close and reopen it so it sees the mod." : "Open OpenKH Mods Manager.");
            Log($"Pick Kingdom Hearts II, tick \"Swap-E {project.ModTitle}\", then Build and Run. Theater mode is the quickest way to the scene.");
        }
        catch (Exception ex) { Log("PROBLEM: " + ex.Message); }
    }

    /// Original, yours and the next line on one time line.
    class TimePanel : Panel
    {
        CutLine line, next; double orig, mine; bool over;
        public TimePanel() { DoubleBuffered = true; ResizeRedraw = true; }
        public void Set(CutLine l, double o, double m, bool tooLong, CutLine n) { line = l; orig = o; mine = m; over = tooLong; next = n; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (line == null) { TextRenderer.DrawText(g, "Pick a line to see its timing.", Font, new Point(2, 4), Color.DimGray); return; }
            double span = Math.Max(1, Math.Max(orig, Math.Max(mine, line.Gap)) * 1.35), px = (Width - 4) / span;
            void Bar(double at, double len, int y, Color c, string t)
            {
                var r = new Rectangle(2 + (int)(at * px), y, Math.Max(2, (int)(len * px)), 18);
                using var b = new SolidBrush(c); g.FillRectangle(b, r);
                bool fits = TextRenderer.MeasureText(t, Font).Width <= r.Width;
                var tr = fits ? r : new Rectangle(r.Right + 2, y, Math.Max(0, Width - r.Right), 18);
                TextRenderer.DrawText(g, t, Font, tr, fits ? Color.White : Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            Bar(0, orig, 1, Color.FromArgb(110, 110, 110), $"original {orig:0.0} s");
            if (mine > 0) Bar(0, mine, 21, over ? Bad : Good, $"yours {mine:0.0} s");
            if (next != null) Bar(line.Gap, span - line.Gap, 41, Color.FromArgb(74, 120, 176), $"next, {line.Gap:0.0} s in: {next.Who}: {next.Text ?? next.Id}");
            else TextRenderer.DrawText(g, "Last line of the scene.", Font, new Point(2, 42), Color.DimGray);
        }
    }

    // for the headless screenshot
    public void Demo(string scene, string line)
    {
        foreach (ListViewItem it in scenes.Items) if (((CutScene)it.Tag).Key == scene) { it.Selected = true; it.EnsureVisible(); }
        foreach (ListViewItem it in list.Items) if (((CutLine)it.Tag).Id == line) { it.Selected = true; it.EnsureVisible(); }
    }
}
