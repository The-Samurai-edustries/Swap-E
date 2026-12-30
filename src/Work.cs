using System.Drawing.Drawing2D;

namespace SwapE;

/// How far a background job is. The job calls Part and Tick where it really gets somewhere; the LoadCard on screen reads it.
/// AsyncLocal, so the two tabs can each have their own job, and code that runs without a window (selftests) just skips it.
public class Work
{
    static readonly AsyncLocal<Work> current = new();
    double from = 0, to = 1;
    public double Done { get; private set; }
    public string Text { get; private set; } = "";
    public static Work Begin() => current.Value = new Work();

    /// This stretch of the job fills the bar from a to b (of the part it's inside).
    public static IDisposable Part(double a, double b, string text)
    {
        var w = current.Value; if (w == null) return new End(null);
        var (f, t) = (w.from, w.to);
        w.from = f + a * (t - f); w.to = f + b * (t - f); w.Text = text; w.Reach(w.from);
        return new End(() => { w.Reach(w.to); w.from = f; w.to = t; });
    }
    public static void Tick(int done, int total)
    {
        var w = current.Value; if (w != null && total > 0) w.Reach(w.from + (w.to - w.from) * Math.Min(1, done / (double)total));
    }
    void Reach(double d) { lock (this) if (d > Done) Done = d; }
    class End : IDisposable { Action a; public End(Action a) => this.a = a; public void Dispose() { a?.Invoke(); a = null; } }
}

/// The card in the middle of a tab while a job runs. It waits a moment before showing, so quick jobs don't flash it.
/// The bar only goes as far as the job really is; the light running over it shows that Swap-E is alive.
public class LoadCard : Control
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 30 };
    readonly System.Diagnostics.Stopwatch clock = new();
    Work work; string title; double shown;
    const int Delay = 300;

    public LoadCard(Control over)
    {
        Size = new Size(460, 118); Visible = false; DoubleBuffered = true; Font = new Font("Segoe UI", 9.5f);
        SetStyle(ControlStyles.Selectable, false);
        over.Controls.Add(this);
        void Centre() => Location = new Point((over.Width - Width) / 2, (over.Height - Height) / 2);
        over.Resize += (_, _) => Centre(); Centre();
        timer.Tick += (_, _) =>
        {
            if (!Visible && clock.ElapsedMilliseconds > Delay) { Centre(); Visible = true; BringToFront(); }
            shown += (work.Done - shown) * 0.25;
            Invalidate();
        };
    }
    public void Start(string what, Work w) { title = what; work = w; shown = 0; clock.Restart(); timer.Start(); }
    public override string ToString() => $"{work?.Done:P0} real, {shown:P0} drawn, {work?.Text}";
    public void Stop() { timer.Stop(); Visible = false; }
    protected override void Dispose(bool d) { if (d) timer.Dispose(); base.Dispose(d); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Color.White);
        using (var p = new Pen(Theme.Deep, 2)) g.DrawRectangle(p, 1, 1, Width - 2, Height - 2);
        if (work == null) return;
        const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        using (var bold = new Font(Font, FontStyle.Bold)) TextRenderer.DrawText(g, title, bold, new Rectangle(18, 14, Width - 36, 22), Theme.Ink, F);
        var bar = new Rectangle(20, 46, Width - 40, 22);
        using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, bar);
        var full = new Rectangle(bar.X, bar.Y, (int)(bar.Width * Math.Clamp(shown, 0.02, 1)), bar.Height);
        using (var b = new LinearGradientBrush(bar, Theme.Slate, Theme.Deep, 90f)) g.FillRectangle(b, full);
        int x = bar.X - 90 + (int)(clock.ElapsedMilliseconds / 1400.0 % 1 * (bar.Width + 90));
        var shine = new Rectangle(x, bar.Y, 90, bar.Height);
        g.SetClip(bar);
        using (var b = new LinearGradientBrush(new Rectangle(x - 1, bar.Y, 92, bar.Height), Color.Transparent, Color.Transparent, 0f))
        {
            b.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, Theme.Pink), Color.FromArgb(150, Theme.Pink), Color.FromArgb(0, Theme.Pink) }, Positions = new[] { 0f, 0.5f, 1f } };
            g.FillRectangle(b, shine);
        }
        g.ResetClip();
        using (var p = new Pen(Theme.Slate)) g.DrawRectangle(p, bar);
        TextRenderer.DrawText(g, $"{(int)(shown * 100 + 0.5)}%", Font, new Rectangle(Width - 78, 80, 60, 22), Theme.Ink, F | TextFormatFlags.Right);
        TextRenderer.DrawText(g, work.Text.Length > 0 ? work.Text : "Working on it", Font, new Rectangle(18, 80, Width - 100, 22), Theme.Slate, F);
    }
}
