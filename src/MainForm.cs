using System.Media;

namespace SwapE;

public class MainForm : Form
{
    Settings settings = Settings.Load();
    VoiceMap map;
    Project project;
    Dictionary<string, string> labels = new();

    readonly ComboBox charBox = new() { Width = 110 };
    readonly ComboBox modBox = new() { Width = 200 };
    readonly ListView list = new()
    {
        View = View.Details, FullRowSelect = true, MultiSelect = false, LabelEdit = true,
        HideSelection = false, AllowDrop = true, GridLines = true, Dock = DockStyle.Fill,
    };
    readonly TextBox logBox = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    readonly Label hint = new() { AutoSize = true, ForeColor = Color.DimGray };
    Button timelessBtn;
    readonly CheckBox timelessBox = new() { Text = "Old-cartoon sound in Timeless River", AutoSize = true, Checked = true, Margin = new Padding(12, 8, 3, 0) };
    readonly CheckBox loudBox = new() { Text = "Match game loudness", AutoSize = true, Checked = true, Margin = new Padding(12, 8, 3, 0) };
    readonly List<Control> busyLock = new();
    SoundPlayer player;

    // Ship-E pieces: "Report a problem" link + the ask-once update notice
    const string Repo = "The-Samurai-edustries/Swap-E";
    readonly Panel notice = new() { Dock = DockStyle.Top, Height = 38, BackColor = Color.FromArgb(255, 244, 214), Visible = false, Padding = new Padding(8, 4, 8, 2) };
    readonly LinkLabel reportLink = new() { Text = "Report a problem", AutoSize = true, Margin = new Padding(3, 3, 6, 0) };

    static readonly Color Bad =Color.FromArgb(200, 40, 30), Good = Color.FromArgb(20, 120, 50), Mute = Color.FromArgb(110, 110, 140);

    public MainForm()
    {
        Text = "E-Dustries Swap-E: KH2 battle voice swapper";
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(1230, 660);
        MinimumSize = new Size(820, 480);
        StartPosition = FormStartPosition.CenterScreen;

        // top bar
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 6, 6, 0), WrapContents = false };
        // riku: one bank only (eh0, The World That Never Was), found in OpenKH's kh2idx.txt name list 2026-12-04.
        // roxas = playable (tt0, the prologue); roxas_boss = Memory's Skyscraper, packed inside obj/B_EX390 (VoiceMap.EmbeddedBanks).
        // roxas_boss only shows when a real adpcmencode3.exe is in tools (the public zip can't ship Microsoft's tool).
        charBox.Items.AddRange(new object[] { "sora", "riku", "roxas" });
        if (Builder.HasAdpcmEncoder) charBox.Items.Add("roxas_boss");
        charBox.Text = "sora";
        foreach (var p in Project.All()) modBox.Items.Add(p);
        modBox.Text = modBox.Items.Count > 0 ? (string)modBox.Items[0] : "My Sora voice";
        top.Controls.Add(Lbl("Character:")); top.Controls.Add(charBox);
        top.Controls.Add(Lbl("   Mod name:")); top.Controls.Add(modBox);
        top.Controls.Add(Btn("1. Load voices from game", (_, _) => LoadFromGame(), 190));
        top.Controls.Add(Btn("Settings...", (_, _) => ShowSettings(), 90));
        timelessBox.CheckedChanged += (_, _) =>
        {
            timelessBtn.Enabled = timelessBox.Checked;
            timelessBtn.Text = timelessBox.Checked ? "▶  Play new, old-timey" : "▶  (old-timey is off)";
            if (project == null || project.TimelessFilter == timelessBox.Checked) return;
            project.TimelessFilter = timelessBox.Checked; project.Save();
            Log(timelessBox.Checked
                ? "Old-cartoon sound ON: next Build gives your new lines Timeless River's old-timey sound there (other worlds stay clean)."
                : "Old-cartoon sound OFF: next Build puts your new lines into Timeless River clean, like every other world.");
            if (File.Exists(Path.Combine(Builder.OutDir(project), "mod.yml"))) Log("Your built mod still has the old setting: press \"2. Build mod\" again.");
        };
        top.Controls.Add(timelessBox);
        loudBox.CheckedChanged += (_, _) =>
        {
            if (project == null || project.MatchLoudness == loudBox.Checked) return;
            project.MatchLoudness = loudBox.Checked; project.Save();
            RematchAll(loudBox.Checked ? "Matching your lines to the game's loudness" : "Putting your lines back to their own loudness");
        };
        top.Controls.Add(loudBox);
        charBox.Leave += (_, _) => Reload();
        charBox.SelectedIndexChanged += (_, _) => { PickModForCharacter(); Reload(); };
        modBox.Leave += (_, _) => Reload();
        modBox.SelectedIndexChanged += (_, _) => Reload();

        // line list
        list.Columns.Add("Line (F2 to rename)", 250);
        list.Columns.Add("Max length", 85);
        list.Columns.Add("Worlds", 70);
        list.Columns.Add("Replacement", 290);
        list.Columns.Add("Status", 230);
        list.AfterLabelEdit += OnRename;
        list.DoubleClick += (_, _) => PlayOriginal();
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space) { PlayOriginal(); e.Handled = true; }
            if (e.KeyCode == Keys.Enter) { PlayNew(); e.Handled = true; }
            if (e.KeyCode == Keys.Delete) { ClearSel(); e.Handled = true; }
            if (e.KeyCode == Keys.F2 && list.SelectedItems.Count > 0) list.SelectedItems[0].BeginEdit();
        };
        list.DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        list.DragOver += (_, e) =>
        {
            var it = list.GetItemAt(list.PointToClient(new Point(e.X, e.Y)).X, list.PointToClient(new Point(e.X, e.Y)).Y);
            if (it != null) { it.Selected = true; it.Focused = true; }
            e.Effect = it != null ? DragDropEffects.Copy : DragDropEffects.None;
        };
        list.DragDrop += (_, e) =>
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            var pt = list.PointToClient(new Point(e.X, e.Y));
            var it = list.GetItemAt(pt.X, pt.Y);
            if (it != null && files?.Length > 0) AssignFile((Line)it.Tag, files[0]);
        };

        // side buttons
        var side = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 190, FlowDirection = FlowDirection.TopDown, Padding = new Padding(6, 2, 6, 0), WrapContents = false, AutoScroll = true };
        side.Controls.Add(Btn("▶  Play original  (Space)", (_, _) => PlayOriginal()));
        side.Controls.Add(Btn("▶  Play new  (Enter)", (_, _) => PlayNew()));
        timelessBtn = Btn("▶  Play new, old-timey", (_, _) => PlayTimeless());
        side.Controls.Add(timelessBtn);
        side.Controls.Add(Btn("■  Stop", (_, _) => player?.Stop()));
        side.Controls.Add(Spacer());
        side.Controls.Add(Btn("Choose new sound...", (_, _) => ChooseFile()));
        side.Controls.Add(Btn("Make it silent", (_, _) => SilentSel()));
        side.Controls.Add(Btn("Back to original  (Del)", (_, _) => ClearSel()));
        side.Controls.Add(Btn("Louder  (+2 dB)", (_, _) => Nudge(+2)));
        side.Controls.Add(Btn("Quieter  (-2 dB)", (_, _) => Nudge(-2)));
        side.Controls.Add(Spacer());
        side.Controls.Add(Btn("2. Build mod", (_, _) => BuildMod()));
        side.Controls.Add(Btn("3. Send to OpenKH", (_, _) => InstallMod()));
        side.Controls.Add(Btn("Open mod folder", (_, _) => OpenModFolder()));

        // bottom log
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 150, Padding = new Padding(6) };
        hint.Dock = DockStyle.Top;
        hint.Text = "Drag any sound file (wav, mp3, ogg, flac, even a video) onto a line. Too-long sounds get trimmed with a fade. Lines you don't touch keep the original voice.";
        bottom.Controls.Add(logBox); bottom.Controls.Add(hint);

        Controls.Add(list); Controls.Add(side); Controls.Add(bottom); Controls.Add(top);

        // E-Dustries branding (art made with E-ditor: specs swap-e-banner / swap-e-icon / mochi-headset)
        try { Icon = new Icon(Path.Combine(App.Root, "assets", "swap-e.ico")); } catch { }
        var bannerPath = Path.Combine(App.Root, "assets", "banner.png");
        if (File.Exists(bannerPath))
        {
            var banner = new PictureBox
            {
                Dock = DockStyle.Top, Height = 130, SizeMode = PictureBoxSizeMode.Normal,
                Image = Image.FromFile(bannerPath), BackColor = Color.FromArgb(201, 201, 201),
            };
            Controls.Add(banner);
            ClientSize = new Size(ClientSize.Width, 680);    // fits a 1280x720 screen with the title bar
            bottom.Height = 112;
        }

        // notice bar sits right under the button bar; version + report link along the bottom edge
        Controls.Add(notice);
        Controls.SetChildIndex(notice, Controls.GetChildIndex(top));
        var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 22, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 0, 4, 0) };
        reportLink.LinkClicked += (_, _) => ReportProblem();
        foot.Controls.Add(reportLink);
        foot.Controls.Add(new Label { Text = "Swap-E " + EDustries.Ship.AppVersion() + "   ·", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 3, 3, 0) });
        Controls.Add(foot);
        bottom.Height -= 22;

        Shown += (_, _) =>
        {
            UpdateCheckOnStart();
            settings.AutoDetect(); settings.Save();
            Log("Game: " + (Settings.IsGame(settings.GamePath) ? settings.GamePath : "NOT FOUND (Settings...)"));
            if (!File.Exists(settings.IdxImgPath)) Log("OpenKH extractor not set yet: Settings... > pick OpenKh.Command.IdxImg.exe in your OpenKH Apps folder.");
            Reload();
        };
    }

    // ---------- helpers ----------
    static Label Lbl(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(3, 7, 3, 0) };
    Button Btn(string t, EventHandler h, int w = 168)
    {
        var b = new Button { Text = t, Width = w, Height = 27, Margin = new Padding(3, 1, 3, 1), TextAlign = ContentAlignment.MiddleLeft };
        b.Click += h; busyLock.Add(b); return b;
    }
    static Control Spacer() => new Label { Height = 2, Width = 10, Margin = new Padding(0) };
    string Character => string.IsNullOrWhiteSpace(charBox.Text) ? "sora" : charBox.Text.Trim().ToLowerInvariant();
    string ModName
    {
        get
        {
            var n = string.Concat((modBox.Text ?? "").Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return n.Length == 0 ? "My Sora voice" : n;
        }
    }
    Line Sel => list.SelectedItems.Count > 0 ? (Line)list.SelectedItems[0].Tag : null;

    void Log(string s)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(s)); return; }
        logBox.AppendText($"{DateTime.Now:HH:mm:ss}  {s}\r\n");
    }

    async void Busy(string what, Action work, Action after = null)
    {
        foreach (var c in busyLock) c.Enabled = false;
        UseWaitCursor = true;
        Log(what + "...");
        try { await Task.Run(work); after?.Invoke(); }
        catch (Exception ex) { Log("PROBLEM: " + ex.Message); MessageBox.Show(this, ex.Message, "Swap-E", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { foreach (var c in busyLock) c.Enabled = true; timelessBtn.Enabled = timelessBox.Checked; UseWaitCursor = false; }
    }

    // ---------- data ----------
    void Reload()
    {
        map = VoiceMap.Load(Character);
        labels = Labels.Load(Character);
        if (project == null || project.Name != ModName || project.Character != Character)
        {
            project = Project.Load(ModName);
            project.Character = Character;
        }
        timelessBox.Checked = project.TimelessFilter;
        loudBox.Checked = project.MatchLoudness;
        Fill();
        if (map == null) Log($"No {Character} voices loaded yet: press \"1. Load voices from game\".");
        else Log($"{Character}: {map.Lines.Count} lines in {map.SlotCount.Count} world bank(s) ({string.Join(" ", map.SlotCount.Keys.OrderBy(k => k))}).");

        // Lines made before loudness matching existed (no raw clip yet): match them once, automatically.
        if (map != null && project.MatchLoudness && map.Lines.Any(l => NeedsUpgrade(l)))
            RematchAll("Matching your older lines to the game's loudness", NeedsUpgrade);
    }

    readonly HashSet<string> upgradeTried = new();
    bool NeedsUpgrade(Line l) =>
        project.Replacements.TryGetValue(l.Key, out var r) && !r.Silent && !File.Exists(project.RawPath(l.Key))
        && upgradeTried.Add(project.Name + "/" + l.Key);

    void RematchAll(string what, Func<Line, bool> which = null)
    {
        if (map == null) return;
        var p = project; var lines = map.Lines.Where(l => p.Replacements.ContainsKey(l.Key) && (which == null || which(l))).ToList();
        if (lines.Count == 0) return;
        int failed = 0;
        Busy($"{what} ({lines.Count} lines)", () => { foreach (var l in lines) if (!p.Rematch(settings, l, Log)) failed++; }, () =>
        {
            Fill();
            if (failed > 0) Log($"{failed} line(s) couldn't be redone: their original sound file is gone. Drop them in again.");
            Log("Done. The status column shows how much each line was turned up or down. Build the mod again to hear it in-game.");
        });
    }

    void Nudge(double db)
    {
        if (Sel is not Line l || !project.Replacements.TryGetValue(l.Key, out var r) || r.Silent) { Log("Pick a line with a new sound first."); return; }
        r.OffsetDb += db;
        var p = project; bool ok = true;
        Busy($"{(db > 0 ? "Louder" : "Quieter")} ({r.OffsetDb:+0;-0;0} dB vs the game)", () => ok = p.Rematch(settings, l, Log), () =>
        {
            if (ItemOf(l) is ListViewItem it) UpdateRow(it);
            Log(ok ? "Press Enter to hear it." : "Couldn't redo it: its original sound file is gone. Drop it in again.");
        });
    }

    /// A mod holds one character's lines. Switching character moves off a mod made for someone else:
    /// to that character's first mod, or a new "My Riku voice".
    void PickModForCharacter()
    {
        string ch = Character;
        var saved = Project.All().Select(Project.Load).ToList();
        if (saved.FirstOrDefault(p => p.Name == ModName) is Project cur && cur.Character == ch) return;
        if (saved.FirstOrDefault(p => p.Name == ModName) == null && !ModName.StartsWith("My ")) return;
        modBox.Text = saved.FirstOrDefault(p => p.Character == ch)?.Name ?? $"My {char.ToUpper(ch[0]) + ch[1..]} voice";
    }

    string LabelOf(Line l, int index) =>
        labels.TryGetValue(l.Key, out var n) && !string.IsNullOrWhiteSpace(n) ? n
        : l.Uses.Count == 1 ? $"#{index:00}  (only in {l.RefWorld}, slot {l.RefSlot})"
        : $"#{index:00}  ({l.RefWorld} slot {l.RefSlot})";

    void Fill()
    {
        list.BeginUpdate();
        list.Items.Clear();
        if (map != null)
        {
            int i = 0;
            foreach (var l in map.Lines)
            {
                i++;
                var worlds = l.Uses.Select(u => u.World).Distinct().Count();
                var it = new ListViewItem(LabelOf(l, i)) { Tag = l, UseItemStyleForSubItems = false };
                it.SubItems.Add($"{l.Seconds:0.00} s");
                it.SubItems.Add(worlds.ToString());
                it.SubItems.Add("");
                it.SubItems.Add("");
                list.Items.Add(it);
                UpdateRow(it);
            }
        }
        list.EndUpdate();
    }

    void UpdateRow(ListViewItem it)
    {
        var l = (Line)it.Tag;
        project.Replacements.TryGetValue(l.Key, out var r);
        var status = it.SubItems[4];
        if (r == null) { it.SubItems[3].Text = ""; status.Text = "original"; status.ForeColor = Color.Gray; }
        else if (r.Silent) { it.SubItems[3].Text = "(silence)"; status.Text = "silent"; status.ForeColor = Mute; }
        else
        {
            it.SubItems[3].Text = Path.GetFileName(r.Source);
            var secs = r.Samples / (double)App.Rate;
            status.Text = (r.Trimmed ? $"TRIMMED: was {secs:0.00} s" : $"fits ({secs:0.00} s)")
                + (Math.Abs(r.GainDb) >= 0.1 ? $"  {r.GainDb:+0.0;-0.0} dB" : "");
            status.ForeColor = r.Trimmed ? Bad : Good;
        }
    }

    ListViewItem ItemOf(Line l) => list.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag == l);

    // ---------- actions ----------
    void LoadFromGame()
    {
        var ch = Character;
        Busy($"Pulling {ch}'s battle voices out of the game", () =>
        {
            int n = Extractor.Extract(settings, ch, Log);
            if (n == 0) throw new Exception($"No voice/us/battle/*_{ch}.win32.scd files found in the game.");
            Analyzer.Analyze(ch, Log);
        }, () => { project = null; Reload(); });
    }

    void Play(string path)
    {
        try { player?.Stop(); player = new SoundPlayer(path); player.Play(); }
        catch (Exception ex) { Log("Can't play: " + ex.Message); }
    }
    void PlayOriginal() { if (Sel is Line l) Play(VoiceMap.ClipPath(Character, l.RefWorld, l.RefSlot)); }
    void PlayNew()
    {
        if (Sel is not Line l) return;
        if (project.Replacements.ContainsKey(l.Key) && File.Exists(project.ProcessedPath(l.Key))) Play(project.ProcessedPath(l.Key));
        else Log("That line has no replacement yet.");
    }

    void PlayTimeless()
    {
        if (Sel is not Line l) return;
        if (!project.Replacements.TryGetValue(l.Key, out var r) || r.Silent || !File.Exists(project.ProcessedPath(l.Key)))
        { Log("That line has no replacement yet."); return; }
        try
        {
            var prev = Timeless.PreviewPath(project, l.Key);
            Wav.Write(prev, Timeless.Apply(Wav.Read(project.ProcessedPath(l.Key))));
            Play(prev);
            if (!l.Uses.Any(u => Timeless.IsTimelessWorld(u.World))) Log("(This line isn't in Timeless River, so the game won't use the old-timey version.)");
        }
        catch (Exception ex) { Log("Can't preview: " + ex.Message); }
    }

    void ChooseFile()
    {
        if (Sel is not Line l) { Log("Pick a line first."); return; }
        using var d = new OpenFileDialog { Title = "Pick the new sound", Filter = "Sound files|*.wav;*.mp3;*.ogg;*.flac;*.m4a;*.aac;*.opus;*.wma;*.mp4;*.mkv;*.webm|All files|*.*" };
        if (d.ShowDialog(this) == DialogResult.OK) AssignFile(l, d.FileName);
    }

    void AssignFile(Line l, string file)
    {
        Replacement r = null;
        Busy("Converting " + Path.GetFileName(file), () => r = project.Assign(settings, l, file, Log), () =>
        {
            if (ItemOf(l) is ListViewItem it) UpdateRow(it);
            Log(r.Trimmed ? $"Too long ({r.Samples / (double)App.Rate:0.00} s): trimmed to {l.Seconds:0.00} s with a fade. Press Enter to hear it."
                          : $"Fits ({r.Samples / (double)App.Rate:0.00} s of {l.Seconds:0.00} s).");
        });
    }

    void SilentSel() { if (Sel is Line l) { project.MakeSilent(l); UpdateRow(ItemOf(l)); } }
    void ClearSel() { if (Sel is Line l) { project.Clear(l); UpdateRow(ItemOf(l)); } }

    void OnRename(object s, LabelEditEventArgs e)
    {
        if (e.Label == null) return;
        var l = (Line)list.Items[e.Item].Tag;
        if (string.IsNullOrWhiteSpace(e.Label)) { labels.Remove(l.Key); e.CancelEdit = true; BeginInvoke(Fill); }
        else labels[l.Key] = e.Label.Trim();
        Labels.Save(Character, labels);
    }

    void BuildMod()
    {
        if (map == null) { Log("Load the voices from the game first."); return; }
        if (project.Replacements.Count == 0) { Log("Nothing swapped yet: drag a sound onto a line first."); return; }
        var p = project; var m = map; var lb = labels;
        Busy($"Building \"{p.Name}\"", () => Builder.Build(settings, p, m, lb, Log),
            () => Log("Done. Press \"3. Put in OpenKH\", then enable it in OpenKH Mods Manager and Build + Run."));
    }

    void InstallMod()
    {
        if (!File.Exists(Path.Combine(Builder.OutDir(project), "mod.yml"))) { Log("Build the mod first."); return; }
        if (!File.Exists(settings.IdxImgPath)) { Log("Set the OpenKH folder in Settings first."); return; }
        try
        {
            var dest = Builder.Install(settings, project);
            Log("Copied to " + dest);
            var mgr = Path.Combine(Path.GetDirectoryName(settings.IdxImgPath), "OpenKh.Tools.ModsManager.exe");
            if (System.Diagnostics.Process.GetProcessesByName("OpenKh.Tools.ModsManager").Length > 0)
                Log("OpenKH Mods Manager is already open: close and reopen it so it sees the new mod.");
            else if (File.Exists(mgr))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(mgr) { WorkingDirectory = Path.GetDirectoryName(mgr), UseShellExecute = true });
                Log("Opening OpenKH Mods Manager...");
            }
            Log("In the Mods Manager: switch the game to Kingdom Hearts II, tick \"Swap-E " + project.Name + "\", then Build and Run.");
        }
        catch (Exception ex) { Log("PROBLEM: " + ex.Message); }
    }

    void OpenModFolder()
    {
        var d = Builder.OutDir(project);
        if (!Directory.Exists(d)) d = App.Root;
        System.Diagnostics.Process.Start("explorer.exe", $"\"{d}\"");
    }

    // ---------- Ship-E: report + update notice ----------
    void ReportProblem()
    {
        reportLink.Enabled = false;
        Log("Getting Install-E-r's results for the report...");
        var details = string.Join("\n", logBox.Lines.Where(l => l.Trim().Length > 0).TakeLast(25));
        Task.Run(() => EDustries.Ship.InstallErScan(App.Root)).ContinueWith(t => BeginInvoke(() =>
        {
            EDustries.Ship.Open(EDustries.Ship.ReportUrl(Repo, "Swap-E", EDustries.Ship.AppVersion(), t.Result, details));
            Log("Opened a \"Report a problem\" page on GitHub in your browser. Nothing is sent until you read it and press Submit there.");
            reportLink.Enabled = true;
        }));
    }

    void ShowNotice(string text, string yes, Action onYes, string no, Action onNo)
    {
        notice.Controls.Clear();
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        row.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(3, 7, 10, 0) });
        var y = new Button { Text = yes, AutoSize = true, Height = 27 };
        y.Click += (_, _) => { notice.Visible = false; onYes(); };
        var n = new Button { Text = no, AutoSize = true, Height = 27 };
        n.Click += (_, _) => { notice.Visible = false; onNo?.Invoke(); };
        row.Controls.Add(y); row.Controls.Add(n);
        notice.Controls.Add(row);
        notice.Visible = true;
    }

    void UpdateCheckOnStart()
    {
        if (settings.CheckUpdates == null)
            ShowNotice("Check GitHub for new Swap-E versions when it starts? It only asks for the newest version number, nothing about you.",
                "Yes, check", () => { settings.CheckUpdates = true; settings.Save(); Log("Update check on (Settings... to change)."); CheckForUpdate(); },
                "No thanks", () => { settings.CheckUpdates = false; settings.Save(); Log("Update check off (Settings... to change)."); });
        else if (settings.CheckUpdates == true) CheckForUpdate();
    }

    async void CheckForUpdate()
    {
        var r = await EDustries.Ship.CheckLatestAsync(Repo, EDustries.Ship.AppVersion());
        if (r == null || IsDisposed) return;
        ShowNotice($"Swap-E {r.Version} is out (you have {EDustries.Ship.AppVersion()}).",
            "Open download page", () => EDustries.Ship.Open(r.Url), "Not now", null);
    }

    void ShowSettings()
    {
        using var f = new SettingsForm(settings);
        if (f.ShowDialog(this) == DialogResult.OK) { settings.Save(); Log("Settings saved."); }
    }
}

public class SettingsForm : Form
{
    public SettingsForm(Settings s)
    {
        Text = "Swap-E settings"; Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(720, 262); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(8) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        TextBox Row(string label, string val, Func<string> browse)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 0) });
            var tb = new TextBox { Text = val, Dock = DockStyle.Fill };
            t.Controls.Add(tb);
            if (browse != null) { var b = new Button { Text = "Browse..." }; b.Click += (_, _) => { var r = browse(); if (r != null) tb.Text = r; }; t.Controls.Add(b); }
            else t.Controls.Add(new Label());
            return tb;
        }
        string PickFolder() { using var d = new FolderBrowserDialog(); return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null; }
        string PickExe(string name) { using var d = new OpenFileDialog { Filter = name + "|" + name }; return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null; }
        var game = Row("KH HD 1.5+2.5 folder", s.GamePath, PickFolder);
        var idx = Row("OpenKh.Command.IdxImg.exe", s.IdxImgPath, () => PickExe("OpenKh.Command.IdxImg.exe"));
        var ff = Row("ffmpeg.exe", s.FfmpegPath, () => PickExe("ffmpeg.exe"));
        var au = Row("Mod author name", s.Author, null);
        var upd = new CheckBox { Text = "Check GitHub for new Swap-E versions at start (only asks for the newest version number)", AutoSize = true, Checked = s.CheckUpdates == true, Margin = new Padding(3, 8, 3, 0) };
        t.Controls.Add(new Label()); t.Controls.Add(upd); t.Controls.Add(new Label());
        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, Width = 90 };
        ok.Click += (_, _) => { s.GamePath = game.Text.Trim(); s.IdxImgPath = idx.Text.Trim(); s.FfmpegPath = ff.Text.Trim(); s.Author = au.Text.Trim(); s.CheckUpdates = upd.Checked; };
        t.Controls.Add(new Label()); t.Controls.Add(new Label()); t.Controls.Add(ok);
        AcceptButton = ok;
        Controls.Add(t);
    }
}
