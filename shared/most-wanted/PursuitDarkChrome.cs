using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Windows' own dark mode for the parts WinForms cannot paint: the title bar of the
// main window and of every dialog (DWM immersive dark mode), and the system scroll
// bars of panels, lists and text boxes ("DarkMode_Explorer" theme). Both calls are
// ignored on systems that do not support them.
internal sealed partial class SaveWindow
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

    private readonly HashSet<IntPtr> darkened = new HashSet<IntPtr>();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTitle(this);
    }

    internal static void DarkTitle(Form form)
    {
        try
        {
            int on = 1;
            if (DwmSetWindowAttribute(form.Handle, 20, ref on, 4) != 0)      // Windows 11 / 10 20H1+
                DwmSetWindowAttribute(form.Handle, 19, ref on, 4);           // older Windows 10 builds
            // Windows 11: the title bar takes the app's own background, so the bar, the
            // minimise / maximise / close buttons and the header read as one surface.
            // Older systems ignore these and keep the dark title bar above.
            int caption = ColorRef(Ink.Canvas), text = ColorRef(Ink.Muted), border = ColorRef(Ink.Line);
            DwmSetWindowAttribute(form.Handle, 35, ref caption, 4);           // DWMWA_CAPTION_COLOR
            DwmSetWindowAttribute(form.Handle, 36, ref text, 4);              // DWMWA_TEXT_COLOR
            DwmSetWindowAttribute(form.Handle, 34, ref border, 4);            // DWMWA_BORDER_COLOR
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static int ColorRef(System.Drawing.Color color) { return color.R | (color.G << 8) | (color.B << 16); }

    // Dark scroll bars for every scrollable control under root that has a handle.
    private void DarkScrollBars(Control root)
    {
        foreach (Control child in root.Controls)
        {
            bool scrolls = child is ScrollableControl && ((ScrollableControl)child).AutoScroll ||
                child is ListBox || child is TextBoxBase || child is ComboBox;
            if (scrolls && child.IsHandleCreated && darkened.Add(child.Handle))
                try { SetWindowTheme(child.Handle, "DarkMode_Explorer", null); }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            DarkScrollBars(child);
        }
    }

    // Dialogs are created ad hoc all over the app; catch each one the first time the
    // message loop goes idle while it is open.
    private void InitializeDarkChrome()
    {
        Shown += (sender, args) => DarkScrollBars(this);
        Application.Idle += DarkenOpenForms;
        FormClosed += (sender, args) => Application.Idle -= DarkenOpenForms;
    }

    private void DarkenOpenForms(object sender, EventArgs args)
    {
        foreach (Form form in Application.OpenForms)
        {
            if (!form.IsHandleCreated) continue;
            if (form != this && darkened.Add(form.Handle))
            {
                DarkTitle(form);
                // Repaint the non-client area so the new title colour shows at once.
                form.Text = form.Text;
            }
            DarkScrollBars(form);
        }
    }
}

// Dark replacement for MessageBox.Show: same arguments and result, drawn in the app's
// own colours instead of the white system box. Buttons read Evet/Hayır, Tamam/Vazgeç.
internal static class DarkMessage
{
    internal static DialogResult Show(IWin32Window owner, string text, string caption)
    { return Show(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }

    internal static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons)
    { return Show(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }

    internal static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
    { return Show(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }

    internal static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons,
        MessageBoxIcon icon, MessageBoxDefaultButton defaultButton)
    {
        const int pad = 24, glyph = 34, textLeft = pad + glyph + 16, maxText = 420, buttonHeight = 34;
        var font = Ink.Face(10, false);
        var size = TextRenderer.MeasureText(text ?? "", font, new System.Drawing.Size(maxText, 0),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        int textWidth = Math.Max(260, Math.Min(maxText, size.Width + 4));
        int textHeight = Math.Max(glyph, size.Height);
        int strip = buttonHeight + 2 * 16;
        using (var form = new Form())
        {
            form.Text = string.IsNullOrEmpty(caption) ? "Pursuit Lab" : caption;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = form.MinimizeBox = false;
            form.ShowInTaskbar = false;
            form.ShowIcon = false;
            form.BackColor = Ink.Canvas;
            form.ForeColor = Ink.Text;
            form.Font = font;
            form.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            form.ClientSize = new System.Drawing.Size(textLeft + textWidth + pad, pad + textHeight + pad + strip);
            form.HandleCreated += (s, e) => SaveWindow.DarkTitle(form);

            var mark = new Panel { Bounds = new System.Drawing.Rectangle(pad, pad, glyph, glyph), BackColor = Ink.Canvas };
            mark.Paint += (s, e) => PaintGlyph(e.Graphics, icon, glyph);
            if (icon != MessageBoxIcon.None) form.Controls.Add(mark);
            var body = new Label { Text = text, AutoSize = false, UseMnemonic = false, ForeColor = Ink.Text, BackColor = Ink.Canvas,
                Font = font, Bounds = new System.Drawing.Rectangle(icon != MessageBoxIcon.None ? textLeft : pad,
                    pad + Math.Max(0, (glyph - size.Height) / 2), textWidth + (icon != MessageBoxIcon.None ? 0 : glyph + 16), textHeight) };
            form.Controls.Add(body);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = strip, BackColor = Ink.Surface };
            footer.Paint += (s, e) => { using (var line = new System.Drawing.Pen(Ink.Line)) e.Graphics.DrawLine(line, 0, 0, footer.Width, 0); };
            form.Controls.Add(footer);

            string[] labels; DialogResult[] results;
            switch (buttons)
            {
                case MessageBoxButtons.YesNo: labels = new[] { "Evet", "Hayır" }; results = new[] { DialogResult.Yes, DialogResult.No }; break;
                case MessageBoxButtons.OKCancel: labels = new[] { "Tamam", "Vazgeç" }; results = new[] { DialogResult.OK, DialogResult.Cancel }; break;
                case MessageBoxButtons.YesNoCancel: labels = new[] { "Evet", "Hayır", "Vazgeç" }; results = new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel }; break;
                case MessageBoxButtons.RetryCancel: labels = new[] { "Yeniden dene", "Vazgeç" }; results = new[] { DialogResult.Retry, DialogResult.Cancel }; break;
                default: labels = new[] { "Tamam" }; results = new[] { DialogResult.OK }; break;
            }
            var made = new Button[labels.Length];
            int right = form.ClientSize.Width - pad;
            for (int i = labels.Length - 1; i >= 0; i--)
            {
                bool primary = i == 0;
                var button = new EditorButton { Text = UiText.Get(labels[i]), Height = buttonHeight, FlatStyle = FlatStyle.Flat,
                    UseMnemonic = false, Font = font, DialogResult = results[i],
                    BackColor = primary ? Ink.Accent : Ink.Field, ForeColor = primary ? Ink.OnAccent : Ink.Text };
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = primary ? Ink.AccentLit : Ink.Hover;
                if (primary) button.Tag = true;
                button.Width = Math.Max(104, TextRenderer.MeasureText(button.Text, font).Width + 40);
                right -= button.Width;
                button.Location = new System.Drawing.Point(right, 16);
                right -= 10;
                footer.Controls.Add(button);
                made[i] = button;
            }
            form.AcceptButton = made[0];
            form.CancelButton = made[made.Length - 1];
            int focus = defaultButton == MessageBoxDefaultButton.Button2 ? 1 : defaultButton == MessageBoxDefaultButton.Button3 ? 2 : 0;
            form.ActiveControl = made[Math.Min(focus, made.Length - 1)];
            var result = form.ShowDialog(owner);
            // Closing with the title bar's X counts as the last (safest) answer.
            return result == DialogResult.None ? results[results.Length - 1] : result;
        }
    }

    // Round badge in the accent colour (question, information) or amber (warning, error).
    private static void PaintGlyph(System.Drawing.Graphics g, MessageBoxIcon icon, int size)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool warn = icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Error;
        var tone = warn ? Ink.Warn : Ink.Accent;
        string sign = icon == MessageBoxIcon.Question ? "?" : warn ? "!" : "i";
        using (var fill = new System.Drawing.SolidBrush(Ink.Mix(Ink.Canvas, tone, 0.22f)))
        using (var ring = new System.Drawing.Pen(tone, 2f))
        {
            g.FillEllipse(fill, 1, 1, size - 3, size - 3);
            g.DrawEllipse(ring, 1, 1, size - 3, size - 3);
        }
        TextRenderer.DrawText(g, sign, Ink.Face(14, true), new System.Drawing.Rectangle(0, 0, size - 1, size - 1), tone,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}