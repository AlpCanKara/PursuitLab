using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class EditorArtwork
{
    internal static Bitmap Read(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            // Not in the public source: there it comes from the player's own game.
            if (stream == null) return BrowserArt.Read(name);
            using (var image = Image.FromStream(stream)) return new Bitmap(image);
        }
    }
}

internal sealed class RivalPortrait : Control
{
    internal static Color Cobalt { get { return Ink.Accent; } }   // follows a live accent change
    private static readonly Color White = Ink.Text;
    private static readonly Color Muted = Ink.Muted;
    private static CultureInfo UiCulture { get { return UiText.Culture; } }
    private static readonly string[] Names = {
        "", "Clarence Callahan", "Toru Sato", "Ronald McCrea", "Joe Vega", "Wes Allen", "Hector Domingo",
        "Kira Nakazato", "Jade Barrett", "Eugene James", "Karl Smit", "Lou Park", "Isabel Diaz", "Victor Vasquez", "Vince Kilic", "Ho Seun"
    };

    private readonly Bitmap[] portraits = new Bitmap[16];
    private readonly Bitmap[] signatures = new Bitmap[16];
    private readonly Bitmap[] icons = { GameIcons.Slot("race_events", 26), GameIcons.Slot("pol_badge", 26), GameIcons.Slot("bounty", 26) };
    private readonly Font small = Ink.Face(9, true);
    private readonly Font valueFont = Ink.Face(13, true);
    private readonly Font big = Ink.Display(39);
    private Bitmap scaledPortrait, scaledSignature, asphalt;
    private int rank;
    private string alias = "", car = "";
    internal string SavedRival = UiText.Get("Kayıt seçilmedi");
    internal int? RaceWins, GoalWins;
    internal long? Bounty;
    private float reveal = 1;
    private readonly object revealOwner = new object();   // separate from the stamp's tween

    internal RivalPortrait()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleRole = AccessibleRole.Graphic;
        VisibleChanged += (sender, args) => { if (!Visible) FinishMotion(); };
    }

    internal void SelectRival(int index, string name, string vehicle)
    {
        if (rank != index)
        {
            rank = index;
            PrepareArtwork();
            Motion.Finish(revealOwner);
            if (Visible && StudioMotion.Enabled)
                Motion.Run(revealOwner, 0, 360, Motion.Linear, delegate(float t) { reveal = t; if (!IsDisposed) Invalidate(); }, null);
        }
        alias = name;
        car = vehicle;
        AccessibleName = name + " · " + vehicle;
        Invalidate();
    }

    internal void FinishMotion() { Motion.Finish(revealOwner); reveal = 1; Motion.Finish(this); Invalidate(); }

    // DEFEATED stamp over a beaten rival. When pressed on, it lands from 135 % to full
    // size and fades in, like a rubber stamp hitting the dossier.
    private static Bitmap stamp;
    private bool defeated;
    private float stampIn = 1f;

    internal void SetDefeated(bool on, bool animate)
    {
        Motion.Finish(this);
        if (on && stamp == null) stamp = EditorArtwork.Read("defeated_stamp.png");
        defeated = on && stamp != null;
        stampIn = 1f;
        if (defeated && animate && Visible)
            Motion.Run(this, 120, 300, Motion.OutBack, delegate(float t) { stampIn = t; Invalidate(); }, null);
        Invalidate();
    }

    private void PrepareSignature(string resourcePrefix)
    {
        // Original graffiti layer from sprintstate/nfs-mw-save-editor's rival assets.
        var source = signatures[rank] ?? (signatures[rank] = EditorArtwork.Read(resourcePrefix + "_graf.png"));
        if (source == null) return;
        int width = Math.Max(1, Math.Min(Width * 35 / 100, Height * 16 / 10));
        int height = Math.Max(1, source.Height * width / source.Width);
        scaledSignature = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(scaledSignature))
        using (var tint = new ImageAttributes())
        {
            // Map the original ink's luminance to a cool slate, retaining its grain and alpha.
            var paint = Ink.Mix(Ink.Text, Ink.Muted, 0.38f);
            float r = paint.R / 255f, green = paint.G / 255f, b = paint.B / 255f;
            tint.SetColorMatrix(new ColorMatrix(new[]
            {
                new[] { 0.30f * r, 0.30f * green, 0.30f * b, 0f, 0f },
                new[] { 0.59f * r, 0.59f * green, 0.59f * b, 0f, 0f },
                new[] { 0.11f * r, 0.11f * green, 0.11f * b, 0f, 0f },
                new[] { 0f, 0f, 0f, 0.42f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            }));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, new Rectangle(Point.Empty, scaledSignature.Size),
                0, 0, source.Width, source.Height, GraphicsUnit.Pixel, tint);
        }
    }

    private void DrawStamp(Graphics g, int portraitLeft, int portraitWidth)
    {
        if (!defeated) return;
        float t = Math.Max(0f, stampIn);
        int width = Math.Min(330, Math.Max(180, Width / 3));
        int height = stamp.Height * width / stamp.Width;
        float scale = 1.35f - 0.35f * t;
        float cx = portraitLeft + portraitWidth * 0.52f, cy = Height - height * 0.5f - 34;
        var area = new RectangleF(cx - width * scale / 2, cy - height * scale / 2, width * scale, height * scale);
        using (var fade = new ImageAttributes())
        {
            fade.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Min(1f, t * 1.6f) });
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(stamp, Rectangle.Round(area), 0, 0, stamp.Width, stamp.Height, GraphicsUnit.Pixel, fade);
        }
    }

    private void PrepareArtwork()
    {
        if (scaledPortrait != null) { scaledPortrait.Dispose(); scaledPortrait = null; }
        if (scaledSignature != null) { scaledSignature.Dispose(); scaledSignature = null; }
        if (rank < 1 || rank > 15 || Width < 2 || Height < 2) return;
        string resourcePrefix = "rival_" + rank.ToString("D2", CultureInfo.InvariantCulture);
        PrepareSignature(resourcePrefix);
        var source = portraits[rank] ?? (portraits[rank] = EditorArtwork.Read(resourcePrefix + "_hero_fg.png"));
        if (source == null) return;
        int height = Height + 75;
        scaledPortrait = new Bitmap(Math.Max(1, source.Width * height / source.Height), height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(scaledPortrait))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, new Rectangle(Point.Empty, scaledPortrait.Size));
        }
    }

    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        PrepareArtwork();
        if (asphalt != null) { asphalt.Dispose(); asphalt = null; }
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        SaveWindow.PaintSurround(this, args, Parent == null ? Ink.Surface : Parent.BackColor);
        if (rank < 1 || rank > 15 || Width < 2 || Height < 2) return;
        var g = args.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (asphalt == null) asphalt = MakeAsphalt(Width, Height);
        using (var clip = EditorCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10))
        using (var border = new Pen(Ink.Line))
        {
            var state = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            g.DrawImageUnscaled(asphalt, 0, 0);
            if (scaledSignature != null)
                g.DrawImageUnscaled(scaledSignature, Width * 67 / 100 - scaledSignature.Width / 2,
                    Height * 46 / 100 - scaledSignature.Height / 2);
            if (scaledPortrait != null)
            {
                int slide = (int)(95 * Math.Pow(1 - reveal, 3));
                int left = Width - scaledPortrait.Width - Width / 11 + slide;
                g.DrawImageUnscaled(scaledPortrait, left, 0);
                DrawStamp(g, left, scaledPortrait.Width);
            }
            if (reveal < 1)
                using (var scan = new Pen(Color.FromArgb((int)(100 * (1 - reveal)), Cobalt)))
                    g.DrawLine(scan, Width / 2, (int)(reveal * Height), Width, (int)(reveal * Height));
            g.Restore(state);
            g.DrawPath(border, clip);
        }
        using (var slash = new SolidBrush(Cobalt))
            g.FillPolygon(slash, new[] {new Point(24, 17), new Point(33, 17), new Point(24, 37), new Point(15, 37)});
        Draw(g, UiText.Get("SEÇİLİ RAKİP"), small, Muted, new Rectangle(43, 20, 215, 20));
        Draw(g, "#" + rank.ToString("D2") + " " + alias.ToUpperInvariant(), big, White, new Rectangle(21, 41, Width * 2 / 3, 75));
        Draw(g, Names[rank] + "  ·  " + car, small, Muted, new Rectangle(25, 113, Width * 2 / 3, 24));
        DrawBox(g, new Rectangle(Width - 250, 13, 234, 31));
        Draw(g, SavedRival, small, White, new Rectangle(Width - 240, 20, 216, 18));

        int metricWidth = Math.Min(177, (Width - 360) / 3);
        DrawMetric(g, 0, 24, metricWidth, UiText.Get("Galibiyet"), (RaceWins.HasValue ? RaceWins.ToString() : "—") + " / " + BlacklistProgress.RequiredWins[rank]);
        DrawMetric(g, 1, 36 + metricWidth, metricWidth, UiText.Get("Polis görevi"), (GoalWins.HasValue ? GoalWins.ToString() : "—") + " / " + BlacklistProgress.RequiredGoals[rank]);
        DrawMetric(g, 2, 48 + 2 * metricWidth, metricWidth + 104, UiText.Get("Aranma puanı"),
            (Bounty.HasValue ? Bounty.Value.ToString("N0", UiCulture) : "—") + " / " + BlacklistProgress.RequiredBounty[rank].ToString("N0", UiCulture));
    }

    private void DrawMetric(Graphics g, int index, int x, int width, string label, string value)
    {
        int y = Height - 76;
        DrawBox(g, new Rectangle(x, y, width, 59));
        var icon = icons[index];
        if (icon != null) g.DrawImageUnscaled(icon, x + 12, y + 16);
        Draw(g, label, small, Muted, new Rectangle(x + 48, y + 9, width - 53, 18));
        Draw(g, value, valueFont, White, new Rectangle(x + 48, y + 28, width - 53, 24));
    }

    private static void DrawBox(Graphics g, Rectangle bounds)
    {
        using (var shape = EditorCard.Round(bounds, 7))
        using (var fill = new SolidBrush(Color.FromArgb(232, Ink.Raised)))
        using (var edge = new Pen(Ink.Line))
        {
            g.FillPath(fill, shape);
            g.DrawPath(edge, shape);
        }
    }

    private static void Draw(Graphics g, string text, Font font, Color color, Rectangle bounds)
    {
        TextRenderer.DrawText(g, text, font, bounds, color, TextFormatFlags.NoPadding |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    private static Bitmap MakeAsphalt(int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var random = new Random(2005);
        var pixels = new int[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int grit = random.Next(100);
            int shade = 18 + grit / 7 + (grit > 94 ? random.Next(10, 30) : 0);
            double stripe = x - (width * 0.73 + (height - y) * 0.65);
            if (((stripe > 0 && stripe < 26) || (stripe > 48 && stripe < 74)) && grit > 31)
                shade += 10 + grit / 4;
            pixels[y * width + x] = unchecked((int)0xff000000) | shade << 16 | shade << 8 | shade;
        }
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        using (var g = Graphics.FromImage(bitmap))
        using (var shadow = new Pen(Color.FromArgb(215, 6, 6, 7), 2))
        using (var edge = new Pen(Color.FromArgb(80, 100, 100, 105)))
        {
            for (int crack = 0; crack < 13; crack++)
            {
                var point = new Point(random.Next(width / 3, width), random.Next(-20, height));
                for (int step = 0; step < 16; step++)
                {
                    var next = new Point(point.X + random.Next(-19, 14), point.Y + random.Next(4, 17));
                    g.DrawLine(shadow, point, next);
                    g.DrawLine(edge, point.X + 1, point.Y, next.X + 1, next.Y);
                    if (step % 5 == 0) g.DrawLine(shadow, point, new Point(point.X + random.Next(10, 31), point.Y + random.Next(3, 22)));
                    point = next;
                }
            }
            using (var fade = new LinearGradientBrush(new Rectangle(0, 0, width, height), Color.FromArgb(243, Ink.Canvas),
                Color.FromArgb(15, Ink.Canvas), 0f)) g.FillRectangle(fade, 0, 0, width, height);
        }
        return bitmap;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Motion.Finish(revealOwner); Motion.Finish(this);
            if (scaledPortrait != null) scaledPortrait.Dispose();
            if (scaledSignature != null) scaledSignature.Dispose();
            if (asphalt != null) asphalt.Dispose();
            foreach (var portrait in portraits) if (portrait != null) portrait.Dispose();
            foreach (var signature in signatures) if (signature != null) signature.Dispose();
            foreach (var icon in icons) if (icon != null) icon.Dispose();
            // small, valueFont and big belong to the shared Ink cache — not ours to dispose.
        }
        base.Dispose(disposing);
    }
}
