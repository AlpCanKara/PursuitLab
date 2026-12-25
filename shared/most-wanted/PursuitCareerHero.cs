using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

// Career dossier: the banner at the top of the overview. It reads like the game's
// Blacklist screen rather than a table of numbers: the driver's name in the condensed
// italic, the rival currently being chased with their portrait fading in from the
// right, the three things the game asks for before the rival race (race wins, police
// goals, bounty), and the active car's heat as five slanted bars.
internal sealed class CareerHero : Control
{
    private static CultureInfo UiCulture { get { return UiText.Culture; } }

    internal sealed class Meter
    {
        internal string Label, Value;
        internal float Fill;      // 0..1
        internal int Segments;    // 0 = continuous bar
        internal bool Met;
    }

    private string alias = "", rivalLine = "", carLine = "";
    private int rank;
    private float heat;            // 0 = unknown, else 1..5
    private Meter[] meters = new Meter[0];
    private Bitmap portrait, scaled;
    private int portraitRank = -1;
    private float grow = 1f;       // meters fill in when a save is loaded

    internal CareerHero()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Graphic;
    }

    internal void Show(string name, int rivalRank, string rival, string car, float heatLevel, Meter[] values, bool animate)
    {
        bool changed = alias != name || rank != rivalRank || carLine != car || heat != heatLevel ||
            meters.Length != values.Length || meters.Zip(values, (a, b) => a.Value != b.Value || a.Fill != b.Fill).Any(x => x);
        if (!changed) return;
        alias = name; rank = rivalRank; rivalLine = rival; carLine = car; heat = heatLevel; meters = values;
        AccessibleName = name + " · " + rival + " · " + string.Join(", ", values.Select(m => m.Label + " " + m.Value).ToArray());
        if (rank != portraitRank) LoadPortrait();
        Motion.Finish(this);
        if (animate && StudioMotion.Enabled && Visible)
        {
            grow = 0;
            Motion.Run(this, 80, 700, Motion.OutQuint, delegate(float t) { grow = t; if (!IsDisposed) Invalidate(); }, null);
        }
        else grow = 1;
        Invalidate();
    }

    private void LoadPortrait()
    {
        portraitRank = rank;
        if (portrait != null) portrait.Dispose();
        portrait = rank >= 1 && rank <= 15 ? EditorArtwork.Read("rival_" + rank.ToString("D2") + "_hero_fg.png") : null;
        DropScaled();
    }

    private void DropScaled() { if (scaled != null) { scaled.Dispose(); scaled = null; } }

    protected override void OnResize(EventArgs args) { base.OnResize(args); DropScaled(); }

    private bool Wide { get { return Width >= 820; } }

    // The portrait is resampled once per size, not on every frame of the meter animation.
    private Bitmap ScaledPortrait()
    {
        if (portrait == null || !Wide) return null;
        if (scaled != null) return scaled;
        int height = Height - 2;
        int width = portrait.Width * height / portrait.Height;
        scaled = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(portrait, 0, 0, width, height);
        }
        FadeEdges(scaled);
        figureLeft = VisibleLeft(scaled, 10, Math.Min(scaled.Height, 112));
        return scaled;
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        SaveWindow.PaintSurround(this, args, Parent == null ? Ink.Surface : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var card = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = EditorCard.Round(card, 12))
        {
            using (var fill = new LinearGradientBrush(card, Ink.Mix(Ink.Raised, Ink.AccentDim, 0.35f), Ink.Raised, 0f))
                g.FillPath(fill, path);
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            DrawBackdrop(g);
            g.Restore(state);
            using (var edge = new Pen(Ink.Line)) g.DrawPath(edge, path);
        }

        int left = 30;
        // Ribbon in the top-left corner, slanted like the game's menu tabs.
        var ribbonFont = Ink.Face(8, true);
        string ribbon = UiText.Get("KARİYER DOSYASI");
        int ribbonWidth = TextRenderer.MeasureText(ribbon, ribbonFont).Width + 26;
        using (var accent = new SolidBrush(Ink.Accent))
            g.FillPolygon(accent, new[] { new Point(left - 6, 20), new Point(left + ribbonWidth, 20),
                new Point(left + ribbonWidth - 8, 40), new Point(left - 14, 40) });
        TextRenderer.DrawText(g, ribbon, ribbonFont, new Rectangle(left - 6, 20, ribbonWidth - 6, 20), Ink.OnAccent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // Text runs up to where the portrait's figure starts (its faded left third may
        // sit under the text), so narrow windows keep full labels.
        var portraitImage = ScaledPortrait();
        int textRight = portraitImage == null ? Width - 20 : Math.Min(Width * 70 / 100, Width - 10 - portraitImage.Width * 2 / 3);
        int textWidth = textRight - left;
        var name = Ink.Display(38);
        TextRenderer.DrawText(g, alias.Length == 0 ? "—" : alias.ToUpperInvariant(), name, new Rectangle(left - 4, 46, textWidth, 62), Ink.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, rivalLine, Ink.Face(11, true), new Rectangle(left, 110, textWidth, 22), Ink.AccentLit,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        DrawMeters(g, left, 148, textWidth);
    }

    // Rival portrait on the right, melting into the card, with a speed-line streak behind it.
    private void DrawBackdrop(Graphics g)
    {
        using (var streak = new SolidBrush(Ink.Alpha(Ink.Accent, 0.07f)))
        {
            int x = Width * 52 / 100;
            g.FillPolygon(streak, new[] { new Point(x, Height), new Point(x + 90, 0), new Point(x + 150, 0), new Point(x + 60, Height) });
            g.FillPolygon(streak, new[] { new Point(x + 120, Height), new Point(x + 210, 0), new Point(x + 230, 0), new Point(x + 140, Height) });
        }
        var image = ScaledPortrait();
        if (image == null) return;
        int right = Width - 10;
        int left = right - image.Width;
        // The rival's rank, huge and faint, beside the figure. The portrait's left side is
        // faded (see FadeEdges), so a number tucked under it showed through the face.
        // It now ends a clear gap before the first visible pixel of the figure at the
        // number's height, measured from each portrait (heads sit in different places).
        if (rank > 0)
        {
            var rankFont = Ink.Display(56);
            string text = "#" + rank;
            int width = TextRenderer.MeasureText(g, text, rankFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            int end = left + figureLeft - 44;   // a clear gap, never touching the hair or face
            TextRenderer.DrawText(g, text, rankFont, new Point(end - width, 14),
                Color.FromArgb(48, 56, 74), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        // The fade into the card is baked into the picture's own alpha (see FadeEdges),
        // so nothing is painted over the rank.
        g.DrawImage(image, left, Height - image.Height);
    }

    // Column of the first clearly visible pixel (after the fade) between two rows: where
    // the figure starts at the height of the rank number.
    private int figureLeft;

    private static int VisibleLeft(Bitmap bitmap, int top, int bottom)
    {
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new byte[data.Stride * bitmap.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            int best = bitmap.Width / 3;
            for (int y = Math.Max(0, top); y < Math.Min(bitmap.Height, bottom); y++)
                for (int x = 0; x < best; x++)
                    if (pixels[y * data.Stride + x * 4 + 3] >= 28) { best = x; break; }
            return best;
        }
        finally { bitmap.UnlockBits(data); }
    }

    // Left side and bottom edge fade to transparent, so the portrait melts into the card.
    private static void FadeEdges(Bitmap bitmap)
    {
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new byte[data.Stride * bitmap.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            float fadeWidth = bitmap.Width * 0.6f, fadeHeight = 60f;
            for (int y = 0; y < bitmap.Height; y++)
            {
                float vertical = 0.1f + 0.9f * Math.Min(1f, (bitmap.Height - y) / fadeHeight);
                for (int x = 0; x < bitmap.Width; x++)
                {
                    float h = Math.Min(1f, x / fadeWidth);
                    float k = h * h * (3 - 2 * h) * vertical;   // smoothstep
                    if (k >= 1f) continue;
                    int i = y * data.Stride + x * 4;
                    for (int c = 0; c < 4; c++) pixels[i + c] = (byte)(pixels[i + c] * k);
                }
            }
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally { bitmap.UnlockBits(data); }
    }

    private void DrawMeters(Graphics g, int left, int top, int width)
    {
        int count = meters.Length + 1;   // + heat
        int gap = 22;
        int cell = Math.Max(110, (width - (count - 1) * gap) / count);
        int x = left;
        foreach (var meter in meters)
        {
            DrawMeter(g, meter, x, top, cell);
            x += cell + gap;
        }
        DrawHeat(g, x, top, Math.Min(cell, Width - x - 20));
    }

    private void DrawMeter(Graphics g, Meter meter, int x, int y, int width)
    {
        var flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, meter.Label, Ink.Face(8, true), new Rectangle(x, y, width, 16), Ink.Muted, flags);
        Color color = meter.Met ? Ink.Good : Ink.AccentLit;
        TextRenderer.DrawText(g, meter.Value, Ink.Face(14, true), new Rectangle(x, y + 16, width - 20, 30), Ink.Text, flags);
        if (meter.Met)
            using (var tick = new Pen(Ink.Good, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(tick, new[] { new PointF(x + width - 16, y + 31), new PointF(x + width - 11, y + 36), new PointF(x + width - 2, y + 25) });
        int barTop = y + 52;
        float fill = Math.Max(0, Math.Min(1, meter.Fill)) * grow;
        if (meter.Segments > 1 && meter.Segments <= 16)
        {
            // One slanted block per required win or goal, like the game's tally.
            float step = (width + 4f) / meter.Segments;
            int lit = (int)Math.Round(fill * meter.Segments);
            for (int i = 0; i < meter.Segments; i++)
            {
                float bx = x + i * step;
                using (var brush = new SolidBrush(i < lit ? color : Ink.Field))
                    g.FillPolygon(brush, new[] { new PointF(bx + 3, barTop), new PointF(bx + step - 2, barTop),
                        new PointF(bx + step - 5, barTop + 8), new PointF(bx, barTop + 8) });
            }
            return;
        }
        using (var track = new SolidBrush(Ink.Field)) g.FillRectangle(track, x, barTop, width, 8);
        if (fill > 0)
            using (var brush = new LinearGradientBrush(new Rectangle(x, barTop, width, 8), Ink.Mix(color, Ink.Raised, 0.35f), color, 0f))
                g.FillRectangle(brush, x, barTop, width * fill, 8);
    }

    // Heat: five slanted bars filling from blue to police red.
    private void DrawHeat(Graphics g, int x, int y, int width)
    {
        if (width < 90) return;
        var flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, UiText.Get("HEAT  ·  AKTİF ARAÇ"), Ink.Face(8, true), new Rectangle(x, y, width, 16), Ink.Muted, flags);
        string value = heat <= 0 ? "—" : "x" + heat.ToString("0.0", UiCulture);
        TextRenderer.DrawText(g, value, Ink.Face(14, true), new Rectangle(x, y + 16, width, 30), heat >= 4 ? Ink.PoliceRed : Ink.Text, flags);
        float step = (width + 4f) / 5;
        float level = heat * grow;
        for (int i = 0; i < 5; i++)
        {
            float part = Math.Max(0, Math.Min(1, level - i));
            float bx = x + i * step;
            var shape = new[] { new PointF(bx + 3, y + 52), new PointF(bx + step - 2, y + 52),
                new PointF(bx + step - 5, y + 60), new PointF(bx, y + 60) };
            using (var track = new SolidBrush(Ink.Field)) g.FillPolygon(track, shape);
            if (part <= 0) continue;
            Color color = Ink.Mix(Ink.PoliceBlue, Ink.PoliceRed, i / 4f);
            using (var brush = new SolidBrush(Ink.Alpha(color, 0.35f + 0.65f * part))) g.FillPolygon(brush, shape);
        }
        if (carLine.Length > 0)
            TextRenderer.DrawText(g, carLine, Ink.Face(8, false), new Rectangle(x, y + 66, width, 16), Ink.Muted, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Motion.Finish(this);
            if (portrait != null) portrait.Dispose();
            DropScaled();
        }
        base.Dispose(disposing);
    }
}
