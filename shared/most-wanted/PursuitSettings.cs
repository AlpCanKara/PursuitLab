using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// User preferences, kept in a small "key=value" file next to the backups
// (%LocalAppData%\NFSMWO Kayit Editoru\ayarlar.ini). Read once on first use; every
// change is written straight away. Unknown or damaged lines fall back to defaults, so
// a bad file can never stop the app from starting.
internal static class PursuitSettings
{
    internal sealed class AccentChoice
    {
        internal string Name;
        internal Color Fill, Lit, Dim;
    }

    // Accent presets. Index 0 is the logo blue the app was designed around.
    internal static readonly AccentChoice[] Accents = {
        new AccentChoice { Name = "Polis mavisi", Fill = Color.FromArgb(42, 104, 255), Lit = Color.FromArgb(96, 146, 255), Dim = Color.FromArgb(24, 40, 88) },
        new AccentChoice { Name = "Siren kırmızısı", Fill = Color.FromArgb(222, 56, 64), Lit = Color.FromArgb(255, 112, 116), Dim = Color.FromArgb(78, 24, 30) },
        new AccentChoice { Name = "Most Wanted turuncusu", Fill = Color.FromArgb(232, 116, 24), Lit = Color.FromArgb(255, 158, 78), Dim = Color.FromArgb(82, 42, 14) },
        new AccentChoice { Name = "Nitro yeşili", Fill = Color.FromArgb(28, 160, 104), Lit = Color.FromArgb(78, 210, 150), Dim = Color.FromArgb(14, 58, 40) },
        new AccentChoice { Name = "Neon mor", Fill = Color.FromArgb(124, 80, 246), Lit = Color.FromArgb(166, 134, 255), Dim = Color.FromArgb(46, 30, 94) },
    };

    internal static int AccentIndex;
    internal static bool Motion = SystemInformation.IsMenuAnimationEnabled;
    internal static bool Intro = true;
    internal static int BackupKeep = 50;
    internal static bool ConfirmSave;
    internal static bool AutoRefresh = true;
    internal static bool GarageDiagnostics = true;
    internal static bool PartDiagnostics = true;
    internal static bool HealthChips = true;
    internal static string Language = "tr";
    // Launcher window: "x,y,width,height,maximised" in screen pixels; empty = centred default.
    internal static string Window = "";

    // Colour the theme was started with. The accent is read once when the theme loads,
    // so a new choice takes effect on the next launch.
    internal static readonly int StartAccent;

    internal static string FilePath
    {
        get
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NFSMWO Kayit Editoru", "ayarlar.ini");
        }
    }

    static PursuitSettings()
    {
        try
        {
            if (File.Exists(FilePath))
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int split = line.IndexOf('=');
                    if (split <= 0) continue;
                    Set(line.Substring(0, split).Trim(), line.Substring(split + 1).Trim());
                }
        }
        catch (Exception) { /* unreadable file: keep the defaults */ }
        StartAccent = AccentIndex;
    }

    private static void Set(string key, string value)
    {
        int number;
        bool flag = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
        bool isNumber = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
        switch (key)
        {
            case "accent": if (isNumber && number >= 0 && number < Accents.Length) AccentIndex = number; break;
            case "motion": Motion = flag; break;
            case "intro": Intro = flag; break;
            case "backups": if (isNumber) BackupKeep = Math.Max(5, Math.Min(500, number)); break;
            case "confirm": ConfirmSave = flag; break;
            case "autorefresh": AutoRefresh = flag; break;
            case "garagediag": GarageDiagnostics = flag; break;
            case "partdiag": PartDiagnostics = flag; break;
            case "chips": HealthChips = flag; break;
            case "language": if (Array.IndexOf(UiText.Codes, value) >= 0) Language = value; break;
            case "window": Window = value; break;
        }
    }

    internal static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, new[] {
                "# Pursuit Lab ayarları",
                "accent=" + AccentIndex, "motion=" + Bit(Motion), "intro=" + Bit(Intro),
                "backups=" + BackupKeep.ToString(CultureInfo.InvariantCulture), "confirm=" + Bit(ConfirmSave),
                "autorefresh=" + Bit(AutoRefresh), "garagediag=" + Bit(GarageDiagnostics),
                "partdiag=" + Bit(PartDiagnostics), "chips=" + Bit(HealthChips), "language=" + Language, "window=" + Window
            });
        }
        catch (Exception) { /* a read-only profile folder only loses the preference */ }
    }

    private static string Bit(bool value) { return value ? "1" : "0"; }

    internal static void Reset()
    {
        AccentIndex = 0; Motion = SystemInformation.IsMenuAnimationEnabled; Intro = true; BackupKeep = 50;
        ConfirmSave = false; AutoRefresh = true; GarageDiagnostics = true; PartDiagnostics = true; HealthChips = true;
        Save();
    }
}

// Round colour swatch for the accent picker.
internal sealed class AccentSwatch : Control
{
    internal readonly int Index;
    internal bool Chosen;
    private bool hover;

    internal AccentSwatch(int index)
    {
        Index = index;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Size = new Size(40, 40);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.RadioButton;
        AccessibleName = UiText.Get(PursuitSettings.Accents[index].Name);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ink.Raised : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var choice = PursuitSettings.Accents[Index];
        if (Chosen || hover || Focused)
            using (var ring = new Pen(Chosen ? Ink.Text : Ink.Muted, 2f)) g.DrawEllipse(ring, 2, 2, Width - 5, Height - 5);
        using (var fill = new LinearGradientBrush(new Rectangle(7, 7, Width - 14, Height - 14), choice.Lit, choice.Fill, 45f))
            g.FillEllipse(fill, 7, 7, Width - 15, Height - 15);
        if (Chosen)
            using (var tick = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(tick, new[] { new PointF(Width * 0.36f, Height * 0.5f), new PointF(Width * 0.46f, Height * 0.6f), new PointF(Width * 0.65f, Height * 0.4f) });
    }
}

internal sealed partial class SaveWindow
{
    private Button settingsButton;

    private void InitializeSettings()
    {
        motionSetting.Checked = StudioMotion.Enabled;
        motionSetting.CheckedChanged += (s, e) => { PursuitSettings.Motion = motionSetting.Checked; PursuitSettings.Save(); };
        // Inside the launcher its own "Ayarlar" button holds every one of these settings,
        // so a second gear would only duplicate it.
        if (hostedWindow != null) return;
        // Gear at the very end of the header row, the same height as the other header
        // buttons, so settings sit where people look for them.
        settingsButton = Button("", 40);
        settingsButton.Height = 32;
        settingsButton.Image = GameIcons.Gear(18);
        settingsButton.ImageAlign = ContentAlignment.MiddleCenter;
        settingsButton.AccessibleName = UiText.Get("Ayarlar");
        settingsButton.Click += (s, e) => ShowSettings();
        hints.SetToolTip(settingsButton, UiText.Get("Ayarlar  ·  görünüm, animasyon, yedekler, profil takibi, teşhis"));
        newSession.Controls.Add(settingsButton);
    }

    // Live accent change. Custom-drawn controls read Ink.Accent* when they paint, so
    // they only need a repaint. Ordinary controls were handed the old colour when they
    // were built; every control in every open window is walked and any colour that
    // is exactly one of the three old accent shades is swapped for the new one.
    private void ApplyAccent(int index)
    {
        if (index < 0 || index >= PursuitSettings.Accents.Length) return;
        var choice = PursuitSettings.Accents[index];
        var swap = new Dictionary<int, Color>();
        Action<Color, Color> pair = (from, to) => { if (!swap.ContainsKey(from.ToArgb())) swap[from.ToArgb()] = to; };
        pair(Ink.Accent, choice.Fill); pair(Ink.AccentLit, choice.Lit); pair(Ink.AccentDim, choice.Dim);
        Ink.UseAccent(choice);
        PursuitSettings.AccentIndex = index;
        PursuitSettings.Save();
        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
        {
            form.SuspendLayout();
            Recolor(form, swap);
            form.ResumeLayout(false);
        }
        MarkPageShotsStale();
        UpdateButtons();          // re-applies state colours (filters, choices, tabs)
        RefreshGalleryState();
        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray()) form.Invalidate(true);
    }

    private static void Recolor(Control control, Dictionary<int, Color> swap)
    {
        Color to;
        // Only colours set on the control itself; inherited ones follow their parent.
        if (control.BackColor != Color.Empty && swap.TryGetValue(control.BackColor.ToArgb(), out to) && control.BackColor.A == 255) control.BackColor = to;
        if (swap.TryGetValue(control.ForeColor.ToArgb(), out to)) control.ForeColor = to;
        var button = control as ButtonBase;
        if (button != null)
        {
            var flat = button.FlatAppearance;
            if (flat.BorderColor != Color.Empty && swap.TryGetValue(flat.BorderColor.ToArgb(), out to)) flat.BorderColor = to;
            if (flat.MouseOverBackColor != Color.Empty && swap.TryGetValue(flat.MouseOverBackColor.ToArgb(), out to)) flat.MouseOverBackColor = to;
            if (flat.MouseDownBackColor != Color.Empty && swap.TryGetValue(flat.MouseDownBackColor.ToArgb(), out to)) flat.MouseDownBackColor = to;
        }
        var card = control as EditorCard;
        if (card != null && card.Edge != Color.Empty && swap.TryGetValue(card.Edge.ToArgb(), out to)) card.Edge = to;
        foreach (Control child in control.Controls) Recolor(child, swap);
    }

    // Applies the preferences that change what is on screen right now.
    private void ApplyDisplaySettings()
    {
        if (healthBadge != null) healthBadge.Visible = PursuitSettings.HealthChips;
        live.Text = Selected == null ? "" : PursuitSettings.AutoRefresh ? UiText.Get("●  PROFİL TAKİBİ AÇIK") : UiText.Get("●  PROFİL TAKİBİ KAPALI");
        live.ForeColor = PursuitSettings.AutoRefresh ? Ink.Good : Muted;
        RenderGarageCards();
        RefreshPartTable();
        LayoutRedesign();
    }

    internal void ApplyHostedAccent(int index) { ApplyAccent(index); }
    internal void ApplyHostedDisplaySettings() { ApplyDisplaySettings(); }

    private void ShowSettings()
    {
        using (var window = CreateSettingsWindow())
            if (window.ShowDialog(DialogOwner) == DialogResult.Retry) Reopen(saveSource, (string)window.Tag);
        // Do not leave the gear looking pressed (focused) after the window closes.
        ActiveControl = tabs[activePage];
    }

    // Review only ("--settings-shot FILE"): photographs the settings window (top and
    // scrolled to the end) next to FILE and closes the app.
    internal static string SettingsShotFile;
    // Review only ("--accent-live N"): switches to accent N two seconds after start,
    // to check the live recolouring with screenshots.
    internal static int AccentLiveTest = -1;

    private void StartSettingsShot()
    {
        if (AccentLiveTest >= 0)
        {
            var later = new Timer { Interval = 2000 };
            later.Tick += delegate { later.Stop(); later.Dispose(); ApplyAccent(AccentLiveTest); };
            Shown += delegate { later.Start(); };
        }
        if (SettingsShotFile == null) return;
        var timer = new Timer { Interval = 4000 };
        timer.Tick += delegate {
            timer.Stop(); timer.Dispose();
            var window = CreateSettingsWindow();
            window.StartPosition = FormStartPosition.Manual; window.Location = new Point(20, 20);
            window.Show(this);
            Application.DoEvents();
            var body = window.Controls.OfType<Panel>().First();
            for (int part = 0; part < 2; part++)
            {
                if (part == 1) { body.AutoScrollPosition = new Point(0, 10000); Application.DoEvents(); }
                using (var shot = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(shot, new Rectangle(Point.Empty, window.Size));
                    shot.Save(SettingsShotFile.Replace(".png", part == 0 ? "-1.png" : "-2.png"));
                }
            }
            window.Close(); window.Dispose();
            Close();
        };
        Shown += delegate { timer.Start(); };
    }

    private Form CreateSettingsWindow()
    {
        var window = new Form { Text = UiText.Get("Ayarlar · Pursuit Lab"), Icon = Icon, ShowIcon = true,
            BackColor = Ink.Surface, ForeColor = Ink.Text, Font = Font, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(760, 700) };
        {
            var body = new Panel { AutoScroll = true, BackColor = Ink.Surface, Bounds = new Rectangle(0, 0, 760, 636) };
            window.Controls.Add(body);
            Put(body, Label(UiText.Get("Ayarlar"), TextColor, 22, true), 28, 18);
            Put(body, Label(UiText.Get("Değişiklikler hemen uygulanır ve bir sonraki açılış için saklanır."), Muted, 10), 30, 62);
            int top = 100;
            var sections = new List<EditorCard>();
            Func<string, string, EditorCard> section = (title, note) => {
                var card = new EditorCard { BackColor = Ink.Raised, Corner = 10, Width = 700 };
                Put(body, card, 28, top);
                var mark = new SlashMark { Size = new Size(12, 20) };
                Put(card, mark, 20, 20);
                Put(card, Label(title.ToUpper(UiCulture), TextColor, 11, true), 40, 18);
                if (note != null) Put(card, Label(note, Muted, 9), 22, 46);
                sections.Add(card);
                return card;
            };
            Action<EditorCard> close = card => {
                int bottom = card.Controls.Cast<Control>().Max(c => c.Bottom);
                card.Height = bottom + 18;
                top = card.Bottom + 14;
            };
            Func<EditorCard, int, string, string, bool, Action<bool>, CheckBox> check = (card, y, text, help, value, changed) => {
                var box = new CheckBox { Text = text, Checked = value, AutoSize = true, ForeColor = TextColor, Font = Ink.Face(10, false), Cursor = Cursors.Hand };
                Put(card, box, 22, y);
                if (help != null) Put(card, Label(help, Muted, 8), 41, y + 24);
                box.CheckedChanged += (s, e) => { changed(box.Checked); PursuitSettings.Save(); };
                return box;
            };

            var language = section(UiText.Get("Dil"), null);
            var picker = LanguagePicker();
            Put(language, picker, 22, 52);
            var applyLanguage = Button(UiText.Get("Dili uygula"), 156);
            applyLanguage.Enabled = false;
            picker.SelectedIndexChanged += (s, e) => {
                applyLanguage.Enabled = UiText.Codes[picker.SelectedIndex] != PursuitSettings.Language;
            };
            applyLanguage.Click += (s, e) => {
                window.Tag = UiText.Codes[picker.SelectedIndex];
                window.DialogResult = DialogResult.Retry;
            };
            Put(language, applyLanguage, 190, 50);
            close(language);

            // Appearance.
            var look = section(UiText.Get("Görünüm"), null);
            Put(look, Label(UiText.Get("Vurgu rengi"), Muted, 9, true), 22, 52);
            var swatches = new List<AccentSwatch>();
            var accentName = Label("", TextColor, 10, true);
            var restartNote = Label("", Ink.Warn, 9);
            Action describeAccent = () => {
                accentName.Text = UiText.Get(PursuitSettings.Accents[PursuitSettings.AccentIndex].Name);
                restartNote.Text = "";
                foreach (var swatch in swatches) { swatch.Chosen = swatch.Index == PursuitSettings.AccentIndex; swatch.Invalidate(); }
            };
            for (int i = 0; i < PursuitSettings.Accents.Length; i++)
            {
                var swatch = new AccentSwatch(i);
                swatch.Click += (s, e) => { ApplyAccent(swatch.Index); describeAccent(); };
                hints.SetToolTip(swatch, UiText.Get(PursuitSettings.Accents[i].Name));
                Put(look, swatch, 20 + i * 48, 74);
                swatches.Add(swatch);
            }
            Put(look, accentName, 270, 80);
            Put(look, restartNote, 270, 101);
            describeAccent();
            check(look, 130, UiText.Get("Hafif animasyonlar"), UiText.Get("Sayfa geçişleri, sayaçlar ve kart hareketleri."), StudioMotion.Enabled, on => {
                StudioMotion.Enabled = on; motionSetting.Checked = on; PursuitSettings.Motion = on;
                if (!on) { pageReveal.Stop(); rivalPortrait.FinishMotion(); }
            });
            check(look, 180, UiText.Get("Açılış animasyonu"), UiText.Get("Uygulama açılırken logo gösterisi. Hafif animasyonlar kapalıyken hiç gösterilmez."), PursuitSettings.Intro,
                on => PursuitSettings.Intro = on);
            check(look, 230, UiText.Get("Üstte kayıt sağlığı göstergesini göster"), UiText.Get("Tek bakışta kayıt durumu; tıklayınca MD5, CRC1, VERİ ve CRC2 ayrıntıları açılır."), PursuitSettings.HealthChips,
                on => { PursuitSettings.HealthChips = on; ApplyDisplaySettings(); });
            close(look);

            // Save safety.
            var safety = section(UiText.Get("Kayıt güvenliği"), null);
            Put(safety, Label(UiText.Get("Saklanacak yedek sayısı"), TextColor, 10), 22, 54);
            var keep = new NumericUpDown();
            StyleNumber(keep, 90, 500);
            keep.Minimum = 5;
            keep.Value = PursuitSettings.BackupKeep;
            keep.ValueChanged += (s, e) => { PursuitSettings.BackupKeep = (int)keep.Value; PursuitSettings.Save(); };
            Put(safety, keep, 230, 51);
            Put(safety, Label(UiText.Get("Her kayıttan önce bir yedek alınır; bundan eskiler silinir. Hasarlı kopyalar hiç silinmez."), Muted, 8), 22, 80);
            check(safety, 108, UiText.Get("Kaydetmeden önce onay sor"), UiText.Get("\"Yedekle ve kaydet\" yapılacak değişikliklerin listesini gösterip onay ister."),
                PursuitSettings.ConfirmSave, on => PursuitSettings.ConfirmSave = on);
            check(safety, 158, UiText.Get("Oyun kaydı değişince otomatik yenile"), UiText.Get("Oyun yeni kayıt yazınca profil kendiliğinden yeniden okunur. Bekleyen değişiklik varsa dokunulmaz."),
                PursuitSettings.AutoRefresh, on => { PursuitSettings.AutoRefresh = on; ApplyDisplaySettings(); });
            close(safety);

            // Diagnostics.
            var diag = section(UiText.Get("Teşhis"), UiText.Get("Ham kayıt bilgileri; sorun ararken işe yarar, günlük kullanımda gizlenebilir."));
            check(diag, 74, UiText.Get("Garaj kartlarında Teşhis düğmesini göster"), null, PursuitSettings.GarageDiagnostics,
                on => { PursuitSettings.GarageDiagnostics = on; ApplyDisplaySettings(); });
            check(diag, 104, UiText.Get("Araç atölyesinde parça bloğu satırını göster"), null, PursuitSettings.PartDiagnostics,
                on => { PursuitSettings.PartDiagnostics = on; ApplyDisplaySettings(); });
            close(diag);

            // Folders.
            var folders = section(UiText.Get("Klasörler"), null);
            Func<int, string, string, Func<string>, Button> folderRow = (y, title, path, open) => {
                Put(folders, Label(title, TextColor, 10, true), 22, y);
                var where = Label(path, Muted, 8);
                where.AutoSize = false; where.AutoEllipsis = true; where.Size = new Size(520, 18);
                Put(folders, where, 22, y + 22);
                var button = Button(UiText.Get("Klasörü aç"), 120);
                button.Height = 30;
                button.Click += (s, e) => Run(() => {
                    string target = open();
                    if (target == null) return;
                    Directory.CreateDirectory(target);
                    Process.Start("explorer.exe", "\"" + target + "\"");
                });
                Put(folders, button, 560, y + 4);
                return button;
            };
            string backups = Selected == null ? UiText.Get("Önce bir kayıt seç.") : BackupFolder();
            folderRow(54, UiText.Get("Bu kaydın yedekleri"), backups, () => Selected == null ? null : BackupFolder()).Enabled = Selected != null;
            folderRow(104, UiText.Get("Kayıt dosyası"), Selected == null ? UiText.Get("Kayıt seçilmedi.") : Selected.FilePath,
                () => Selected == null ? null : Path.GetDirectoryName(Selected.FilePath)).Enabled = Selected != null;
            folderRow(154, UiText.Get("Ayar dosyası"), PursuitSettings.FilePath, () => Path.GetDirectoryName(PursuitSettings.FilePath));
            close(folders);

            // About.
            var about = section(UiText.Get("Hakkında"), null);
            Put(about, Label(UiText.Get("Pursuit Lab  ·  sürüm ") + AppVersion, TextColor, 10, true), 22, 54);
            var credit = Label(UiText.Get("Need for Speed: Most Wanted (web) kayıt düzenleyicisi. Kayıt yapısıyla ilgili bilgilerin bir kısmı ") +
                UiText.Get("sprintstate/nfs-mw-save-editor (GPL-3.0) projesinin belgelerinden alınmıştır. Oyun ikonları ve görselleri oyunun kendisine aittir."),
                Muted, 9);
            credit.MaximumSize = new Size(650, 0);
            Put(about, credit, 22, 80);
            close(about);
            body.AutoScrollMargin = new Size(0, 20);

            var reset = Button(UiText.Get("Varsayılanlara dön"), 170);
            reset.Click += (s, e) => {
                if (DarkMessage.Show(window, UiText.Get("Bütün ayarlar ilk hâline dönsün mü?"), UiText.Get("Ayarlar"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                PursuitSettings.Reset();
                StudioMotion.Enabled = PursuitSettings.Motion; motionSetting.Checked = PursuitSettings.Motion;
                ApplyDisplaySettings();
                window.Close();
            };
            reset.SetBounds(28, 650, 170, 36);
            window.Controls.Add(reset);
            var done = Button(UiText.Get("Kapat"), 120);
            done.DialogResult = DialogResult.OK;
            done.SetBounds(760 - 28 - 120, 650, 120, 36);
            window.Controls.Add(done);
            window.CancelButton = done;
        }
        FieldFrame.WrapAll(window);
        return window;
    }
}
