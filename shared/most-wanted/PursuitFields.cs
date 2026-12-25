using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// One look for every text box, number box and drop-down list.
//
// Plain WinForms boxes put the text against the left border, sit it at the top of the
// box, show light system arrows and borders on the dark theme and turn white when
// disabled. FieldFrame takes the box's place in the layout and draws a rounded dark
// field around it: 12 px inner padding on the left, the text centred vertically, a
// focus border; number boxes get their own "−" and "+" (when there is room), drop-down
// lists their own chevron. A disabled box shows its value in muted text on a sunken
// field instead of the system's white.
//
// Layout code keeps positioning the original box as before: any position or size it
// is given is passed on to the frame, and the box is placed inside it again. Code that
// needs the real place of a box on its page uses FieldFrame.Outer.
internal sealed class FieldFrame : Control
{
    internal const int Inset = 12, StepWidth = 26, ChevronWidth = 30, MinHeight = 30, StepsFrom = 150;
    private readonly Control input;
    private readonly NumericUpDown number;
    private readonly ComboBox combo;
    private readonly bool paintCombo;
    private bool adjusting, hover;
    // Width Place last gave the box (wider than the visible part for number boxes and
    // lists); any other width the box reports is a layout request for the field.
    private int placedWidth = -1;
    // Part of the box that may be drawn when a page is turned into a picture (page
    // transitions). Pictures ignore the clipping region, so without this the system
    // border and arrow of a drop-down, or the spin strip of a number box, would flash.
    private Rectangle printArea;
    private PrintClip printClip;
    private int pressed = -1, hot = -1;   // 0 = minus, 1 = plus, 2 = chevron

    private FieldFrame(Control input,bool paintCombo)
    {
        this.input = input;
        number = input as NumericUpDown;
        combo = input as ComboBox;
        this.paintCombo=paintCombo&&combo!=null;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        Cursor = combo != null ? Cursors.Hand : Cursors.IBeam;
    }

    // Where a box really sits on its page: the field around it once it is wrapped.
    internal static Rectangle Outer(Control box)
    {
        return box.Parent is FieldFrame ? box.Parent.Bounds : box.Bounds;
    }

    // Places a box by its field (header picker: exactly the button row's height).
    internal static void SetOuter(Control box, Rectangle bounds)
    {
        var frame = box.Parent as FieldFrame;
        if (frame != null) frame.Bounds = bounds; else box.Bounds = bounds;
    }

    // Wraps every single-line text box, number box and drop-down list under root.
    internal static void WrapAll(Control root,bool paintCombos=false)
    {
        var found = new List<Control>();
        Collect(root, found);
        foreach (var box in found) Wrap(box,paintCombos);
    }

    private static void Collect(Control parent, List<Control> found)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is FieldFrame) continue;
            var text = child as TextBox;
            var list = child as ComboBox;
            if (child is NumericUpDown || (list != null && list.DropDownStyle == ComboBoxStyle.DropDownList) ||
                (text != null && !text.Multiline && !(parent is UpDownBase)))
            { found.Add(child); continue; }
            if (child is UserControl) continue;
            Collect(child, found);
        }
    }

    internal static void Wrap(Control box,bool paintCombos=false)
    {
        var parent = box.Parent;
        if (parent == null || parent is FieldFrame) return;
        var frame = new FieldFrame(box,paintCombos);
        var bounds = box.Bounds;
        int index = parent.Controls.GetChildIndex(box);
        frame.Anchor = box.Anchor;
        frame.TabIndex = box.TabIndex;
        frame.Visible = Arrange.IsShown(box);
        frame.Bounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, Math.Max(MinHeight, bounds.Height));
        frame.AccessibleName = box.AccessibleName;
        parent.Controls.Add(frame);
        parent.Controls.SetChildIndex(frame, index);
        frame.Adopt();
    }

    private void Adopt()
    {
        adjusting = true;
        input.Parent = this;
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        input.Visible = true;
        input.BackColor = Ink.Field;
        input.ForeColor = Ink.Text;
        var text = input as TextBox;
        if (text != null) text.BorderStyle = BorderStyle.None;
        if (number != null)
        {
            number.BorderStyle = BorderStyle.None;
            // The system arrows are light grey on the dark theme; this frame draws its own.
            if (number.Controls.Count > 0) number.Controls[0].Visible = false;
            number.TextAlign = HorizontalAlignment.Left;
        }
        if (combo != null)
        {
            combo.FlatStyle = FlatStyle.Flat;
            combo.DropDownClosed += (s, e) => Invalidate();
        }
        adjusting = false;
        Place();
        if (number != null || combo != null) printClip = new PrintClip(input, () => printArea);

        // Layout code still talks to the original box: forward what it asks for.
        // SetBounds moves and resizes in one go; the size is already applied when the
        // move is reported, so take both here (Place below would otherwise reset it).
        input.LocationChanged += (s, e) => {
            if (adjusting) return;
            Location = input.Location;
            if (input.Width != placedWidth && input.Width > 0) Width = input.Width;
            Place();
        };
        input.SizeChanged += (s, e) => {
            if (adjusting) return;
            if (input.Width != placedWidth && input.Width > 0) Width = input.Width;
            Place();
        };
        // Hiding or showing the box hides or shows the whole field (the box's own flag
        // is what layout code sets; the event also fires when the frame itself toggles).
        input.VisibleChanged += (s, e) => { bool own = Arrange.IsShown(input); if (Visible != own) Visible = own; };
        input.EnabledChanged += (s, e) => Place();
        input.GotFocus += (s, e) => Invalidate();
        input.LostFocus += (s, e) => Invalidate();
        input.MouseEnter += (s, e) => { hover = true; Invalidate(); };
        input.MouseLeave += (s, e) => { hover = false; Invalidate(); };
        input.TextChanged += (s, e) => { if (!input.Enabled) Invalidate(); };
        if (number != null) number.ValueChanged += (s, e) => { if (!number.Enabled) Invalidate(); };
        if (combo != null) combo.SelectedIndexChanged += (s, e) => Invalidate();
    }

    private bool Steps { get { return number != null && Width >= StepsFrom; } }

    private int RightPart { get { return Steps ? 2 * StepWidth : combo != null ? ChevronWidth : 0; } }

    // A drop-down list's own text starts about 4 px in from its edge.
    private int InputLeft { get { return combo != null ? Inset - 4 : Inset; } }

    private int InnerWidth { get { return Math.Max(10, Width - InputLeft - Inset / 2 - RightPart); } }

    // Box inside the field: left inset, vertically centred. A disabled box is moved out
    // of sight and its value is painted here instead (the system would paint it white).
    // A drop-down list is clipped to its text area, which hides its own border and arrow.
    private void Place()
    {
        if (adjusting) return;
        adjusting = true;
        int width = combo != null ? Width - InputLeft - RightPart + SystemInformation.VerticalScrollBarWidth : InnerWidth;
        int height = input.Height;
        int y = Math.Max(0, (Height - height) / 2 + (combo != null ? 0 : 1));
        if (number != null)
        {
            // The hidden system arrows still own a strip at the box's right end, which
            // Windows paints in its own dark grey. Make the box that much wider and clip
            // the strip away, so only the value area is ever drawn.
            int spin = number.Controls.Count > 0 ? number.Controls[0].Width : SystemInformation.VerticalScrollBarWidth;
            input.SetBounds(input.Enabled ? InputLeft : -4000, y, Math.Max(10, width) + spin, height);
            if (number.Region != null) number.Region.Dispose();
            number.Region = new Region(new Rectangle(0, 0, Math.Max(10, width), height));
            printArea = new Rectangle(0, 0, Math.Max(10, width), height);
        }
        else input.SetBounds(input.Enabled ? InputLeft : -4000, y, Math.Max(10, width), height);
        placedWidth = input.Width;
        if (combo != null)
        {
            var region = new Rectangle(2, 2, Math.Max(4, combo.Width - SystemInformation.VerticalScrollBarWidth - 4), Math.Max(4, combo.Height - 4));
            if (combo.Region != null) combo.Region.Dispose();
            var mask=new Region(region);
            if(paintCombo)mask.MakeEmpty();
            combo.Region=mask;
            printArea = paintCombo ? Rectangle.Empty : region;
            combo.DropDownWidth = Math.Max(combo.DropDownWidth, Width);
        }
        adjusting = false;
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); }

    // Applies the box's clipping to WM_PRINT, which is what picture rendering uses.
    private sealed class PrintClip : NativeWindow
    {
        [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr dc, int saved);
        [DllImport("gdi32.dll")] private static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
        private const int Print = 0x0317, PrintClient = 0x0318;
        private readonly Func<Rectangle> area;

        internal PrintClip(Control box, Func<Rectangle> area)
        {
            this.area = area;
            if (box.IsHandleCreated) AssignHandle(box.Handle);
            box.HandleCreated += (s, e) => { if (Handle == IntPtr.Zero) AssignHandle(box.Handle); };
        }

        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == Print || m.Msg == PrintClient) && m.WParam != IntPtr.Zero)
            {
                var r = area();
                if (r.Width <= 0 || r.Height <= 0) { m.Result = IntPtr.Zero; return; }
                int saved = SaveDC(m.WParam);
                IntersectClipRect(m.WParam, r.Left, r.Top, r.Right, r.Bottom);
                try { base.WndProc(ref m); }
                finally { RestoreDC(m.WParam, saved); }
                return;
            }
            base.WndProc(ref m);
        }
    }

    private Rectangle PartRect(int which)
    {
        if (which == 2) return new Rectangle(Width - 1 - ChevronWidth, 1, ChevronWidth, Height - 2);
        int right = Width - 1 - (1 - which) * StepWidth;
        return new Rectangle(right - StepWidth, 1, StepWidth, Height - 2);
    }

    private int PartAt(Point point)
    {
        if (!input.Enabled) return -1;
        if (combo != null) return PartRect(2).Contains(point) ? 2 : -1;
        if (!Steps) return -1;
        for (int i = 0; i < 2; i++) if (PartRect(i).Contains(point)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int at = PartAt(e.Location);
        Cursor = at >= 0 || combo != null ? Cursors.Hand : Cursors.IBeam;
        if (at != hot) { hot = at; Invalidate(); }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; hot = -1; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!input.Enabled) return;
        pressed = PartAt(e.Location);
        if (pressed == 0) number.DownButton();
        else if (pressed == 1) number.UpButton();
        else if (combo != null) { combo.Focus(); combo.DroppedDown = true; }
        else input.Focus();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = -1; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        SaveWindow.PaintSurround(this, e, Parent == null ? Ink.Surface : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool enabled = input.Enabled, focused = input.ContainsFocus || (combo != null && combo.DroppedDown);
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill = enabled ? Ink.Field : Ink.Sunken;
        Color edge = !enabled ? Ink.LineSoft : focused ? Ink.AccentLit : hover ? Ink.Mix(Ink.Line, Ink.AccentLit, 0.45f) : Ink.Line;
        using (var path = EditorCard.Round(box, 6))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(edge, focused ? 1.6f : 1f))
        { g.FillPath(brush, path); g.DrawPath(pen, path); }

        if (!enabled||paintCombo)
        {
            string caption=paintCombo?combo.GetItemText(combo.SelectedItem):input.Text;
            TextRenderer.DrawText(g,caption,input.Font,new Rectangle(Inset,0,Math.Max(0,Width-Inset*2-RightPart),Height),
                enabled?Ink.Text:Ink.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        if (combo != null)
        {
            // Chevron in its own cell on the right.
            var cell = PartRect(2);
            Color mark = !enabled ? Ink.Faint : hot == 2 || focused ? Ink.Text : Ink.Muted;
            using (var pen = new Pen(mark, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float cx = cell.Left + cell.Width / 2f - 2, cy = cell.Top + cell.Height / 2f;
                g.DrawLines(pen, new[] { new PointF(cx - 4.5f, cy - 2.2f), new PointF(cx, cy + 2.6f), new PointF(cx + 4.5f, cy - 2.2f) });
            }
            return;
        }
        if (!Steps) return;
        // "−" and "+" in their own cells, divided from the value by hairlines.
        using (var rule = new Pen(enabled ? Ink.Line : Ink.LineSoft))
        {
            var minus = PartRect(0);
            g.DrawLine(rule, minus.Left, 6, minus.Left, Height - 7);
            g.DrawLine(rule, minus.Right, 6, minus.Right, Height - 7);
        }
        for (int i = 0; i < 2; i++)
        {
            var cell = PartRect(i);
            if (enabled && (hot == i || pressed == i))
                using (var shade = new SolidBrush(pressed == i ? Ink.AccentDim : Ink.Hover))
                    g.FillRectangle(shade, Rectangle.Inflate(cell, -3, -4));
            Color mark = !enabled ? Ink.Faint : hot == i ? Ink.Text : Ink.Muted;
            using (var pen = new Pen(mark, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float cx = cell.Left + cell.Width / 2f, cy = cell.Top + cell.Height / 2f;
                g.DrawLine(pen, cx - 4.5f, cy, cx + 4.5f, cy);
                if (i == 1) g.DrawLine(pen, cx, cy - 4.5f, cx, cy + 4.5f);
            }
        }
    }
}
