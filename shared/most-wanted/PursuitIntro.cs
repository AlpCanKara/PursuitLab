using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// Opening sequence, about 1.6 s, drawn on one control that covers the window:
//   0-560 ms    the logo (the user's full-resolution artwork, baked to 520 px with
//               feathered edges) rises out of the dark, settling from 92 % to 100 %
//   300-760     an accent line draws out under it and the tagline fades up
//   420-980     a light streak sweeps across the logo, like headlights
//   1050-1600   the cover rolls up like a garage door, revealing the app
//
// Cheap per frame on purpose: the logo is pre-scaled once, and the roll-up shrinks the
// cover's height instead of moving a full-window control, so the app underneath only
// repaints the strip that has just been uncovered.
// A click or a key skips it. It never plays in capture mode (--tab) or when
// "Hafif animasyonlar" is off.
internal sealed class IntroOverlay : Control
{
    private static readonly Bitmap logo = EditorArtwork.Read("pursuit-lab-intro.png") ?? EditorArtwork.Read("pursuit-lab-mark.png");
    internal float Fade, Rise, Line, Streak, Lift;

    internal IntroOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Ink.Canvas;
        Cursor = Cursors.Hand;
    }

    // Full-window height; the control itself shrinks while lifting.
    internal int FullHeight;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ink.Canvas);
        int full = Math.Max(FullHeight, Height);
        int offset = full - Height;                 // content scrolls up with the door
        g.TranslateTransform(0, -offset);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        int size = Math.Min(420, Math.Min(Width, full) * 52 / 100);
        float scale = 0.92f + 0.08f * Rise;
        int drawn = (int)(size * scale);
        int cx = Width / 2, cy = full / 2 - 24;
        var box = new Rectangle(cx - drawn / 2, cy - drawn / 2 + (int)(18 * (1 - Rise)), drawn, drawn);
        if (logo != null && Fade > 0f)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            if (Fade >= 1f) g.DrawImage(logo, box);
            else
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetColorMatrix(new ColorMatrix { Matrix33 = Fade });
                    g.DrawImage(logo, box, 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, attributes);
                }
        }

        int lineY = box.Bottom + 10;
        if (Line > 0f)
            using (var accent = new SolidBrush(Ink.Accent))
            {
                float width = 220 * Line;
                g.FillRectangle(accent, cx - width / 2, lineY, width, 3);
            }
        if (Line > 0f)
            using (var muted = new SolidBrush(Ink.Alpha(Ink.Muted, Line)))
            using (var centre = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(UiText.Get("KARİYER ATÖLYESİ"), Ink.Face(10, true), muted, cx, lineY + 14, centre);

        // The streak: a slanted band of light crossing the logo.
        if (Streak > 0f && Streak < 1f)
        {
            float x = box.Left - 140 + (box.Width + 280) * Streak;
            using (var band = new GraphicsPath())
            {
                band.AddPolygon(new[] {
                    new PointF(x, box.Top), new PointF(x + 46, box.Top),
                    new PointF(x - 24, box.Bottom), new PointF(x - 70, box.Bottom) });
                using (var light = new LinearGradientBrush(new RectangleF(x - 70, box.Top, 116, box.Height),
                    Ink.Alpha(Ink.Text, 0f), Ink.Alpha(Ink.Text, 0f), LinearGradientMode.Horizontal))
                {
                    light.InterpolationColors = new ColorBlend {
                        Colors = new[] { Ink.Alpha(Ink.Text, 0f), Ink.Alpha(Ink.Text, 0.22f), Ink.Alpha(Ink.Text, 0f) },
                        Positions = new[] { 0f, 0.5f, 1f } };
                    g.SetClip(box);
                    g.FillPath(light, band);
                    g.ResetClip();
                }
            }
        }

        // The door's bottom edge: a thin accent rule while it rolls up.
        if (Lift > 0f)
        {
            g.ResetTransform();
            using (var edge = new SolidBrush(Ink.Accent)) g.FillRectangle(edge, 0, Height - 3, Width, 3);
        }
    }
}

internal static class PursuitOpening
{
    internal static bool IsPlaying(Form window)
    {
        foreach(Control control in window.Controls)if(control is IntroOverlay)return true;
        return false;
    }

    internal static void Prepare(Form window)
    {
        if(!StudioMotion.Enabled||!PursuitSettings.Intro)return;
        var cover=new IntroOverlay{Bounds=window.ClientRectangle,
            Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};
        bool previousPreview=window.KeyPreview;
        KeyEventHandler key=null;
        EventHandler start=null,skip=null,disposed=null;
        Action end=()=>{
            window.KeyDown-=key;
            window.Shown-=start;
            window.Disposed-=disposed;
            if(!window.IsDisposed)
            {
                window.KeyPreview=previousPreview;
                window.Controls.Remove(cover);
            }
            cover.Dispose();
        };
        skip=(s,e)=>{Motion.Cancel(cover);end();};
        key=(s,e)=>{e.SuppressKeyPress=true;skip(s,e);};
        disposed=(s,e)=>{Motion.Cancel(cover);end();};
        start=(s,e)=>{
            window.Shown-=start;
            const int length=1600;
            Motion.Run(cover,0,length,Motion.Linear,t=>{
                if(cover.IsDisposed)return;
                float ms=t*length;
                cover.FullHeight=window.ClientSize.Height;
                cover.Fade=Clamp(ms/420f);
                cover.Rise=Motion.OutCubic(Clamp(ms/560f));
                cover.Line=Motion.OutCubic(Clamp((ms-300f)/460f));
                cover.Streak=Clamp((ms-420f)/560f);
                cover.Lift=Motion.OutCubic(Clamp((ms-1050f)/550f));
                cover.Height=Math.Max(0,(int)(cover.FullHeight*(1-cover.Lift)));
                cover.Invalidate();
            },end);
        };
        cover.Click+=skip;
        window.KeyPreview=true;
        window.KeyDown+=key;
        window.Disposed+=disposed;
        window.Shown+=start;
        window.Controls.Add(cover);
        cover.BringToFront();
    }

    private static float Clamp(float value) { return value<0f?0f:value>1f?1f:value; }
}

internal sealed partial class SaveWindow
{
    private void PrepareIntro()
    {
        if(!reopened&&StartTab<0)PursuitOpening.Prepare(this);
    }
}
