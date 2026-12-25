using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

internal sealed class HeaderWordmark : Control
{
    internal HeaderWordmark()
    {
        DoubleBuffered = true;
        Size = new Size(216, 48);
        AccessibleName = "Pursuit Lab";
        AccessibleRole = AccessibleRole.Graphic;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        SaveWindow.PaintSurround(this, e, Ink.Canvas);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var face = new SolidBrush(Ink.Text))
        using (var stripe = new SolidBrush(Ink.PoliceBlue))
        {
            g.FillPolygon(face, new[] { new Point(15, 12), new Point(42, 12), new Point(32, 28),
                new Point(21, 28), new Point(16, 36), new Point(6, 36), new Point(17, 20),
                new Point(28, 20), new Point(30, 17), new Point(12, 17) });
            g.FillPolygon(face, new[] { new Point(45, 12), new Point(55, 12), new Point(43, 31),
                new Point(61, 31), new Point(57, 36), new Point(30, 36) });
            g.FillPolygon(stripe, new[] { new Point(6, 26), new Point(52, 22),
                new Point(49, 26), new Point(3, 30) });
        }
        TextRenderer.DrawText(g, "PURSUIT LAB", Ink.Display(19), new Rectangle(75, 0, Width - 75, Height),
            Ink.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}

// One save-health indicator instead of four MD5/CRC badges. Green "Kayıt sağlam" when
// every check passes, red "Kayıtta sorun" when one fails, grey before a save is read.
// The four individual results are in its tooltip and in the window it opens.
internal sealed class HealthBadge : Control
{
    private readonly string[] names;
    private int[] states;
    private Bitmap icon;
    private bool hover;

    internal HealthBadge() : this(new[] { "MD5", "CRC1", "VERİ", "CRC2" }) {}

    internal HealthBadge(string[] checkNames)
    {
        names=(string[])checkNames.Clone();
        states=new int[names.Length];
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        TabStop = true;
        icon = GameIcons.Sized("checksums", 18);
        AccessibleRole = AccessibleRole.PushButton;
    }

    // 0 unknown, 1 ok, 2 failed: 1 when all four pass, 2 when any fails.
    internal int Overall
    {
        get { return states.Any(s => s == 2) ? 2 : states.All(s => s == 1) ? 1 : 0; }
    }

    internal string Caption
    {
        get { return Overall == 1 ? UiText.Get("Kayıt sağlam") : Overall == 2 ? UiText.Get("Kayıtta sorun") : UiText.Get("Kontrol yok"); }
    }

    internal string Details
    {
        get
        {
            return string.Join("   ·   ", names.Select((name, i) => name + " " + (states[i] == 1 ? "✓" : states[i] == 2 ? "✗" : "—")).ToArray());
        }
    }

    internal void SetStates(int[] values)
    {
        if (values == null || values.Length != names.Length || values.SequenceEqual(states)) return;
        states = (int[])values.Clone();
        AccessibleName = Caption + ". " + Details;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }

    private float flash;
    private readonly object flashClock = new object();

    // After a save: the badge lights up in its state colour and settles back.
    internal void Confirm()
    {
        if (!StudioMotion.Enabled || IsDisposed || !Visible) return;
        Motion.Finish(flashClock);
        Motion.Run(flashClock, 0, 900, Motion.OutCubic, delegate(float t) { flash = 1 - t; if (!IsDisposed) Invalidate(); }, null);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        SaveWindow.PaintSurround(this, e, Parent == null ? Ink.Canvas : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int overall = Overall;
        Color tone = overall == 1 ? Ink.Good : overall == 2 ? Ink.PoliceRed : Ink.Faint;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = EditorCard.Round(box, 6))
        using (var fill = new SolidBrush(Ink.Mix(Ink.Canvas, tone, (hover ? 0.22f : 0.12f) + 0.38f * flash)))
        using (var edge = new Pen(Focused ? Ink.AccentLit : Ink.Alpha(tone, 0.55f)))
        { g.FillPath(fill, path); g.DrawPath(edge, path); }

        // Icon and caption are centred together in the badge.
        int size = Height - 14;
        var font = Ink.Face(10, true);
        int text = TextRenderer.MeasureText(g, Caption, font, Size.Empty, TextFormatFlags.NoPadding).Width;
        int left = Math.Max(8, (Width - (size + 8 + text)) / 2);
        var mark = new Rectangle(left, (Height - size) / 2, size, size);
        if (overall == 1 && icon != null)
        {
            // The game's check mark, tinted to the state colour.
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(new ColorMatrix(new[] {
                    new float[] { tone.R / 255f, 0, 0, 0, 0 }, new float[] { 0, tone.G / 255f, 0, 0, 0 },
                    new float[] { 0, 0, tone.B / 255f, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new float[] { 0, 0, 0, 0, 1 } }));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, mark, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attributes);
            }
        }
        else
        {
            using (var ring = new SolidBrush(tone)) g.FillEllipse(ring, mark);
            TextRenderer.DrawText(g, overall == 2 ? "!" : "?", Ink.Face(9, true), mark, Ink.Canvas,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        TextRenderer.DrawText(g, Caption, font, new Rectangle(mark.Right + 8, 0, Width - mark.Right - 8, Height), tone,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Motion.Finish(flashClock);
        if (disposing && icon != null) { icon.Dispose(); icon = null; }
        base.Dispose(disposing);
    }
}

internal static class GameIcons
{
    // Search boxes (the ones carrying an inner hint), so Ctrl+F can find the one on the
    // page that is open.
    private static readonly HashSet<TextBox> SearchBoxes = new HashSet<TextBox>();

    internal static void MarkSearch(TextBox box)
    {
        if (SearchBoxes.Add(box)) box.Disposed += delegate { SearchBoxes.Remove(box); };
    }

    internal static bool FocusSearch(Control root)
    {
        if (root == null || !root.Visible) return false;
        foreach (Control child in root.Controls)
        {
            var box = child as TextBox;
            if (box != null && SearchBoxes.Contains(box) && box.Visible && box.Enabled && !box.ReadOnly)
            {
                box.Focus();
                box.SelectAll();
                return true;
            }
            if (FocusSearch(child)) return true;
        }
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);

    // Faint hint text inside an empty search box (Windows cue banner), so the box says
    // what it is for without a separate label next to it. Stays visible while focused.
    internal static void Cue(TextBox box, string text)
    {
        MarkSearch(box);
        Action set = () => SendMessage(box.Handle, 0x1501, (IntPtr)1, text);
        if (box.IsHandleCreated) set(); else box.HandleCreated += (s, e) => set();
        box.AccessibleDescription = text;
    }

    private static readonly Dictionary<Tuple<string, int, int>, Bitmap> glyphs =
        new Dictionary<Tuple<string, int, int>, Bitmap>();

    // Lets icons that could not be found be looked up again.
    internal static void RetryMissing()
    {
        foreach (var key in glyphs.Where(pair => pair.Value == null).Select(pair => pair.Key).ToList()) glyphs.Remove(key);
    }

    // Keep one normalized raster per icon and size. Controls own their copies.
    internal static Bitmap Sized(string name, int size, int? visibleSize = null)
    {
        var bitmap = CachedGlyph(name, size, visibleSize ?? size - 2);
        return bitmap == null ? null : (Bitmap)bitmap.Clone();
    }

    internal static bool Draw(Graphics graphics, string name, int x, int y, int size)
    {
        var bitmap = CachedGlyph(name, size, size - 2);
        if (bitmap == null && name == null) return false;
        if (bitmap != null) graphics.DrawImageUnscaled(bitmap, x, y);
        else using (var mark = Placeholder(size)) graphics.DrawImageUnscaled(mark, x, y);
        return true;
    }

    // For places that keep room for a picture: the game's icon, or our own mark when the icon
    // is not there (the public source has none of the game's pictures).
    internal static Bitmap Slot(string name, int size, int? visibleSize = null)
    {
        return Sized(name, size, visibleSize) ?? (name == null ? null : Placeholder(size));
    }

    // Pursuit Lab's two slanted bars.
    internal static Bitmap Placeholder(int size)
    {
        var image = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(image))
        using (var front = new SolidBrush(Ink.Muted))
        using (var back = new SolidBrush(Ink.Alpha(Ink.Muted, 0.45f)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = size;
            g.FillPolygon(front, new[] { new PointF(s * 0.40f, s * 0.20f), new PointF(s * 0.60f, s * 0.20f), new PointF(s * 0.38f, s * 0.80f), new PointF(s * 0.18f, s * 0.80f) });
            g.FillPolygon(back, new[] { new PointF(s * 0.68f, s * 0.20f), new PointF(s * 0.82f, s * 0.20f), new PointF(s * 0.60f, s * 0.80f), new PointF(s * 0.46f, s * 0.80f) });
        }
        return image;
    }

    private static Bitmap CachedGlyph(string name, int size, int visibleSize)
    {
        if (name == null) return null;
        var key = Tuple.Create(name, size, visibleSize);
        Bitmap bitmap;
        if (!glyphs.TryGetValue(key, out bitmap))
        {
            bitmap = RenderGlyph(name, size, visibleSize);
            glyphs.Add(key, bitmap);
        }
        return bitmap;
    }

    // The game art mixes transparent padding and opaque black outlines.
    // Use the white strokes as coverage, then fit their visible bounds.
    private static Bitmap RenderGlyph(string name, int canvasSize, int glyphSize)
    {
        using (var source = EditorArtwork.Read(name + ".png"))
        {
            if (source == null) return null;
            var full = new Rectangle(0, 0, source.Width, source.Height);
            using (var mask = source.Clone(full, PixelFormat.Format32bppArgb))
            {
                var pixels = mask.LockBits(full, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int left = full.Right, top = full.Bottom, right = 0, bottom = 0;
                try
                {
                    var row = new byte[full.Width * 4];
                    for (int y = 0; y < full.Height; y++)
                    {
                        var address = IntPtr.Add(pixels.Scan0, y * pixels.Stride);
                        System.Runtime.InteropServices.Marshal.Copy(address, row, 0, row.Length);
                        for (int x = 0; x < full.Width; x++)
                        {
                            int at = x * 4;
                            int light = (29 * row[at] + 150 * row[at + 1] + 77 * row[at + 2] + 128) / 256;
                            int alpha = (row[at + 3] * light + 127) / 255;
                            row[at] = row[at + 1] = row[at + 2] = 255;
                            row[at + 3] = (byte)alpha;
                            if (alpha == 0) continue;
                            left = Math.Min(left, x);
                            top = Math.Min(top, y);
                            right = Math.Max(right, x + 1);
                            bottom = Math.Max(bottom, y + 1);
                        }
                        System.Runtime.InteropServices.Marshal.Copy(row, 0, address, row.Length);
                    }
                }
                finally { mask.UnlockBits(pixels); }

                if (right <= left || bottom <= top) return null;
                var bounds = Rectangle.FromLTRB(left, top, right, bottom);
                float ratio = (float)glyphSize / Math.Max(bounds.Width, bounds.Height);
                int width = Math.Max(1, (int)Math.Round(bounds.Width * ratio));
                int height = Math.Max(1, (int)Math.Round(bounds.Height * ratio));
                var target = new Rectangle((canvasSize - width) / 2, (canvasSize - height) / 2, width, height);
                var result = new Bitmap(canvasSize, canvasSize, PixelFormat.Format32bppPArgb);
                using (var graphics = Graphics.FromImage(result))
                using (var attributes = new ImageAttributes())
                {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(mask, target, bounds.X, bounds.Y, bounds.Width, bounds.Height, GraphicsUnit.Pixel, attributes);
                }
                return result;
            }
        }
    }

    // White gear in the same flat style as the game icons (the game ships no gear).
    internal static Bitmap Gear(int size)
    {
        var result = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(result))
        using (var path = new GraphicsPath(FillMode.Alternate))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float c = size / 2f, outer = size * 0.48f, rim = size * 0.36f, hole = size * 0.15f;
            const int teeth = 8;
            var points = new PointF[teeth * 4];
            for (int i = 0; i < teeth; i++)
            {
                double a = i * Math.PI * 2 / teeth, half = Math.PI / teeth;
                double[] angles = { a - half * 0.55, a - half * 0.35, a + half * 0.35, a + half * 0.55 };
                float[] radii = { rim, outer, outer, rim };
                for (int k = 0; k < 4; k++)
                    points[i * 4 + k] = new PointF(c + (float)(Math.Cos(angles[k]) * radii[k]), c + (float)(Math.Sin(angles[k]) * radii[k]));
            }
            path.AddPolygon(points);
            path.AddEllipse(c - hole, c - hole, hole * 2, hole * 2);
            g.FillPath(Brushes.White, path);
        }
        return result;
    }
}

internal sealed partial class SaveWindow
{
    // Keyboard shortcuts, the same as in Underground 2: Ctrl+S saves, Ctrl+1 … Ctrl+6
    // open the tabs in screen order, Ctrl+F jumps to the open page's search box.
    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (redesignReady && !PursuitOpening.IsPlaying(this))
        {
            if (keys == (Keys.Control | Keys.S)) { if (apply.Enabled && apply.Visible) apply.PerformClick(); return true; }
            int tab = (int)(keys & Keys.KeyCode) - (int)Keys.D1;
            if ((keys & Keys.Modifiers) == Keys.Control && tab >= 0 && tab < NavOrder.Length)
            {
                tabs[NavOrder[tab]].PerformClick();
                return true;
            }
            if (keys == (Keys.Control | Keys.F)) { GameIcons.FocusSearch(panels[activePage]); return true; }
        }
        return base.ProcessCmdKey(ref message, keys);
    }
    private HealthBadge healthBadge;

    private static void CueBanner(TextBox box, string text) { GameIcons.Cue(box, text); }

    // Header clean-up: one health indicator, a gear for settings at the end of the
    // row, the motion switch moved into Ayarlar only, and game icons on the tabs.
    private void InitializeHeader()
    {
        healthBadge = new HealthBadge();
        healthBadge.Click += (s, e) => Run(OpenIntegrity);
        hints.SetToolTip(healthBadge, UiText.Get("Kayıt sağlığı. Ayrıntı için tıkla."));
        newSession.Controls.Add(healthBadge);
        foreach (var chip in integrityChips) chip.Visible = false;
        motionSetting.Visible = false;

        string[] tabIcons = { "cat_police", "blacklist_top_15", "cat_bonus_markers", "reset", "rival_race", "bounty" };
        for (int i = 0; i < tabs.Length && i < tabIcons.Length; i++)
        {
            var old = tabs[i].Image;
            tabs[i].Image = GameIcons.Sized(tabIcons[i], 28);
            if (old != null) old.Dispose();
        }

        // Game icons on the everyday buttons too.
        GameButton(restore, "reset");
        var review = studioFooter.Controls.OfType<Button>().FirstOrDefault(b => b.Text == UiText.Get("Değişiklikleri gör"));
        if (review != null) GameButton(review, "milestone_main");
        if (allHeatLow != null) { GameButton(allHeatLow, "heat"); allHeatLow.Width += 26; }
        if (allStrikes != null) { GameButton(allStrikes, "pol_impound_release"); allStrikes.Width += 26; }
        if (allStrikes != null && allHeatLow != null)
        {
            allStrikes.Left = allStrikes.Parent.ClientSize.Width - 24 - allStrikes.Width;
            allHeatLow.Left = allStrikes.Left - 8 - allHeatLow.Width;
        }
    }

    private static void GameButton(Button button, string icon)
    {
        if (button == null) return;
        var old = button.Image;
        button.Image = GameIcons.Sized(icon, 22);
        button.ImageAlign = ContentAlignment.MiddleCenter;
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        if (old != null) old.Dispose();
    }

    private void RefreshHealthBadge(int[] states)
    {
        if (healthBadge == null) return;
        healthBadge.SetStates(states);
        healthBadge.Visible = PursuitSettings.HealthChips;
        hints.SetToolTip(healthBadge, healthBadge.Caption + "   ·   " + healthBadge.Details + Environment.NewLine + UiText.Get("Ayrıntı için tıkla."));
    }
}
