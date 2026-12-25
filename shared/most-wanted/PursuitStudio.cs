using System.Runtime.InteropServices;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class StudioMotion
{
    internal static bool Enabled = PursuitSettings.Motion;
}

internal sealed partial class SaveWindow
{
    private bool studioReady;
    private Control studioNav, studioHeader, studioMetrics, studioFooter;
    private readonly RevealOverlay pageReveal = new RevealOverlay();
    private readonly FlowLayoutPanel rivalRoster = new FlowLayoutPanel();
    private readonly RivalChoice[] rivalChoices = new RivalChoice[15];
    private readonly Panel careerDetail = new Panel();
    private readonly Label careerHeading = new Label(), careerCurrent = new Label(), stageStatus = new Label();
    private readonly StageChoice[] stageChoices = new StageChoice[2];
    private readonly EditorCard stageActions = new EditorCard();
    private readonly CheckBox motionSetting = new CheckBox();

    private void InitializeStudio(Control nav, Control header, Control metrics, Control footer)
    {
        DoubleBuffered = true;
        studioNav = nav; studioHeader = header; studioMetrics = metrics; studioFooter = footer;
        var assembly = System.Reflection.Assembly.GetExecutingAssembly();
        using (var stream = assembly.GetManifestResourceStream("pursuit-lab.ico"))
            if (stream != null) using (var icon = new Icon(stream)) Icon = (Icon)icon.Clone();

        var sourceButton = nav.Controls.OfType<Button>().First(button => button.Text == UiText.Get("İkonlar & kaynak"));
        nav.Controls.Clear();
        nav.BackColor = Ink.Raised;
        Put(nav, new PursuitWordmark { Width = 194, Height = 122 }, 8, 14);
        Put(nav, Label(UiText.Get("KARİYER ATÖLYESİ"), Muted, 8, true), 19, 141);
        int[] order = { 5, 1, 0, 4, 2, 3 };
        for (int i = 0; i < order.Length; i++)
        {
            var tab = tabs[order[i]];
            tab.Size = new Size(182, 49);
            Put(nav, tab, 14, 168 + i * 58);
        }
        Format(motionSetting, Muted, 9);
        motionSetting.Text = UiText.Get("Hafif animasyonlar");
        motionSetting.Checked = StudioMotion.Enabled;
        motionSetting.CheckedChanged += (sender, args) => {
            StudioMotion.Enabled = motionSetting.Checked;
            if (!StudioMotion.Enabled) { pageReveal.Stop(); rivalPortrait.FinishMotion(); }
        };
        Put(nav, motionSetting, 20, 580);
        motionSetting.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        sourceButton.Text = UiText.Get("Uygulama hakkında");
        sourceButton.Width = 182;
        Put(nav, sourceButton, 14, 619);
        sourceButton.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        var version = Label("PURSUIT LAB  /  " + AppVersion, Accent, 8, true);
        version.Name = "studioVersion";
        Put(nav, version, 20, 659);
        version.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;

        // Keep one compact save context above the workspace, with no duplicated file metadata.
        foreach (var label in header.Controls.OfType<Label>().Where(label => label != live && label != profileDetails && label != fileDetails).ToArray())
            label.Visible = false;
        var saveLabel = Label(UiText.Get("AKTİF KAYIT"), Accent, 8, true);
        Put(header, saveLabel, 18, 12);
        profiles.Top = 35;
        refresh.Top = 32;
        profileDetails.Top = 72;
        feedback.Cursor = Cursors.Hand;
        feedback.Click += (sender, args) => {
            if (!string.IsNullOrWhiteSpace(feedback.Text)) DarkMessage.Show(this, feedback.Text, UiText.Get("Pursuit Lab · Durum"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        hints.SetToolTip(feedback, UiText.Get("Mesajın tamamını okumak için tıkla."));
        apply.Text = UiText.Get("Yedekle ve kaydet");
        ButtonIcon(apply, "save");

        BuildCareerStudio();
        SimplifyRewardRail();
        InitializeLabTools();
        Controls.Add(pageReveal);
        pageReveal.Visible = false;
        studioReady = true;
        // Minimising shrinks the client area to nothing and restoring brings back the
        // same size. Laying every page out for both (and re-photographing every page
        // afterwards) is what made the window come back late, so a resize only
        // relays out when the usable size really changed.
        Resize += (sender, args) => {
            if (WindowState == FormWindowState.Minimized || ClientSize.Width < 1 || ClientSize.Height < 1) return;
            if (redesignReady && ClientSize == laidOutSize) return;
            laidOutSize = ClientSize;
            LayoutStudio();
        };
        LayoutStudio();
        RefreshCareerStudio();
        InitializeRedesign();
        FormClosed += (sender, args) => { pageReveal.Dispose(); if (Icon != null) Icon.Dispose(); };
    }

    private void SimplifyRewardRail()
    {
        // The inventory summary stays visible; longer instructions move to a deliberate help action.
        rewardRail.Controls.Clear();
        rewardRail.AutoScrollMinSize = new Size(0, 350);
        Put(rewardRail, Label(UiText.Get("ENVANTER"), Accent, 10, true), 16, 17);
        Put(rewardRail, rewardSlots, 16, 51);
        Put(rewardRail, rewardMeter, 16, 82);
        Put(rewardRail, rewardTotal, 16, 106);
        Put(rewardRail, rewardPack, 16, 151);
        Put(rewardRail, rewardReset, 16, 195);
        Put(rewardRail, Wrapped(UiText.Get("+1 bir kullanım hakkı ekler.\nKaydetmeden önce sayıları kontrol et."), Muted, 9, 215, 49), 16, 243);
        var help = Button(UiText.Get("Nasıl kullanılır?"), 220);
        Put(rewardRail, help, 16, 299);
        help.Click += (sender, args) => DarkMessage.Show(this,
            UiText.Get("1. İstediğin kartta + düğmesine bas.\n\n2. Oyunda ana menüye dön.\n\n3. Yedekle ve kaydet'e bas.\n\n4. Oyun sekmesini yenile.\n\n5. Parça haklarını dükkânın arka odasında (Backroom) kullan.\n\nHer karttaki ? düğmesi o ödülün özel kullanımını açıklar. Takılı parçaları doğrudan düzenlemek için Performans bölümüne geç."),
            UiText.Get("Pursuit Lab · Junkman rehberi"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private Size laidOutSize;

    private void LayoutStudio()
    {
        if (redesignReady) { LayoutRedesign(); return; }
        if (!studioReady) return;
        SuspendLayout();
        pageReveal.Stop();
        int width = ClientSize.Width, height = ClientSize.Height;
        int left = 244, contentWidth = Math.Max(780, width - left - 18);
        studioNav.SetBounds(16, 16, 210, height - 32);
        studioHeader.SetBounds(left, 16, contentWidth, 100);
        studioMetrics.SetBounds(left, 128, contentWidth, 66);
        foreach (var page in panels) page.SetBounds(left, 206, contentWidth, Math.Max(350, height - 310));
        studioFooter.SetBounds(left, height - 90, contentWidth, 74);
        profiles.Width = contentWidth - 204;
        refresh.Left = contentWidth - 172;
        live.Left = contentWidth - 226;
        profileDetails.MaximumSize = new Size(contentWidth - 35, 22);
        motionSetting.Top = studioNav.Height - 127;
        foreach (var button in studioNav.Controls.OfType<Button>().Where(button => !tabs.Contains(button))) button.Top = studioNav.Height - 87;
        var version = studioNav.Controls.Find("studioVersion", false).FirstOrDefault();
        if (version != null) version.Top = studioNav.Height - 40;
        LayoutCareerStudio();
        LayoutRewards();
        ResumeLayout();
    }

    private void BuildCareerStudio()
    {
        var page = panels[1];
        page.Controls.Clear();
        page.AutoScroll = false;
        Format(careerHeading, TextColor, 20, true);
        careerHeading.Text = "BLACKLIST DOSYALARI";
        Put(page, careerHeading, 22, 16);
        Put(page, Label(UiText.Get("Rakibi incele. Başlamak istediğin aşamayı seç."), Muted, 10), 24, 52);
        Format(careerCurrent, Accent, 9, true);
        careerCurrent.AutoSize = false;
        careerCurrent.Size = new Size(270, 26);
        careerCurrent.TextAlign = ContentAlignment.MiddleRight;
        Put(page, careerCurrent, 500, 20);

        rivalRoster.BackColor = Background;
        rivalRoster.AutoScroll = true;
        rivalRoster.FlowDirection = FlowDirection.TopDown;
        rivalRoster.WrapContents = false;
        rivalRoster.Padding = new Padding(5);
        Put(page, rivalRoster, 22, 91);
        for (int i = 0; i < 15; i++)
        {
            int index = i;
            var choice = rivalChoices[i] = new RivalChoice(15 - i, Rivals[15 - i]);
            choice.Click += (sender, args) => rivalList.SelectedIndex = index;
            rivalRoster.Controls.Add(choice);
        }
        careerDetail.BackColor = Surface;
        careerDetail.AutoScroll = true;
        Put(page, careerDetail, 264, 91);
        rivalPortrait.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        careerDetail.Controls.Add(rivalPortrait);
        for (int i = 0; i < 2; i++)
        {
            int index = i;
            var choice = stageChoices[i] = new StageChoice {
                Caption = i == 0 ? UiText.Get("Yarışları aç") : UiText.Get("Rakip yarışına hazırlan"),
                Explanation = i == 0 ? "Bu rakibin kariyer aşamasına geç.\nYarışları ve görevleri kendin oyna." : "Karşılaşma şartları hazır bir aşama yükle.\nSeçtiğin Blacklist rakibiyle yarış.",
                Step = "0" + (i + 1), AccessibleName = i == 0 ? UiText.Get("Rakibin kariyer yarışlarını aç") : UiText.Get("Doğrudan rakip yarışına hazırlan")
            };
            choice.Click += (sender, args) => stageVariant.SelectedIndex = index;
            careerDetail.Controls.Add(choice);
        }
        stageActions.BackColor = Background;
        stageActions.Corner = 9;
        page.Controls.Add(stageActions);
        Format(stageStatus, Muted, 10);
        stageStatus.AutoSize = false;
        stageStatus.Size = new Size(570, 42);
        Put(stageActions, stageStatus, 16, 10);
        prepareStage.Text = UiText.Get("Seçili aşamayı hazırla");
        prepareStage.Width = 210;
        prepareStage.Height = 38;
        prepareStage.BackColor = Accent;
        prepareStage.ForeColor = Background;
        Put(stageActions, prepareStage, 16, 57);
        openStage.Text = UiText.Get("Dosyadan aç…");
        openStage.Width = 158;
        openStage.Height = 38;
        Put(stageActions, openStage, 238, 57);
        hints.SetToolTip(prepareStage, "Seçili rakibin uygulamaya gömülü aşama şablonunu hazırlar ve doğrular. Kayda yazmak için alttaki Yedekle ve kaydet düğmesini kullan.");
        rivalRoster.Resize += (sender, args) => {
                foreach (var row in rivalChoices) if (row != null) row.Width = Math.Max(145, rivalRoster.Width - 30);
        };
        careerDetail.Resize += (sender, args) => LayoutCareerDetails();
    }

    private void LayoutCareerStudio()
    {
        if (redesignReady) { LayoutBlacklist(); return; }
        if (rivalChoices[0] == null) return;
        int width = panels[1].ClientSize.Width, height = panels[1].ClientSize.Height;
        int rosterWidth = width >= 1000 ? 226 : 196;
        careerCurrent.SetBounds(width - 290, 22, 264, 26);
        // At compact sizes the saved-rival label moves onto its own line.
        if (width < 950) { careerCurrent.SetBounds(width - 290, 52, 264, 26); }
        rivalRoster.SetBounds(22, 81, rosterWidth, Math.Max(180, height - 101));
        careerDetail.SetBounds(rosterWidth + 38, 81, width - rosterWidth - 60, Math.Max(150, height - 217));
        stageActions.SetBounds(rosterWidth + 38, height - 124, width - rosterWidth - 60, 104);
        stageStatus.Width = stageActions.Width - 32;
        LayoutCareerDetails();
    }

    private void LayoutCareerDetails()
    {
        if (redesignReady) return;
        if (stageChoices[0] == null) return;
        careerDetail.AutoScrollPosition = Point.Empty;
        int width = Math.Max(450, careerDetail.ClientSize.Width - 20);
        int heroHeight = Math.Max(235, Math.Min(305, careerDetail.ClientSize.Height - 112));
        rivalPortrait.SetBounds(0, 0, width, heroHeight);
        int optionWidth = (width - 12) / 2;
        stageChoices[0].SetBounds(0, heroHeight + 12, optionWidth, 94);
        stageChoices[1].SetBounds(optionWidth + 12, heroHeight + 12, optionWidth, 94);
        careerDetail.AutoScrollMinSize = new Size(0, heroHeight + 112);
    }

    private void RefreshCareerStudio()
    {
        if (!studioReady) return;
        int selected = Math.Max(0, rivalList.SelectedIndex);
        int current = snapshot == null ? 0 : snapshot[0x4038];
        for (int i = 0; i < rivalChoices.Length; i++)
        {
            rivalChoices[i].Selected = i == selected;
            rivalChoices[i].Current = 15 - i == current;
            rivalChoices[i].Invalidate();
        }
        RefreshBlacklist();
        rivalRoster.ScrollControlIntoView(rivalChoices[selected]);
        careerCurrent.Text = current > 0 && current < Rivals.Length ? "KAYDINDAKİ RAKİP   #" + current + " " + Rivals[current] : "ÖNİZLEME  ·  KAYIT SEÇİLMEDİ";
        stageChoices[0].Chosen = stageVariant.SelectedIndex == 0;
        stageChoices[1].Chosen = stageVariant.SelectedIndex == 1;
        foreach (var choice in stageChoices) choice.Invalidate();
        stageStatus.Text = pendingStage != null ? "Aşama doğrulandı. Alttan Yedekle ve kaydet ile kaydına uygula." :
            snapshot == null ? "Rakipleri inceleyebilirsin. Değişiklik hazırlamak için üstten kaydını seç." :
            "#" + (15 - selected) + " " + Rivals[15 - selected] + "  ·  " + (stageVariant.SelectedIndex == 0 ? UiText.Get("Kariyer yarışları") : UiText.Get("Rakip karşılaşması")) + "\nHazırla → Yedekle ve kaydet → oyun sekmesini yenile.";
        stageStatus.ForeColor = pendingStage != null ? Green : Muted;
    }
}

internal sealed class PursuitWordmark : Control
{
    internal PursuitWordmark() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        BrandMark.Draw(e.Graphics, new RectangleF(64, 0, 62, 62));
        TextRenderer.DrawText(e.Graphics, "PURSUIT LAB", Ink.Face(18, true), new Rectangle(0, 66, Width, 34), Ink.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(e.Graphics, "MOST WANTED SAVE STUDIO", Ink.Face(8, false), new Rectangle(0, 103, Width, 18), Ink.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
    }
}

internal static class BrandMark
{
    internal static void Draw(Graphics g, RectangleF bounds)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 100f, bounds.Height / 100f);
        using (var gold = new SolidBrush(Ink.Accent))
        using (var mint = new SolidBrush(Ink.AccentLit))
        {
            using(var orbit=new Pen(Ink.Accent,7))
            {
                g.DrawArc(orbit,12,12,76,76,35,275);
                g.DrawArc(orbit,28,28,44,44,140,210);
            }
            g.FillPolygon(mint,new[]{new Point(47,49),new Point(87,20),new Point(69,62),new Point(61,45)});
            g.FillEllipse(gold,43,43,14,14);
        }
        g.Restore(state);
    }
}

internal sealed class RivalChoice : Button
{
    internal bool Selected, Current;
    private readonly int rank;
    private readonly string rivalName;
    private readonly Bitmap thumb;
    internal RivalChoice(int rank, string name)
    {
        this.rank = rank; rivalName = name;
        Height = 70; Width = 193; Margin = new Padding(0, 0, 0, 7);
        Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat;
        AccessibleName = "Blacklist " + rank + " " + name;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        using (var source = EditorArtwork.Read("rival_" + rank.ToString("D2") + "_hero_fg.png"))
        {
            if (source != null)
            {
                thumb = new Bitmap(64, 70);
                using (var g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float h = 99, w = h * source.Width / source.Height;
                    g.DrawImage(source, 64 - w, 0, w, h);
                }
            }
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = EditorCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), 7))
        using (var fill = new SolidBrush(Selected ? Ink.AccentDim : Ink.Field))
        using (var stroke = new Pen(Selected || Focused ? Ink.Accent : Ink.Line))
        {
            e.Graphics.FillPath(fill, path);
            if (thumb != null) e.Graphics.DrawImageUnscaled(thumb, Width - 65, 0);
            e.Graphics.DrawPath(stroke, path);
        }
        TextRenderer.DrawText(e.Graphics, "#" + rank.ToString("D2") + "  " + rivalName, Ink.Face(11, true), new Rectangle(12, 13, Width - 35, 26), Ink.Text, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(e.Graphics, Current ? UiText.Get("KAYDINDAKİ RAKİP") : Selected ? UiText.Get("İNCELENİYOR") : UiText.Get("Dosyayı aç"), Ink.Face(8, false), new Rectangle(13, 42, Width - 30, 20), Current ? Ink.Good : Ink.Muted, TextFormatFlags.NoPadding);
    }
    protected override void Dispose(bool disposing) { if (disposing && thumb != null) thumb.Dispose(); base.Dispose(disposing); }
}

internal sealed class StageChoice : Button
{
    internal string Caption, Explanation, Step;
    internal bool Chosen;
    internal StageChoice() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Cursor = Cursors.Hand; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = EditorCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), 9))
        using (var fill = new SolidBrush(Chosen ? Ink.AccentDim : Ink.Sunken))
        using (var pen = new Pen(Chosen || Focused ? Ink.Accent : Ink.Line))
        {
            e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(pen, path);
        }
        TextRenderer.DrawText(e.Graphics, (Chosen ? "●  " : "○  ") + Caption, Ink.Face(11, true), new Rectangle(14, 13, Width - 28, 27), Ink.AccentLit, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics, Explanation, Ink.Face(9, false), new Rectangle(16, 47, Width - 32, 57), Ink.Muted, TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
    }
}

// Page transition. The page being left is copied from the screen (it is exactly what
// the user sees) and the incoming page comes from a picture taken in advance.
// Both pictures stay aligned to the window while their opacity cross-fades. Frames are drawn with GDI
// BitBlt/AlphaBlend from prepared bitmaps, which is several times cheaper than GDI+
// drawing a full-page image and a translucent fill every frame.
//
// The first frame (old page, unchanged) is painted before the clock starts, so the
// one-off cost of putting the cover up never eats into the animation itself. On the
// last frame the real page is shown again and the cover disappears in the same
// message, so the swap is a single composited frame.
internal sealed class RevealOverlay : Control
{
    private Control page;
    private Func<Control, bool> stillActive;
    private float progress = 1f;
    private IntPtr newBitmap, oldBitmap, fillBitmap;
    private Size size;
    private const int Length = 240;
    // The whole new page fades in over the old one while it rises the last few pixels
    // into place. (Cards arriving one by one mixed the two pages' layouts mid-way:
    // old boxes over new ones and dark gaps showing through; it read as broken.)
    private const int Rise = 8;
    private Rectangle[] pieces = new Rectangle[0];
    private int stagger, span = Length;

    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dc, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("msimg32.dll")] private static extern bool AlphaBlend(IntPtr dc, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int blend);
    [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr dc, int saved);
    [DllImport("gdi32.dll")] private static extern int ExcludeClipRect(IntPtr dc, int left, int top, int right, int bottom);
    private const int SrcCopy = 0x00CC0020;

    internal RevealOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Ink.Canvas;
    }

    internal bool CaptureOutgoing(Control target)
    {
        // Capture before changing tabs, including a transition still on screen.
        IntPtr outgoing = CaptureScreen(target);
        Stop();
        oldBitmap = outgoing;
        return oldBitmap != IntPtr.Zero;
    }

    // The incoming picture is prepared while idle. Capturing it on click blocks input.
    internal void Play(Control target, Func<Control, bool> isActive, Bitmap ready)
    {
        if (oldBitmap == IntPtr.Zero || ready == null || ready.Size != target.Size || target.Parent == null)
        {
            Stop();
            return;
        }
        MotionTrace.Mark("play cached");
        size = target.Size;
        newBitmap = ready.GetHbitmap(Ink.Canvas);
        page = target;
        stillActive = isActive;
        progress = 0f;
        pieces = new Rectangle[0];
        stagger = 0;
        span = Length;
        Bounds = target.Bounds;
        Visible = true;
        BringToFront();
        target.Visible = false;
        Motion.Run(this, 0, span, Motion.Linear, delegate(float t) { progress = t; Invalidate(); }, Stop);
    }

    // The page's cards in reading order (top to bottom, left to right). Labels and
    // small controls belong to the background and fade with it.
    private static Rectangle[] PiecesOf(Control target)
    {
        var area = new Rectangle(Point.Empty, target.Size);
        var found = new List<Rectangle>();
        foreach (Control child in target.Controls)
        {
            if (!child.Visible || child is Label || child.Width < 60 || child.Height < 40) continue;
            var box = Rectangle.Intersect(child.Bounds, area);
            if (box.Width > 0 && box.Height > Rise) found.Add(box);
        }
        found.Sort((a, b) => Math.Abs(a.Top - b.Top) > 4 ? a.Top.CompareTo(b.Top) : a.Left.CompareTo(b.Left));
        return found.Take(12).ToArray();
    }

    // What is on screen where the page sits: the page being left. Only trusted while
    // this window is the active one, so nothing else can be covering it.
    private IntPtr CaptureScreen(Control target)
    {
        // Review-only switch (environment PURSUIT_MOTION_PROBE=1): picture the outgoing
        // page directly, so a transition can be recorded while the window is not in front.
        if (Environment.GetEnvironmentVariable("PURSUIT_MOTION_PROBE") == "1" && target.Parent != null && target.Width > 0 && target.Height > 0)
        {
            // Whatever page is visible in that spot now (Most Wanted passes the page it is
            // about to open, which is still hidden).
            Control shown = target.Visible ? target : null;
            if (shown == null)
                foreach (Control sibling in target.Parent.Controls)
                    if (sibling != this && sibling.Visible && sibling.Bounds == target.Bounds) { shown = sibling; break; }
            if (shown == null) return IntPtr.Zero;
            using (var shot = new Bitmap(shown.Width, shown.Height))
            {
                shown.DrawToBitmap(shot, new Rectangle(Point.Empty, shown.Size));
                return shot.GetHbitmap();
            }
        }
        var form = target.FindForm();
        if (form == null || Form.ActiveForm != (form.TopLevel?form:form.TopLevelControl) || form.WindowState == FormWindowState.Minimized) return IntPtr.Zero;
        try
        {
            var area = target.Parent.RectangleToScreen(target.Bounds);
            using (var shot = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                return shot.GetHbitmap();
            }
        }
        catch (Exception) { return IntPtr.Zero; }
    }

    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, int flags);
    private const int SetRedraw = 0x000B;
    // RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW
    private const int RedrawAll = 0x0001 | 0x0004 | 0x0080 | 0x0100;

    internal void Stop()
    {
        Motion.Finish(this);
        var host = Parent;
        // The swap back to the real page: with drawing paused, the last cross-fade frame
        // (the same picture) stays on screen while the page is shown and the cover is
        // removed; then the page and all its controls are drawn in one go. Before, the
        // controls appeared one by one for a frame or two, which read as a flicker.
        bool frozen = page != null && host != null && host.IsHandleCreated && Visible;
        if (frozen) SendMessage(host.Handle, SetRedraw, IntPtr.Zero, IntPtr.Zero);
        try
        {
            if (page != null)
            {
                MotionTrace.Mark("end");
                if (stillActive != null && stillActive(page)) page.Visible = true;
            }
            page = null;
            Visible = false;
        }
        finally
        {
            if (frozen)
            {
                SendMessage(host.Handle, SetRedraw, (IntPtr)1, IntPtr.Zero);
                RedrawWindow(host.Handle, IntPtr.Zero, IntPtr.Zero, RedrawAll);
                MotionTrace.Mark("page painted");
            }
        }
        if (newBitmap != IntPtr.Zero) { DeleteObject(newBitmap); newBitmap = IntPtr.Zero; }
        if (oldBitmap != IntPtr.Zero) { DeleteObject(oldBitmap); oldBitmap = IntPtr.Zero; }
        if (fillBitmap != IntPtr.Zero) { DeleteObject(fillBitmap); fillBitmap = IntPtr.Zero; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (oldBitmap == IntPtr.Zero) g.Clear(Ink.Canvas);
        if (newBitmap == IntPtr.Zero && oldBitmap == IntPtr.Zero) return;
        float now = progress * span;
        int alpha = (int)Math.Round(255 * Motion.OutCubic(Math.Min(1f, now / Length)));
        IntPtr dc = g.GetHdc();
        IntPtr memory = CreateCompatibleDC(dc);
        try
        {
            if (oldBitmap != IntPtr.Zero)
            {
                IntPtr previous = SelectObject(memory, oldBitmap);
                BitBlt(dc, 0, 0, size.Width, size.Height, memory, 0, 0, SrcCopy);
                SelectObject(memory, previous);
            }
            if (newBitmap != IntPtr.Zero)
            {
                IntPtr previous = SelectObject(memory, newBitmap);
                // Background: everything outside the cards, one fade.
                int saved = SaveDC(dc);
                foreach (var piece in pieces) ExcludeClipRect(dc, piece.Left, piece.Top, piece.Right, piece.Bottom);
                int drop = (int)Math.Round(Rise * (1 - alpha / 255f));
                if (alpha >= 255) BitBlt(dc, 0, 0, size.Width, size.Height, memory, 0, 0, SrcCopy);
                else if (alpha > 0) AlphaBlend(dc, 0, drop, size.Width, size.Height - drop, memory, 0, 0, size.Width, size.Height - drop, alpha << 16);
                RestoreDC(dc, saved);
                // A waiting card spot keeps showing the old page; the card then fades in
                // over it. (Clearing the spots first made the whole page dip darker for
                // a moment before the cards arrived, which read as a flicker.)
                // Cards: each starts a little after the previous one and rises into place.
                for (int i = 0; i < pieces.Length; i++)
                {
                    float local = Math.Max(0f, Math.Min(1f, (now - i * stagger) / Length));
                    if (local <= 0f) continue;
                    float eased = Motion.OutCubic(local);
                    int a = (int)Math.Round(255 * eased), lift = (int)Math.Round(Rise * (1 - eased));
                    var r = pieces[i];
                    if (a >= 255 && lift == 0) BitBlt(dc, r.X, r.Y, r.Width, r.Height, memory, r.X, r.Y, SrcCopy);
                    else AlphaBlend(dc, r.X, r.Y + lift, r.Width, r.Height - lift, memory, r.X, r.Y, r.Width, r.Height - lift, a << 16);
                }
                SelectObject(memory, previous);
            }
        }
        finally
        {
            DeleteDC(memory);
            g.ReleaseHdc(dc);
        }
        MotionTrace.Mark("frame " + progress.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
    }

    protected override void Dispose(bool disposing) { if (disposing) Stop(); base.Dispose(disposing); }
}

// Whole-window dissolve for big switches (library <-> game). A borderless, click-through
// layered window holding a picture of the old screen sits exactly over the client area
// and fades out, so the new screen underneath appears through it while it paints itself.
// The picture is handed to Windows once (UpdateLayeredWindow); each step afterwards only
// changes the window's alpha, so nothing is repainted while it fades.
internal sealed class DissolveCover : Form
{
    private const int Length = 280;
    private const int LayeredStyle = 0x80000, ClickThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    private const int UlwAlpha = 2;

    [StructLayout(LayoutKind.Sequential)] private struct Blend { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] private struct Pt { public int X, Y; public Pt(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] private struct Sz { public int W, H; public Sz(int w, int h) { W = w; H = h; } }
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Pt position, ref Sz size, IntPtr src, ref Pt origin, int key, ref Blend blend, int flags);
    [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")] private static extern bool FadeLayeredWindow(IntPtr hwnd, IntPtr dst, IntPtr position, IntPtr size, IntPtr src, IntPtr origin, int key, ref Blend blend, int flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, int flags);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);

    private Bitmap picture;
    private readonly Rectangle area;

    private DissolveCover(Form owner, Bitmap picture, Rectangle area)
    {
        this.picture = picture;
        this.area = area;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = area;
        Owner = owner;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= LayeredStyle | ClickThrough | ToolWindow | NoActivate;
            return p;
        }
    }

    // Takes the picture and puts it on screen before the caller switches screens, so
    // the switch itself (pages hiding, the new one laying out) is never seen. Returns
    // null when there is nothing safe to show (animations off, window hidden, minimised
    // or not in front). The caller must call Play afterwards, also when the switch fails.
    internal static DissolveCover Snapshot(Form window)
    {
        if (!StudioMotion.Enabled || window == null || !window.Visible || window.WindowState == FormWindowState.Minimized
            || Form.ActiveForm != window || window.ClientSize.Width < 1 || window.ClientSize.Height < 1) return null;
        try
        {
            var area = window.RectangleToScreen(window.ClientRectangle);
            var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            var cover = new DissolveCover(window, shot, area);
            cover.CreateHandle();
            if (!cover.Present()) { cover.Dispose(); return null; }
            cover.Show();
            return cover;
        }
        catch (Exception) { return null; }
    }

    // Call once the new screen is in place: the old picture fades away over it.
    internal void Play()
    {
        if (IsDisposed) return;
        // Let the new screen paint under the cover before the fade begins.
        if (Owner != null && Owner.IsHandleCreated) RedrawWindow(Owner.Handle, IntPtr.Zero, IntPtr.Zero, 0x1 | 0x80 | 0x100); // invalidate, all children, update now
        Motion.Run(this, 0, Length, Motion.OutCubic, delegate(float t) {
            if (IsDisposed) return;
            var blend = new Blend { Alpha = (byte)Math.Round(255 * (1 - t)) };
            FadeLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, UlwAlpha);
        }, delegate { Close(); });
    }

    // Hands the picture to Windows at full strength.
    private bool Present()
    {
        IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen), bits = picture.GetHbitmap(Color.Black);
        IntPtr previous = SelectObject(memory, bits);
        try
        {
            var position = new Pt(area.X, area.Y);
            var size = new Sz(area.Width, area.Height);
            var origin = new Pt(0, 0);
            var blend = new Blend { Alpha = 255 };
            return UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref origin, 0, ref blend, UlwAlpha);
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(bits);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
            picture.Dispose();
            picture = null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Motion.Cancel(this);
            if (picture != null) { picture.Dispose(); picture = null; }
        }
        base.Dispose(disposing);
    }
}
// Review-only frame log ("--motion-test FILE"): timestamps of every transition step,
// written out when the automatic tab tour finishes. Off (and free) otherwise.
internal static class MotionTrace
{
    internal static bool On;

    // Review-only: PURSUIT_MOTION_TRACE=<file> logs every transition step and writes
    // the log when the application exits.
    static MotionTrace()
    {
        string file = Environment.GetEnvironmentVariable("PURSUIT_MOTION_TRACE");
        if (string.IsNullOrEmpty(file)) return;
        On = true;
        Application.ApplicationExit += delegate { try { Save(file); } catch (Exception) { } };
    }

    internal static void Touch() { }
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private static readonly System.Text.StringBuilder Log = new System.Text.StringBuilder();

    internal static void Mark(string what)
    {
        if (!On) return;
        Log.Append(Clock.Elapsed.TotalMilliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append('\t').AppendLine(what);
    }

    internal static void Save(string path) { System.IO.File.WriteAllText(path, Log.ToString()); }
}
