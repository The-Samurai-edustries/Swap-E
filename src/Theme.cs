using System.Drawing.Drawing2D;
using System.Reflection;

namespace SwapE;

/// Forgiving search: every word must be in there somewhere; capitals, accents and punctuation don't matter ("doesnt" finds "doesn't").
public static class Search
{
    public static string Plain(string s) => string.Concat((s ?? "").Normalize(System.Text.NormalizationForm.FormD)
        .Where(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c) || c == '-').Select(c => c == '-' ? ' ' : char.ToLowerInvariant(c)));
    public static string[] Words(string s) => Plain(s).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    public static bool Hit(string[] words, params string[] texts) { var t = Plain(string.Join(" ", texts)); return words.All(t.Contains); }
}

/// The E-Dustries look: grey diamonds and dark slate (colours from E-Dustries branding\make_branding.py), pink from Swap-E's own icon.
public static class Theme
{
    public static readonly Color Light = Color.FromArgb(201, 201, 201), Dark = Color.FromArgb(160, 160, 160),
        Slate = Color.FromArgb(78, 88, 112), Deep = Color.FromArgb(44, 45, 52), Ink = Color.FromArgb(36, 36, 38),
        Body = Color.FromArgb(232, 233, 236), Line = Color.FromArgb(222, 224, 229), Pick = Color.FromArgb(214, 220, 234), Pink = Color.FromArgb(196, 71, 184);

    /// Colours a whole tree of controls. Buttons that start with a step number ("2. Build mod") stand out in slate.
    public static void Apply(Control c)
    {
        switch (c)
        {
            case Button b:
                bool step = b.Text.Length > 1 && char.IsDigit(b.Text[0]) && b.Text[1] == '.';
                Flat(b, step ? Slate : Color.White, step ? Color.White : Ink, step ? Deep : Color.FromArgb(178, 182, 192));
                b.EnabledChanged += (_, _) => b.BackColor = b.Enabled ? (step ? Slate : Color.White) : Body;
                break;
            case ListView l: Skin(l); break;
            case TextBox t when t.Multiline: t.BackColor = Color.White; t.BorderStyle = BorderStyle.FixedSingle; break;
            case Panel or UserControl: c.BackColor = Body; break;
        }
        foreach (Control k in c.Controls) Apply(k);
    }
    public static void Flat(Button b, Color back, Color fore, Color edge)
    {
        b.FlatStyle = FlatStyle.Flat; b.BackColor = back; b.ForeColor = fore; b.UseVisualStyleBackColor = false;
        b.FlatAppearance.BorderColor = edge;
        b.FlatAppearance.MouseOverBackColor = back.GetBrightness() > 0.5 ? Pick : ControlPaint.Light(back, 0.25f);
    }

    /// One column takes whatever width the others leave.
    public static void Stretch(ListView l, int column, int min)
    {
        void Fit()
        {
            int others = l.Columns.Cast<ColumnHeader>().Where(c => c.Index != column).Sum(c => c.Width);
            int w = Math.Max(min, l.Width - SystemInformation.VerticalScrollBarWidth - 4 - others);     // room for the scroll bar, there or not
            if (l.Columns[column].Width != w) l.Columns[column].Width = w;
        }
        l.Resize += (_, _) => Fit();
        Fit();
    }

    static void Skin(ListView l)
    {
        l.OwnerDraw = true; l.GridLines = false; l.BorderStyle = BorderStyle.FixedSingle; l.BackColor = Color.White; l.ForeColor = Ink;
        typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(l, true);
        const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        l.DrawColumnHeader += (_, e) =>
        {
            // the last header paints on to the edge, so no pale strip is left over
            var r = e.ColumnIndex == l.Columns.Count - 1 ? new Rectangle(e.Bounds.X, e.Bounds.Y, l.Width, e.Bounds.Height) : e.Bounds;
            using var b = new SolidBrush(Slate); e.Graphics.FillRectangle(b, r);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, l.Font, new Rectangle(e.Bounds.X + 5, e.Bounds.Y, e.Bounds.Width - 6, e.Bounds.Height), Color.White, F);
        };
        l.DrawSubItem += (_, e) =>
        {
            var r = e.ColumnIndex == 0 ? new Rectangle(e.Bounds.X, e.Bounds.Y, l.Columns[0].Width, e.Bounds.Height) : e.Bounds;
            var back = e.Item.Selected ? Pick : e.SubItem.BackColor.IsEmpty ? l.BackColor : e.SubItem.BackColor;
            using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, r);
            using (var p = new Pen(Line)) e.Graphics.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            if (e.Item.Selected && e.ColumnIndex == 0) { using var m = new SolidBrush(Pink); e.Graphics.FillRectangle(m, r.X, r.Y, 3, r.Height); }
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, l.Font, new Rectangle(r.X + 5, r.Y, r.Width - 6, r.Height), e.SubItem.ForeColor, F);
        };
    }
}

/// The strip along the top: diamonds, the Swap-E name, the tabs, and the odd buttons on the right.
public class HeaderBar : Panel
{
    readonly Image logo;
    readonly FlowLayoutPanel left = new() { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 9, 0, 0) },
        right = new() { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 9, 6, 0) };
    readonly List<(Button b, Control page, string hint)> tabs = new();
    // the search bar: each tab keeps its own words
    readonly Panel searchBox = new() { Height = 30, BackColor = Theme.Slate };
    readonly TextBox search = new() { BorderStyle = BorderStyle.None };
    readonly Button clear = new() { Text = "✕", Dock = DockStyle.Right, Width = 28, TabStop = false, Visible = false };
    readonly System.Windows.Forms.Timer wait = new() { Interval = 250 };
    readonly Dictionary<Control, string> words = new();
    Control page;
    public event Action<Control, string> Searched;      // typing paused
    public event Action<Control> SearchEntered;         // Enter
    public void FocusSearch() { search.Focus(); search.SelectAll(); }
    public void SetSearch(string text) => search.Text = text;
    void SearchNow() { wait.Stop(); if (page == null || words.GetValueOrDefault(page, "") == search.Text) return; words[page] = search.Text; Searched?.Invoke(page, search.Text); }

    public HeaderBar(string logoPath)
    {
        Dock = DockStyle.Top; Height = 48; DoubleBuffered = true; ResizeRedraw = true;
        try { if (File.Exists(logoPath)) logo = Image.FromFile(logoPath); } catch { }
        left.Padding = new Padding(logo == null ? 8 : logo.Width + 16, 9, 0, 0);
        Controls.Add(left); Controls.Add(right); Controls.Add(searchBox);
        var inner = new Panel { BackColor = Color.White, Dock = DockStyle.Fill, Cursor = Cursors.IBeam };
        searchBox.Padding = new Padding(1); searchBox.Controls.Add(inner); inner.Controls.Add(search); inner.Controls.Add(clear);
        Theme.Flat(clear, Color.White, Theme.Slate, Color.White); clear.FlatAppearance.BorderSize = 0;
        inner.Click += (_, _) => search.Focus();
        inner.Resize += (_, _) => search.SetBounds(8, (inner.Height - search.Height) / 2, Math.Max(40, inner.Width - 40), search.Height);
        search.TextChanged += (_, _) => { clear.Visible = search.Text.Length > 0; wait.Stop(); wait.Start(); };
        wait.Tick += (_, _) => SearchNow();
        clear.Click += (_, _) => { search.Text = ""; SearchNow(); search.Focus(); };
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { SearchNow(); SearchEntered?.Invoke(page); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.Escape) { search.Text = ""; SearchNow(); e.SuppressKeyPress = true; }
        };
    }
    Button Make(string t, int w) => new() { Text = t, Width = w, Height = 30, Margin = new Padding(3, 0, 3, 0) };
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int a = left.Right + 14, w = Math.Max(80, right.Left - 14 - a), use = Math.Min(w, 480);
        searchBox.SetBounds(a + (w - use) / 2, 9, use, 30);
    }
    public void AddTab(string text, Control page, string hint)
    {
        var b = Make(text, 130); b.Click += (_, _) => Select(page);
        tabs.Add((b, page, hint)); left.Controls.Add(b);
    }
    public Button AddTool(string text, int w) { var b = Make(text, w); Theme.Flat(b, Color.White, Theme.Ink, Theme.Slate); right.Controls.Add(b); return b; }
    public void Select(Control page)
    {
        SearchNow(); this.page = page;
        search.PlaceholderText = tabs.First(t => t.page == page).hint; search.Text = words.GetValueOrDefault(page, ""); wait.Stop();
        foreach (var (b, p, _) in tabs)
        {
            bool on = p == page; p.Visible = on;
            Theme.Flat(b, on ? Theme.Deep : Color.White, on ? Color.White : Theme.Ink, on ? Theme.Deep : Theme.Slate);
        }
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Light); g.SmoothingMode = SmoothingMode.AntiAlias;
        const int S = 32, H = S / 2;
        using var d = new SolidBrush(Theme.Dark);
        for (int y = 0; y < Height + S; y += S) for (int x = 0; x < Width + S; x += S)
            g.FillPolygon(d, new[] { new Point(x - H, y), new Point(x, y - H), new Point(x + H, y), new Point(x, y + H) });
        g.SmoothingMode = SmoothingMode.None;
        using var p = new Pen(Theme.Deep, 2); g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        if (logo != null) g.DrawImage(logo, 8, (Height - logo.Height) / 2, logo.Width, logo.Height);
    }
}
