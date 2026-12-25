using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

// Event board: the detail window behind a Blacklist tile, laid out like the game's own
// event grid. Every event of the rival sits in a square tile with its white game icon;
// finished ones carry the orange tick, locked ones a padlock. The selected tile is
// framed by corner brackets that glide to the next one, and the strip under the grid
// tells what that event is. Hover, arrow keys or a click move the selection.
internal sealed class BoardItem
{
    internal string Title, Icon, Status, Detail, Tag;   // Tag: small label in the tile corner
    internal bool Done, Locked, Badge = true;
    internal uint? EditableRace;
}

internal sealed class EventBoard : Control
{
    private const int IconSize = 58;
    internal const int Tile = 112, TileHeight = 96, Gap = 8, Pad = 24, Header = 76, Info = 132;
    private static readonly Color Tick = Color.FromArgb(255, 138, 28);   // the game's orange tick
    private static System.Globalization.CultureInfo UiCulture { get { return UiText.Culture; } }

    private readonly BoardItem[] items;
    private readonly Bitmap[] icons;
    private readonly string heading;
    private readonly int columns;
    private int selected;
    internal BoardItem SelectedItem { get { return items[selected]; } }
    internal event EventHandler SelectionChanged;
    private RectangleF frame;   // bracket position, eased between tiles

    internal EventBoard(string heading, BoardItem[] items, int start)
    {
        this.heading = heading;
        this.items = items;
        icons = items.Select(item => GameIcons.Slot(item.Icon, IconSize)).ToArray();
        columns = Math.Max(1, Math.Min(5, items.Length));
        selected = Math.Max(0, Math.Min(items.Length - 1, start));
        frame = TileRect(selected);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Size = new Size(PreferredWidth(items.Length), PreferredHeight(items.Length));
        AccessibleRole = AccessibleRole.List;
        Describe();
    }

    internal static int PreferredWidth(int count)
    {
        int cols = Math.Max(1, Math.Min(5, count));
        return Math.Max(500, 2 * Pad + cols * Tile + (cols - 1) * Gap);
    }

    internal static int PreferredHeight(int count)
    {
        int cols = Math.Max(1, Math.Min(5, count));
        int rows = Math.Max(1, (count + cols - 1) / cols);
        return Header + rows * TileHeight + (rows - 1) * Gap + Info;
    }

    private int GridLeft { get { return (Width - (columns * Tile + (columns - 1) * Gap)) / 2; } }

    private RectangleF TileRect(int index)
    {
        int left = Width > 0 ? GridLeft : Pad;
        return new RectangleF(left + index % columns * (Tile + Gap), Header + index / columns * (TileHeight + Gap), Tile, TileHeight);
    }

    private void Describe()
    {
        if (items.Length == 0) return;
        var item = items[selected];
        AccessibleName = item.Title + " · " + item.Status;
        AccessibleDescription = item.Detail;
    }

    internal void Select(int index)
    {
        if (index < 0 || index >= items.Length || index == selected) return;
        selected = index;
        Describe();
        if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        var from = frame;
        var to = TileRect(index);
        Motion.Finish(this);
        if (!StudioMotion.Enabled) { frame = to; Invalidate(); return; }
        Motion.Run(this, 170, Motion.OutCubic, delegate(float t) {
            frame = new RectangleF(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, to.Width, to.Height);
            if (!IsDisposed) Invalidate();
        });
    }

    protected override void OnResize(EventArgs args) { base.OnResize(args); frame = TileRect(selected); }

    private int HitTest(Point point)
    {
        for (int i = 0; i < items.Length; i++)
            if (TileRect(i).Contains(point)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        int hit = HitTest(args.Location);
        Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
        if (hit >= 0) Select(hit);
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        Focus();
        int hit = HitTest(args.Location);
        if (hit >= 0) Select(hit);
    }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        int next = selected;
        if (args.KeyCode == Keys.Left) next--;
        else if (args.KeyCode == Keys.Right) next++;
        else if (args.KeyCode == Keys.Up) next -= columns;
        else if (args.KeyCode == Keys.Down) next += columns;
        else if (args.KeyCode == Keys.Home) next = 0;
        else if (args.KeyCode == Keys.End) next = items.Length - 1;
        else return;
        Select(Math.Max(0, Math.Min(items.Length - 1, next)));
        args.Handled = true;
    }

    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); Invalidate(); }
    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); Invalidate(); }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Ink.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        DrawHeader(g);
        for (int i = 0; i < items.Length; i++) DrawTile(g, i);
        if (items.Length > 0) DrawBrackets(g, frame);
        DrawInfo(g);
    }

    // Hazard band across the top, the heading in the game's condensed italic, and the
    // "selected / total" counter on the right like the in-game grid.
    private void DrawHeader(Graphics g)
    {
        using (var dark = new SolidBrush(Ink.Canvas)) g.FillRectangle(dark, 0, 0, Width, 10);
        using (var stripe = new SolidBrush(Ink.Alpha(Ink.Accent, 0.85f)))
            for (int x = -12; x < Width + 12; x += 18)
                g.FillPolygon(stripe, new[] { new PointF(x, 10), new PointF(x + 8, 10), new PointF(x + 16, 0), new PointF(x + 8, 0) });
        var display = Ink.Display(22);
        TextRenderer.DrawText(g, heading, display, new Rectangle(Pad - 2, 22, Width - 2 * Pad - 110, 40), Ink.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        string counter = items.Length == 0 ? "0/0" : (selected + 1) + "/" + items.Length;
        TextRenderer.DrawText(g, counter, Ink.Display(24), new Rectangle(Width - Pad - 120, 20, 120, 42), Ink.Text,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void DrawTile(Graphics g, int index)
    {
        var item = items[index];
        var rect = TileRect(index);
        bool on = index == selected;
        var box = Rectangle.Round(rect);
        using (var fill = new LinearGradientBrush(box, on ? Ink.Mix(Ink.Field, Ink.AccentDim, 0.7f) : Ink.Field, Ink.Sunken, 90f))
            g.FillRectangle(fill, box);
        // A faint diagonal sheen so the tiles read as panels rather than flat boxes.
        using (var sheen = new SolidBrush(Ink.Alpha(Color.White, 0.025f)))
            g.FillPolygon(sheen, new[] { new PointF(rect.Left, rect.Top), new PointF(rect.Left + rect.Width * 0.55f, rect.Top),
                new PointF(rect.Left + rect.Width * 0.25f, rect.Bottom), new PointF(rect.Left, rect.Bottom) });
        using (var edge = new Pen(on ? Ink.Alpha(Ink.AccentLit, 0.5f) : Ink.LineSoft)) g.DrawRectangle(edge, box.X, box.Y, box.Width - 1, box.Height - 1);

        var iconRect = new Rectangle(box.X + (box.Width - IconSize) / 2, box.Y + (box.Height - IconSize) / 2 + 2, IconSize, IconSize);
        var icon = icons[index];
        if (icon != null)
        {
            // White game icon, tinted blue on the selected tile and dimmed when locked.
            Color tint = on ? Ink.AccentLit : Color.White;
            float alpha = item.Locked ? 0.35f : on ? 1f : 0.9f;
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(new ColorMatrix(new[] {
                    new float[] { tint.R / 255f, 0, 0, 0, 0 },
                    new float[] { 0, tint.G / 255f, 0, 0, 0 },
                    new float[] { 0, 0, tint.B / 255f, 0, 0 },
                    new float[] { 0, 0, 0, alpha, 0 },
                    new float[] { 0, 0, 0, 0, 1 } }));
                g.DrawImage(icon, iconRect, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attributes);
            }
        }
        if (!string.IsNullOrEmpty(item.Tag))
            TextRenderer.DrawText(g, item.Tag, Ink.Face(7, true), new Rectangle(box.X + 8, box.Bottom - 20, box.Width - 16, 14),
                item.Locked ? Ink.Faint : Ink.AccentLit, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        if (!item.Badge) return;
        float cx = rect.Right - 15, cy = rect.Top + 15;
        if (item.Done)
        {
            using (var ring = new SolidBrush(Ink.Canvas)) g.FillEllipse(ring, cx - 12, cy - 12, 24, 24);
            using (var fill = new SolidBrush(Tick)) g.FillEllipse(fill, cx - 10, cy - 10, 20, 20);
            using (var mark = new Pen(Ink.Canvas, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(mark, new[] { new PointF(cx - 5, cy), new PointF(cx - 1.5f, cy + 4), new PointF(cx + 5, cy - 4) });
        }
        else if (item.Locked)
        {
            using (var fill = new SolidBrush(Ink.Hover)) g.FillEllipse(fill, cx - 10, cy - 10, 20, 20);
            using (var latch = new Pen(Ink.Muted, 1.6f)) g.DrawArc(latch, cx - 3.5f, cy - 7, 7, 8, 180, 180);
            using (var body = new SolidBrush(Ink.Muted)) g.FillRectangle(body, cx - 5, cy - 2, 10, 7);
        }
        else using (var ring = new Pen(Ink.Alpha(Ink.Muted, 0.6f), 1.6f)) g.DrawEllipse(ring, cx - 9, cy - 9, 18, 18);
    }

    // Corner brackets just outside the selected tile, as in the game's grid cursor.
    private void DrawBrackets(Graphics g, RectangleF r)
    {
        r.Inflate(4, 4);
        const float arm = 18;
        using (var pen = new Pen(Focused ? Ink.AccentLit : Ink.Accent, 3.2f) { StartCap = LineCap.Square, EndCap = LineCap.Square })
        {
            g.DrawLines(pen, new[] { new PointF(r.Left, r.Top + arm), new PointF(r.Left, r.Top), new PointF(r.Left + arm, r.Top) });
            g.DrawLines(pen, new[] { new PointF(r.Right - arm, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Top + arm) });
            g.DrawLines(pen, new[] { new PointF(r.Left, r.Bottom - arm), new PointF(r.Left, r.Bottom), new PointF(r.Left + arm, r.Bottom) });
            g.DrawLines(pen, new[] { new PointF(r.Right - arm, r.Bottom), new PointF(r.Right, r.Bottom), new PointF(r.Right, r.Bottom - arm) });
        }
    }

    // Strip under the grid: the selected event's name, its state, and what is known about it.
    private void DrawInfo(Graphics g)
    {
        int top = Height - Info + 18;
        using (var rule = new Pen(Ink.Line)) g.DrawLine(rule, Pad, top, Width - Pad, top);
        if (items.Length == 0)
        {
            TextRenderer.DrawText(g, UiText.Get("Bu bölümde gösterilecek etkinlik yok."), Ink.Face(10, false), new Point(Pad, top + 16), Ink.Muted);
            return;
        }
        var item = items[selected];
        var name = Ink.Face(15, true);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        var nameSize = TextRenderer.MeasureText(g, item.Title, name, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, item.Title, name, new Rectangle(Pad, top + 14, Width - 2 * Pad, nameSize.Height + 4), Ink.Text, flags);
        if (!string.IsNullOrEmpty(item.Status))
        {
            Color color = item.Done ? Tick : item.Locked ? Ink.Faint : Ink.AccentLit;
            var statusFont = Ink.Face(9, true);
            var statusSize = TextRenderer.MeasureText(g, item.Status.ToUpper(UiCulture), statusFont, Size.Empty, TextFormatFlags.NoPadding);
            var pill = new Rectangle(Width - Pad - statusSize.Width - 22, top + 16, statusSize.Width + 22, 24);
            using (var path = EditorCard.Round(pill, 12))
            using (var fill = new SolidBrush(Ink.Alpha(color, 0.16f)))
            using (var edge = new Pen(Ink.Alpha(color, 0.7f)))
            { g.FillPath(fill, path); g.DrawPath(edge, path); }
            TextRenderer.DrawText(g, item.Status.ToUpper(UiCulture), statusFont, pill, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        TextRenderer.DrawText(g, item.Detail ?? "", Ink.Face(10, false),
            new Rectangle(Pad, top + 50, Width - 2 * Pad, Height - top - 56), Ink.Muted,
            TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Motion.Finish(this);
            foreach (var icon in icons) if (icon != null) icon.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed partial class SaveWindow
{
    // Opens the board for a rival's races, police goals or reward cards.
    private void ShowEventBoard(string heading, BoardItem[] items, int start)
    {
        var board = new EventBoard(heading, items, start);
        using (var window = new Form { Text = heading + " · Pursuit Lab", Icon = Icon, ShowIcon = true,
            BackColor = Ink.Surface, ForeColor = Ink.Text, Font = Font, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, KeyPreview = true })
        {
            window.ClientSize = new Size(board.Width, board.Height + 64);
            board.Location = Point.Empty;
            window.Controls.Add(board);
            var close = Button(UiText.Get("Kapat"), 120);
            close.DialogResult = DialogResult.OK;
            close.SetBounds(board.Width - EventBoard.Pad - 120, board.Height + 12, 120, 36);
            window.Controls.Add(close);
            if (items.Any(item => item.EditableRace.HasValue))
            {
                var stage = Button("", 242);
                stage.SetBounds(EventBoard.Pad, board.Height + 12, 242, 36);
                window.Controls.Add(stage);
                Action sync = () => {
                    var item = board.SelectedItem;
                    stage.Enabled = item.EditableRace.HasValue;
                    stage.Text = item.EditableRace.HasValue && pendingRaces.ContainsKey(item.EditableRace.Value) ?
                        UiText.Get("Yarış hazırlığını geri al") : UiText.Get("Tamamlandı işaretini hazırla");
                };
                stage.Click += (s, e) => {
                    var item = board.SelectedItem;
                    if (!item.EditableRace.HasValue) return;
                    uint key = item.EditableRace.Value;
                    if (!pendingRaces.Remove(key)) pendingRaces.Add(key, item.Title + " · " + item.Detail);
                    sync();
                    UpdatePending();
                };
                board.SelectionChanged += (s, e) => sync();
                sync();
            }
            window.CancelButton = close;
            window.AcceptButton = close;
            window.Shown += (s, e) => board.Focus();
            window.ShowDialog(DialogOwner);
        }
    }
}
