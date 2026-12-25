using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class EditorFlowPanel : FlowLayoutPanel
{
    internal EditorFlowPanel() { DoubleBuffered = true; }
}

internal sealed class EditorCard : Panel
{
    internal Color Stroke = Ink.Line;
    internal Color GradientEnd = Color.Empty;
    internal Color Lane = Color.Empty;
    internal Color Edge { get; set; }
    internal int Corner = 7;
    internal bool ShowsBackdrop;
    internal Action<Graphics,Rectangle,GraphicsPath> PaintLayer;

    internal EditorCard() { DoubleBuffered = true; ResizeRedraw = true; }

    // Height follows content: the lowest shown child plus the inner padding.
    internal void FitHeight()
    {
        int bottom = Space.Inner;
        foreach (Control child in Controls)
            if (Arrange.IsShown(child)) bottom = Math.Max(bottom, child.Bottom);
        Height = bottom + Space.Inner;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2) return;
        SaveWindow.PaintSurround(this, e, Parent == null ? BackColor : Parent.BackColor);
        // Windows reuses viewport pixels during scrolling. A fixed horizontal
        // border painted here would be copied into the page with those pixels.
        if (ShowsBackdrop) return;

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var shape = Round(bounds, Corner))
        using (var border = new Pen(Stroke))
        {
            using (Brush fill = GradientEnd.IsEmpty ? (Brush)new SolidBrush(BackColor) :
                new LinearGradientBrush(bounds, BackColor, GradientEnd, 13f))
                e.Graphics.FillPath(fill, shape);
            if(PaintLayer!=null)PaintLayer(e.Graphics,bounds,shape);
            if (!Lane.IsEmpty)
            {
                var state = e.Graphics.Save();
                e.Graphics.SetClip(shape);
                using (var stripe = new Pen(Lane, 14))
                {
                    for (int i = 0; i < 3; i++)
                        e.Graphics.DrawLine(stripe, Width - 190 + i * 24, Height + 28, Width - 52 + i * 24, -24);
                }
                e.Graphics.Restore(state);
            }
            if (!Edge.IsEmpty)
            {
                var state = e.Graphics.Save();
                e.Graphics.SetClip(shape);
                using (var strip = new SolidBrush(Edge)) e.Graphics.FillRectangle(strip, 0, 0, 3, Height);
                e.Graphics.Restore(state);
            }
            e.Graphics.DrawPath(border, shape);
        }
    }

    internal static GraphicsPath Round(Rectangle bounds, int radius)
    {
        int diameter = Math.Min(Math.Min(bounds.Width, bounds.Height), 2 * radius);
        var path = new GraphicsPath();
        if (diameter < 2) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class EditorButton : Button
{
    private bool hovered;
    private float glow;
    private float pulse;
    private readonly object pulseClock = new object();

    // A soft band of light sweeps across the button once: "something waits here".
    internal void Pulse()
    {
        if (!StudioMotion.Enabled || !Enabled || !Visible || IsDisposed) return;
        Motion.Finish(pulseClock);
        Motion.Run(pulseClock, 0, 760, Motion.Linear, delegate(float t) { pulse = t; if (!IsDisposed) Invalidate(); },
            delegate { pulse = 0; if (!IsDisposed) Invalidate(); });
    }
    internal EditorButton() {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        Cursor = Cursors.Hand;
    }
    // Hover glow on the shared Motion clock (it used to own a 16 ms timer per button).
    private void Glow(bool on)
    {
        hovered = on;
        float from = glow, to = on ? 1f : 0f;
        Motion.Finish(this);
        Motion.Run(this, 0, 140, Motion.OutCubic, delegate(float t) { glow = from + (to - from) * t; if (!IsDisposed) Invalidate(); }, null);
    }
    protected override void OnMouseEnter(EventArgs e) { Glow(true); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Glow(false); base.OnMouseLeave(e); }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if(Width<2||Height<2)return;
        using(var shape=EditorCard.Round(new Rectangle(0,0,Width,Height),5))
        {
            var old=Region;
            Region=new Region(shape);
            if(old!=null)old.Dispose();
        }
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        SaveWindow.PaintSurround(this, args, Parent == null || Parent.BackColor.A < 255 ? Ink.Canvas : Parent.BackColor);
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var target = FlatAppearance.MouseOverBackColor.IsEmpty ? BackColor : FlatAppearance.MouseOverBackColor;
        Color fillColor = !Enabled ? Ink.Sunken : Ink.Mix(BackColor, target, glow);
        using (var fill = new SolidBrush(fillColor))
        using (var shape = EditorCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), 5))
        using (var border = new Pen(Focused || hovered ? Ink.AccentLit : Ink.Line))
        {
            args.Graphics.FillPath(fill, shape);
            if (pulse > 0f && pulse < 1f && Enabled)
            {
                int band = Math.Max(40, Width / 3);
                int x = -band + (int)((Width + band) * Motion.OutCubic(pulse));
                var area = new Rectangle(x, 0, band, Height);
                using (var light = new LinearGradientBrush(area, Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal))
                {
                    var blend = new ColorBlend(3);
                    blend.Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                    blend.Positions = new[] { 0f, 0.5f, 1f };
                    light.InterpolationColors = blend;
                    var clip = args.Graphics.Clip;
                    args.Graphics.SetClip(shape);
                    args.Graphics.FillRectangle(light, area);
                    args.Graphics.Clip = clip;
                }
            }
            args.Graphics.DrawPath(border, shape);
        }
        var textArea = new Rectangle(7, 0, Width - 14, Height);
        if (Image != null)
        {
            // Centred captions keep the icon next to the text; left-aligned ones keep
            // the icon at the left edge.
            int imageLeft = 9;
            if (TextAlign != ContentAlignment.MiddleLeft)
            {
                // Icon-only buttons (the settings gear) have no caption and so no gap.
                int textWidth = Text.Length == 0 ? 0 : TextRenderer.MeasureText(args.Graphics, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int gap = Text.Length == 0 ? 0 : 8;
                imageLeft = Math.Max(Text.Length == 0 ? 0 : 6, (Width - (Image.Width + gap + textWidth)) / 2);
            }
            args.Graphics.DrawImage(Image, imageLeft, (Height - Image.Height) / 2, Image.Width, Image.Height);
            textArea.X = imageLeft + Image.Width + 8;
            textArea.Width = Math.Max(1, Width - textArea.X - 4);
            if (TextAlign != ContentAlignment.MiddleLeft)
            {
                TextRenderer.DrawText(args.Graphics, Text, Font, textArea, Enabled ? ForeColor : Ink.Faint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                return;
            }
        }
        TextRenderer.DrawText(args.Graphics, Text, Font, textArea, Enabled ? ForeColor : Ink.Faint,
            (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
    protected override void Dispose(bool disposing) { if (disposing) { Motion.Finish(this); Motion.Finish(pulseClock); } base.Dispose(disposing); }
}
