using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

// One car in the gallery: where it comes from, its name, and a tick when chosen.
internal sealed class CarTile : Control
{
    private bool selected, hover;
    private readonly string title, source;
    private readonly bool boss;

    internal CarTile(string title, string source, bool boss)
    {
        this.title = title;
        this.source = source;
        this.boss = boss;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 8, 8);
        AccessibleRole = AccessibleRole.CheckButton;
        AccessibleName = title + " · " + source;
    }

    internal bool Selected
    {
        get { return selected; }
        set { if (selected == value) return; selected = value; Invalidate(); }
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ink.Raised : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = EditorCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), 8))
        using (var fill = new SolidBrush(selected ? Ink.AccentDim : hover ? Ink.Hover : Ink.Field))
        using (var edge = new Pen(selected ? Ink.Accent : Ink.Line, selected ? 1.6f : 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, source, Ink.Face(8, true), new Rectangle(12, 10, Width - 48, 16),
            boss ? Ink.AccentLit : Ink.Muted, flags);
        TextRenderer.DrawText(g, title, Ink.Face(10, true), new Rectangle(12, 30, Width - 24, 22), Ink.Text, flags);
        // Tick: filled blue circle when chosen, a faint ring otherwise.
        var mark = new Rectangle(Width - 30, 9, 18, 18);
        if (selected)
        {
            using (var fill = new SolidBrush(Ink.Accent)) g.FillEllipse(fill, mark);
            using (var tick = new Pen(Ink.OnAccent, 2f))
                g.DrawLines(tick, new[] { new Point(mark.X + 5, mark.Y + 9), new Point(mark.X + 8, mark.Y + 12), new Point(mark.X + 13, mark.Y + 6) });
        }
        else using (var ring = new Pen(Ink.Faint, 1.4f)) g.DrawEllipse(ring, mark);
    }
}

// Workshop card 02: every addable car in one place (15 Blacklist builds, fetched from
// the pinned commit and hash-checked, plus the built-in bonus library), picked as a
// batch and prepared together. Nothing is written until "Yedekle ve kaydet".
internal sealed partial class SaveWindow
{
    private sealed class GalleryItem
    {
        internal string Key, Title, Source, Json;
        internal bool Boss;
        internal int BossIndex;
    }

    private readonly List<GalleryItem> galleryItems = new List<GalleryItem>();
    private readonly HashSet<string> gallerySelected = new HashSet<string>();
    private readonly FlowLayoutPanel galleryFlow = new EditorFlowPanel(), galleryPending = new EditorFlowPanel();
    private readonly Button[] galleryFilters = new Button[3], galleryTargets = new Button[2];
    private readonly TextBox gallerySearch = new TextBox();
    private readonly Label galleryCounter = new Label(), galleryPendingTitle = new Label();
    private Button galleryPrepare, galleryAddJson;
    private int galleryFilter;
    private bool galleryCareer = true, galleryBusy;

    private void BuildGallery(EditorCard card)
    {
        Put(card, Label(UiText.Get("02 / Araç galerisi"), Accent, 15, true), 20, 18);
        for (int i = 0; i < BossBuilds.Length; i++)
            galleryItems.Add(new GalleryItem {
                Key = "boss." + i, Boss = true, BossIndex = i,
                Title = BossBuilds[i].Replace('_', ' ').Replace("RX 8", "RX-8"),
                Source = "BLACKLIST #" + (i + 1) + " · " + Rivals[i + 1]
            });
        var library = Assembly.GetExecutingAssembly();
        foreach (var name in library.GetManifestResourceNames().Where(n => n.StartsWith("bonus.", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal))
            using (var stream = library.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream))
                galleryItems.Add(new GalleryItem { Key = name, Title = BonusTitle(name), Source = "BONUS", Json = reader.ReadToEnd() });

        string[] filters = { UiText.Get("Tümü"), "Blacklist", "Bonus" };
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            var button = galleryFilters[i] = Button(filters[i], 92);
            button.Height = 32;
            button.Click += (s, e) => { galleryFilter = index; RenderGallery(); };
            card.Controls.Add(button);
        }
        gallerySearch.BackColor = Input; gallerySearch.ForeColor = TextColor; gallerySearch.BorderStyle = BorderStyle.FixedSingle;
        gallerySearch.Font = Ink.Face(10, false); gallerySearch.AccessibleName = UiText.Get("Araç ara");
        gallerySearch.TextChanged += (s, e) => RenderGallery();
        card.Controls.Add(gallerySearch);
        hints.SetToolTip(gallerySearch, UiText.Get("Model adına göre ara"));
        CueBanner(gallerySearch, UiText.Get("Araç ara…  (model veya rakip adı)"));

        string[] targets = { UiText.Get("Kariyer"), UiText.Get("Arabalarım") };
        for (int i = 0; i < 2; i++)
        {
            bool career = i == 0;
            var button = galleryTargets[i] = Button(targets[i], 108);
            button.Height = 32;
            button.Click += (s, e) => { galleryCareer = career; RefreshGalleryState(); };
            card.Controls.Add(button);
        }
        hints.SetToolTip(galleryTargets[0], "Kariyer garajı: polis takibi ve Heat ile birlikte kullanılan araçlar.");
        hints.SetToolTip(galleryTargets[1], "Arabalarım: hızlı yarış koleksiyonu.");

        galleryFlow.AutoScroll = true;
        galleryFlow.BackColor = card.BackColor;
        galleryFlow.Padding = new Padding(0, 0, 0, 4);
        card.Controls.Add(galleryFlow);

        Format(galleryPendingTitle, Muted, 8, true);
        card.Controls.Add(galleryPendingTitle);
        galleryPending.AutoScroll = true; galleryPending.WrapContents = true;
        galleryPending.BackColor = card.BackColor;
        card.Controls.Add(galleryPending);

        Format(galleryCounter, Muted, 10, true);
        card.Controls.Add(galleryCounter);
        galleryAddJson = Button(UiText.Get("JSON dosyası ekle…"), 160);
        galleryAddJson.Click += (s, e) => Run(AddBuildFiles);
        card.Controls.Add(galleryAddJson);
        galleryPrepare = Button(UiText.Get("Seçilenleri hazırla"), 190);
        galleryPrepare.BackColor = Ink.Accent; galleryPrepare.ForeColor = Ink.OnAccent;
        galleryPrepare.FlatAppearance.MouseOverBackColor = Ink.AccentLit;
        galleryPrepare.Click += async (s, e) => await PrepareGallerySelection();
        card.Controls.Add(galleryPrepare);
        RenderGallery();
    }

    private void RenderGallery()
    {
        galleryFlow.SuspendLayout();
        foreach (Control old in galleryFlow.Controls.Cast<Control>().ToArray()) old.Dispose();
        string query = gallerySearch.Text.Trim();
        foreach (var item in galleryItems)
        {
            if (galleryFilter == 1 && !item.Boss || galleryFilter == 2 && item.Boss) continue;
            if (query.Length > 0 && item.Title.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                item.Source.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
            var key = item.Key;
            var tile = new CarTile(item.Title, item.Source, item.Boss) { Selected = gallerySelected.Contains(key), Size = new Size(GalleryTileWidth(), 64) };
            tile.Click += (s, e) => {
                if (!gallerySelected.Remove(key)) gallerySelected.Add(key);
                ((CarTile)s).Selected = gallerySelected.Contains(key);
                RefreshGalleryState();
            };
            galleryFlow.Controls.Add(tile);
        }
        if (galleryFlow.Controls.Count == 0) galleryFlow.Controls.Add(Label(UiText.Get("Bu filtreyle araç bulunamadı."), Muted, 10));
        galleryFlow.ResumeLayout();
        RefreshGalleryState();
    }

    private int GalleryTileWidth()
    {
        int usable = Math.Max(160, galleryFlow.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
        return Math.Max(160, usable / Arrange.Columns(usable, 190, 8) - 8);
    }

    private int FreeCareerSlots()
    {
        if (snapshot == null) return 0;
        return SaveMoney.GarageCapacity - garageSlots.Length - pendingBuilds.Count(b => b.Career);
    }

    // Counter, button captions, filter and target highlights, and the prepared strip.
    private void RefreshGalleryState()
    {
        if (galleryPrepare == null) return;
        for (int i = 0; i < 3; i++) PaintChoice(galleryFilters[i], galleryFilter == i);
        for (int i = 0; i < 2; i++) PaintChoice(galleryTargets[i], galleryCareer == (i == 0));
        int count = gallerySelected.Count, free = FreeCareerSlots();
        galleryCounter.Text = snapshot == null ? UiText.Get("Araç eklemek için düzenlenebilir bir kayıt seç.") :
            (count == 0 ? UiText.Get("Araç seçilmedi") : count + UiText.Get(" araç seçildi")) +
            (galleryCareer ? UiText.Get("   ·   Kariyerde ") + Math.Max(0, free) + UiText.Get(" boş yuva") : "   ·   Arabalarım");
        galleryCounter.ForeColor = galleryCareer && count > free ? Ink.Bad : count > 0 ? Ink.AccentLit : Muted;
        galleryPrepare.Text = galleryBusy ? UiText.Get("İndiriliyor…") : count == 0 ? UiText.Get("Seçilenleri hazırla") : count + UiText.Get(" aracı hazırla");
        galleryPrepare.Enabled = Editable && !galleryBusy && count > 0 && (!galleryCareer || count <= free);
        galleryAddJson.Enabled = Editable && !galleryBusy;

        galleryPending.SuspendLayout();
        foreach (Control old in galleryPending.Controls.Cast<Control>().ToArray()) old.Dispose();
        for (int i = 0; i < pendingBuilds.Count; i++)
        {
            var build = pendingBuilds[i];
            var chip = Button(build.Name + "  ·  " + (build.Career ? UiText.Get("Kariyer") : UiText.Get("Arabalarım")) + "   ×", 10);
            chip.AutoSize = true; chip.Height = 28; chip.Margin = new Padding(0, 0, 6, 6);
            chip.BackColor = Ink.AccentDim; chip.Font = Ink.Face(9, false);
            hints.SetToolTip(chip, UiText.Get("Hazırlananlardan çıkar"));
            chip.Click += (s, e) => {
                pendingBuilds.Remove(build);
                UpdatePending();
                Message(build.Name + " hazırlananlardan çıkarıldı.");
            };
            galleryPending.Controls.Add(chip);
        }
        galleryPending.ResumeLayout();
        galleryPendingTitle.Text = pendingBuilds.Count == 0 ? UiText.Get("HAZIRLANAN ARAÇ YOK") : UiText.Get("HAZIRLANANLAR  ·  ") + pendingBuilds.Count;
    }

    private static void PaintChoice(Button button, bool on)
    {
        button.BackColor = on ? Ink.Accent : Ink.Field;
        button.ForeColor = on ? Ink.OnAccent : Ink.Text;
        button.FlatAppearance.MouseOverBackColor = on ? Ink.AccentLit : Ink.Hover;
    }

    // Card layout. flowHeight is the space given to the tile grid; the card grows with it.
    private void LayoutGallery(int width, int flowHeight)
    {
        if (galleryPrepare == null) return;
        int inner = width - 2 * Space.Inner;
        int x = Space.Inner;
        foreach (var button in galleryFilters) { button.Location = new Point(x, 60); x = button.Right + 6; }
        galleryTargets[1].Location = new Point(width - Space.Inner - galleryTargets[1].Width, 60);
        galleryTargets[0].Location = new Point(galleryTargets[1].Left - 6 - galleryTargets[0].Width, 60);
        // The search box sits between the filters and the targets when there is room;
        // on a narrow card it gets its own full-width line instead of covering a button.
        int searchRoom = galleryTargets[0].Left - x - 24;
        int flowTop = 106;
        if (searchRoom >= 140) gallerySearch.SetBounds(x + 8, 62, searchRoom, 30);
        else if (galleryTargets[0].Left >= x + 10)
        { gallerySearch.SetBounds(Space.Inner, 104, inner, 30); flowTop = 146; }
        else
        {
            // Too narrow for filters and targets on one line: the targets move down
            // beside the search box, so no two buttons ever touch.
            galleryTargets[1].Location = new Point(width - Space.Inner - galleryTargets[1].Width, 104);
            galleryTargets[0].Location = new Point(galleryTargets[1].Left - 6 - galleryTargets[0].Width, 104);
            gallerySearch.SetBounds(Space.Inner, 105, galleryTargets[0].Left - Space.Inner - 12, 30);
            flowTop = 148;
        }
        galleryFlow.SetBounds(Space.Inner, flowTop, inner, Math.Max(140, flowHeight));
        int tileWidth = GalleryTileWidth();
        foreach (var tile in galleryFlow.Controls.OfType<CarTile>()) tile.Width = tileWidth;
        galleryPendingTitle.Location = new Point(Space.Inner + 2, galleryFlow.Bottom + 12);
        // Two rows of chips; more scroll vertically.
        galleryPending.SetBounds(Space.Inner, galleryPendingTitle.Bottom + 6, inner, 68);
        int row = galleryPending.Bottom + 12;
        // Buttons are as wide as their caption, so the text is never cut.
        galleryAddJson.Width = CaptionWidth(galleryAddJson, 150);
        galleryPrepare.Width = Math.Max(CaptionWidth(galleryPrepare, 170), TextRenderer.MeasureText(UiText.Get("İndiriliyor…"), galleryPrepare.Font).Width + 40);
        // The counter goes beside the buttons when it fits, otherwise on its own line
        // above them, so it never slides under a button.
        galleryCounter.AutoSize = false;
        galleryCounter.AutoEllipsis = true;
        // Measured on the longest text it can show, so selecting cars never moves the row.
        int counterWidth = 6 + Math.Max(
            TextRenderer.MeasureText("88 araç seçildi   ·   Kariyerde 88 boş yuva", galleryCounter.Font).Width,
            TextRenderer.MeasureText(UiText.Get("Araç eklemek için düzenlenebilir bir kayıt seç."), galleryCounter.Font).Width);
        int buttonsWidth = galleryPrepare.Width + 8 + galleryAddJson.Width;
        bool ownLine = counterWidth > inner - buttonsWidth - 16;
        if (ownLine)
        {
            galleryCounter.SetBounds(Space.Inner + 2, row, inner - 4, 22);
            row += 28;
        }
        else galleryCounter.SetBounds(Space.Inner + 2, row + 8, inner - buttonsWidth - 16, 22);
        galleryPrepare.SetBounds(width - Space.Inner - galleryPrepare.Width, row, galleryPrepare.Width, 36);
        galleryAddJson.SetBounds(galleryPrepare.Left - 8 - galleryAddJson.Width, row, galleryAddJson.Width, 36);
    }

    private static int CaptionWidth(Button button, int minimum)
    {
        int text = TextRenderer.MeasureText(button.Text, button.Font).Width;
        int icon = button.Image != null ? button.Image.Width + 8 : 0;
        return Math.Max(minimum, text + icon + 40);
    }

    private async Task<string> FetchBossBuild(int index)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        string url = "https://raw.githubusercontent.com/sprintstate/nfs-mw-save-editor/" + TemplateCommit +
            "/nfs_mw_save_editor/assets/unique_cars/blacklist/boss_car_snapshot_" + BossBuilds[index] + ".json";
        byte[] data;
        using (var client = new WebClient()) data = await client.DownloadDataTaskAsync(new Uri(url));
        return VerifiedTemplate(data, BossBuildHashes[index]);
    }

    private async Task PrepareGallerySelection()
    {
        if (!Editable || galleryBusy || gallerySelected.Count == 0) return;
        var original = snapshot;
        bool career = galleryCareer;
        var chosen = galleryItems.Where(item => gallerySelected.Contains(item.Key)).ToList();
        int bosses = chosen.Count(item => item.Boss), fetched = 0;
        galleryBusy = true;
        RefreshGalleryState();
        try
        {
            var builds = new List<GarageData.Build>();
            foreach (var item in chosen)
            {
                string json = item.Json;
                if (item.Boss)
                {
                    Message("Blacklist arabaları indiriliyor ve doğrulanıyor…  " + (++fetched) + " / " + bosses);
                    json = await FetchBossBuild(item.BossIndex);
                }
                var build = GarageData.Build.Read(json, career);
                if (!item.Boss) build.Name = item.Title;
                builds.Add(build);
            }
            if (IsDisposed) return;
            if (snapshot != original) throw new InvalidOperationException(UiText.Get("Kayıt bu sırada değişti. Seçimi yeniden hazırla."));
            StageBuilds(builds.ToArray());
            gallerySelected.Clear();
            RenderGallery();
        }
        catch (WebException) { if (!IsDisposed) Fail(UiText.Get("Blacklist arabası indirilemedi. İnternet bağlantını kontrol et ya da JSON dosyasını elle ekle.")); }
        catch (Exception error) { if (!IsDisposed) Fail(error.Message); }
        finally { galleryBusy = false; if (!IsDisposed) RefreshGalleryState(); }
    }

    // Several exported car files at once, prepared together for the chosen target.
    private void AddBuildFiles()
    {
        if (!Editable) return;
        using (var picker = new OpenFileDialog { Title = UiText.Get("Eklenecek araç JSON dosyalarını seç"), Multiselect = true,
            CheckFileExists = true, Filter = "Araç yapısı|*.json|Tüm dosyalar|*.*" })
        {
            if (picker.ShowDialog(DialogOwner) != DialogResult.OK) return;
            var builds = picker.FileNames.Select(path => {
                if (new FileInfo(path).Length > 64000) throw new InvalidDataException(Path.GetFileName(path) + " · araç şablonu çok büyük.");
                try { return GarageData.Build.Read(File.ReadAllText(path), galleryCareer); }
                catch (InvalidDataException error) { throw new InvalidDataException(Path.GetFileName(path) + " · " + error.Message, error); }
            }).ToArray();
            StageBuilds(builds);
        }
    }
}
