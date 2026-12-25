using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Pursuit Lab")]
[assembly: AssemblyProduct("Pursuit Lab")]
[assembly: AssemblyVersion(SaveWindow.AppVersion + ".0")]
[assembly: AssemblyFileVersion(SaveWindow.AppVersion + ".0")]
[assembly: AssemblyInformationalVersion(SaveWindow.AppVersion)]

internal sealed class WindowBackdrop : IDisposable
{
    private Bitmap frame;

    internal bool Draw(Graphics graphics, Size size, Point origin)
    {
        if (size.Width < 2 || size.Height < 2) return false;
        if (frame == null || frame.Size != size)
        {
            if (frame != null) frame.Dispose();
            frame = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            var bounds = new Rectangle(Point.Empty, size);
            using (var canvas = Graphics.FromImage(frame))
            // Keep the color constant along the scroll axis so vertical scrolling can reuse the pixels.
            using (var shade = new LinearGradientBrush(bounds, Ink.Canvas, Ink.Mix(Ink.Surface, Ink.Line, 0.28f), LinearGradientMode.Horizontal))
                canvas.FillRectangle(shade, bounds);
        }
        var source = Rectangle.Ceiling(graphics.VisibleClipBounds);
        source.Offset(origin);
        source.Intersect(new Rectangle(Point.Empty, size));
        if (!source.IsEmpty)
        {
            var destination = source;
            destination.Offset(-origin.X, -origin.Y);
            graphics.DrawImage(frame, destination, source, GraphicsUnit.Pixel);
        }
        return true;
    }

    public void Dispose()
    {
        if (frame != null) frame.Dispose();
    }
}

internal sealed partial class SaveWindow
{
    private WindowBackdrop windowBackdrop;
    private Control[] backdropPlanes;

    private void InitializeWindowBackdrop()
    {
        windowBackdrop = new WindowBackdrop();
        foreach (EditorCard page in panels)
        {
            page.ShowsBackdrop = true;
            page.Scroll += RefreshHorizontalBackdrop;
            BlendPageLabels(page);
        }

        // These plain panels cover the underlying page surface while their views are open.
        backdropPlanes = new Control[] { newSession, newNavigation, garageCardsPage, rewardCardsPage, garageCards, rewardCards };
        foreach (Control plane in backdropPlanes)
        {
            plane.Paint += (sender, args) => DrawWindowBackdrop(args.Graphics, (Control)sender);
            var scrollable = plane as ScrollableControl;
            if (scrollable != null) scrollable.Scroll += RefreshHorizontalBackdrop;
            BlendPageLabels(plane);
        }

        wheelScroll = new PageWheelScroll(this, () => {
            if (pageReveal.Visible && pageReveal.Bounds.Contains(PointToClient(MousePosition)))
                pageReveal.Stop();
            return panels[activePage];
        }, area => {
            var card = area as EditorCard;
            if ((card != null && card.ShowsBackdrop) || Array.IndexOf(backdropPlanes, area) >= 0)
                area.Invalidate(true);
        });
        Disposed += (sender, args) => {
            wheelScroll.Dispose();
            windowBackdrop.Dispose();
        };
    }

    private static void RefreshHorizontalBackdrop(object sender, ScrollEventArgs args)
    {
        if (args.ScrollOrientation == ScrollOrientation.HorizontalScroll)
            ((Control)sender).Invalidate(true);
    }

    internal static bool PaintSurround(Control control, PaintEventArgs args, Color fallback)
    {
        var parent = control.Parent;
        var window = control.FindForm() as SaveWindow;
        if (window != null && window.windowBackdrop != null &&
            (parent == window || (parent is EditorCard && ((EditorCard)parent).ShowsBackdrop) ||
             Array.IndexOf(window.backdropPlanes, parent) >= 0) &&
            window.DrawWindowBackdrop(args.Graphics, control))
            return true;

        using (var brush = new SolidBrush(fallback))
            args.Graphics.FillRectangle(brush, args.ClipRectangle);
        return false;
    }

    private static void BlendPageLabels(Control plane)
    {
        foreach (Control child in plane.Controls)
            if (child is Label || child is CheckBox)
                child.BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs args)
    {
        base.OnPaintBackground(args);
        if (windowBackdrop != null) windowBackdrop.Draw(args.Graphics, ClientSize, Point.Empty);
    }

    private bool DrawWindowBackdrop(Graphics graphics, Control surface)
    {
        var origin = Point.Empty;
        for (var control = surface; control != null && control != this; control = control.Parent)
            origin.Offset(control == photographedPage ? photographedPageLocation : control.Location);
        return windowBackdrop.Draw(graphics, ClientSize, origin);
    }
}
