using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SaveWindow
{
    private readonly EditorCard route = new EditorCard(), racesBand = new EditorCard(),
        goalsBand = new EditorCard(), rewardsBand = new EditorCard();
    private readonly FlowLayoutPanel raceTiles = new EditorFlowPanel(), goalTiles = new EditorFlowPanel(), offerTiles = new EditorFlowPanel();
    private readonly RivalStop[] stops = new RivalStop[15];
    private Button blacklistPrepare, reviewChanges;
    private byte[] progressSource;
    private BlacklistProgress progress;
    private int inspectedRank;
    private int activePage = 5;

    private void BuildBlacklistPage()
    {
        var page = panels[1];
        page.Controls.Clear();
        page.BackColor = Ink.Surface;
        page.AutoScroll = true;
        page.Controls.Add(rivalPortrait);
        route.BackColor = Ink.Raised;
        route.Stroke = Ink.Line;
        page.Controls.Add(route);
        for (int i = 0; i < stops.Length; i++)
        {
            int index = i;
            var stop = stops[i] = new RivalStop(15 - i, Rivals[15 - i]);
            stop.Click += (sender, args) => rivalList.SelectedIndex = index;
            route.Controls.Add(stop);
        }

        BuildBand(page, racesBand, raceTiles, UiText.Get("YARIŞLAR"));
        BuildBand(page, goalsBand, goalTiles, UiText.Get("POLİS GÖREVLERİ"));
        BuildBand(page, rewardsBand, offerTiles, UiText.Get("ÖDÜL İŞARETLERİ"));
        Put(rewardsBand, Label(UiText.Get("6 karttan 2'sini seçersin  ·  bonus kartlar önce"), Muted, 9), 210, 15);
        blacklistPrepare = Button(UiText.Get("Aşamayı hazırla"), 177);
        blacklistPrepare.BackColor = Ink.Accent;
        blacklistPrepare.ForeColor = Ink.OnAccent;
        blacklistPrepare.FlatAppearance.MouseOverBackColor = Ink.AccentLit;
        blacklistPrepare.Click += (sender, args) => Run(ChooseStagePreparation);
        studioFooter.Controls.Add(blacklistPrepare);
        reviewChanges = studioFooter.Controls.OfType<Button>().Single(button => button.Text == UiText.Get("Değişiklikleri gör"));
        RefreshBlacklist();
    }

    private void BuildBand(Control page, EditorCard band, FlowLayoutPanel flow, string title)
    {
        band.BackColor = Ink.Raised;
        band.Stroke = Ink.Line;
        page.Controls.Add(band);
        // Section heading: a slanted blue slash and the title in the italic display face.
        Put(band, new SlashMark { Size = new Size(14, 22) }, 14, 11);
        var heading = new Label { Text = title, AutoSize = true, ForeColor = TextColor, Font = Ink.Display(13) };
        Put(band, heading, 34, 9);
        flow.AutoScroll = true;
        flow.WrapContents = false;
        flow.BackColor = band.BackColor;
        band.Controls.Add(flow);
    }

    private void LayoutBlacklist()
    {
        if (blacklistPrepare == null) return;
        var page = panels[1];
        var scroll = page.AutoScrollPosition;
        int width = page.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 3 - Space.Edge;
        int edge = scroll.X + Space.Edge;
        const int gap = 10;
        const int routeHeight = 76;

        // These were fixed pixel heights that stopped short of the window and left a
        // dead band below the rewards. The three flexible rows now share what is there,
        // within limits that keep the hero portrait and the tiles in proportion.
        int spare = Math.Max(420, page.ClientSize.Height - gap * 3 - 4) - routeHeight;
        int heroHeight = Math.Max(218, Math.Min(306, spare * 42 / 100));
        int rewardHeight = Math.Max(196, Math.Min(214, spare * 24 / 100));
        int activityHeight = Math.Max(210, spare - heroHeight - rewardHeight);
        int y = scroll.Y;
        rivalPortrait.SetBounds(edge, y, width, heroHeight);
        y += heroHeight + gap;
        route.SetBounds(edge, y, width, routeHeight);
        int routeWidth = width - 16;
        for (int i = 0; i < stops.Length; i++)
        {
            int left = i * routeWidth / 15;
            stops[i].SetBounds(8 + left, 0, (i + 1) * routeWidth / 15 - left, routeHeight);
        }
        y += routeHeight + gap;
        int raceWidth = (width - gap) * 55 / 100;
        racesBand.SetBounds(edge, y, raceWidth, activityHeight);
        goalsBand.SetBounds(edge + raceWidth + gap, y, width - raceWidth - gap, activityHeight);
        y += activityHeight + gap;
        rewardsBand.SetBounds(edge, y, width, rewardHeight);
        page.AutoScrollMinSize = new Size(0, heroHeight + routeHeight + activityHeight + rewardHeight + gap * 3);
        SizeTiles(racesBand, raceTiles);
        SizeTiles(goalsBand, goalTiles);
        SizeTiles(rewardsBand, offerTiles);
        LayoutBlacklistFooter();
    }

    private static void SizeTiles(EditorCard band, FlowLayoutPanel flow)
    {
        flow.SetBounds(14, 46, Math.Max(1, band.Width - 28), Math.Max(1, band.Height - 58));
        int count = flow.Controls.OfType<BlacklistTile>().Count();
        if (count == 0) return;
        int width = Math.Max(84, flow.Width / count - 12);
        bool needsScroll = (width + 12) * count > flow.Width;
        foreach (var tile in flow.Controls.OfType<BlacklistTile>())
            tile.Size = new Size(width, flow.Height - 1 - (needsScroll ? SystemInformation.HorizontalScrollBarHeight : 0));
    }

    private void RefreshBlacklist()
    {
        if (blacklistPrepare == null || rivalList.SelectedIndex < 0) return;
        bool loaded = progress == null || progressSource != snapshot;
        if (loaded)
        {
            progressSource = snapshot;
            progress = BlacklistProgress.Read(snapshot);
        }
        int rank = 15 - rivalList.SelectedIndex;
        for (int i = 0; i < stops.Length; i++)
            stops[i].ShowState(i == rivalList.SelectedIndex, progress.Defeated(15 - i), progress.Current == 15 - i,
                i > 0 && progress.Defeated(16 - i));
        rivalPortrait.SavedRival = progress.Current > 0 ?
            UiText.Get("Kayıttaki rakip  ·  #") + progress.Current + " " + Rivals[progress.Current] : UiText.Get("Kayıt seçilmedi");
        // A beaten rival carries the DEFEATED stamp; it is pressed on when the rival
        // is opened, not every time the save is re-read.
        rivalPortrait.SetDefeated(progress.Defeated(rank), inspectedRank != rank);

        if (loaded || inspectedRank != rank)
        {
            inspectedRank = rank;
            var races = progress.Races == null ? null : progress.Races.Where(item => item.Rank == rank).ToArray();
            var goals = progress.Goals == null ? null : progress.Goals.Where(item => item.Rank == rank).ToArray();
            rivalPortrait.RaceWins = races == null ? (int?)null : races.Count(item => item.Done && !item.Boss);
            rivalPortrait.GoalWins = goals == null ? (int?)null : goals.Count(item => item.Done);
            rivalPortrait.Bounty = progress.Current > 0 ? (long?)progress.Bounty : null;
            string who = "#" + rank + " " + Rivals[rank].ToUpperInvariant();
            RenderEventTiles(raceTiles, races, who + UiText.Get("  ·  YARIŞLAR"));
            RenderEventTiles(goalTiles, goals, who + UiText.Get("  ·  POLİS HEDEFLERİ"));
            RenderOfferTiles(rank);
            SizeTiles(racesBand, raceTiles);
            SizeTiles(goalsBand, goalTiles);
            SizeTiles(rewardsBand, offerTiles);
        }
        rivalPortrait.Invalidate();
        UpdateBlacklistControls();
    }

    private static void ClearTiles(FlowLayoutPanel flow)
    {
        foreach (Control child in flow.Controls.Cast<Control>().ToArray()) child.Dispose();
        flow.AutoScrollPosition = Point.Empty;
    }

    private void RenderEventTiles(FlowLayoutPanel flow, BlacklistProgress.Event[] events, string section)
    {
        flow.SuspendLayout();
        try
        {
            ClearTiles(flow);
            if (events == null || events.Length == 0)
            {
                flow.Controls.Add(Label(events == null ? UiText.Get("Bu kayıt için veri okunamadı.") : UiText.Get("Bu aşamada etkinlik kaydı yok."), Muted, 10));
                return;
            }
            foreach (var group in events.GroupBy(item => new {item.Name, item.Icon, item.Boss}))
            {
                var rows = group.ToArray();
                int done = rows.Count(item => item.Done);
                string name = group.Key.Boss ? UiText.Get("Rakip") :
                    UiText.Get(group.Key.Name == "Kontrol noktası" ? "Kontrol" : group.Key.Name);
                string count = done == rows.Length ? UiText.Get("Tamamlandı") : done == 0 ? UiText.Get("Tamamlanmadı") :
                    done + " / " + rows.Length + UiText.Get(" tamamlandı");
                var tile = new BlacklistTile(name, group.Key.Icon, count, done == rows.Length);
                // The board shows every event of this rival and opens on the clicked kind.
                int start = Array.IndexOf(events, rows[0]);
                tile.Click += (sender, args) => ShowEventBoard(section, events.Select(item => new BoardItem {
                    EditableRace = Editable && pendingStage == null && !progress.Endgame && item.Rank == progress.Current &&
                        item.RaceHash.HasValue && !item.Boss && !item.Done ? item.RaceHash : null,
                    Title = (item.Boss ? UiText.Get("Rakip serisi · ") : "") + UiText.Get(item.Name), Icon = item.Icon,
                    Done = item.Done, Locked = item.Locked && !item.Done,
                    Status = item.Done ? UiText.Get("Tamamlandı") : item.Locked ? UiText.Get("Kilitli") : UiText.Get("Tamamlanmadı"),
                    Detail = item.Detail, Tag = item.Boss ? UiText.Get("RAKİP") : null }).ToArray(), start);
                flow.Controls.Add(tile);
            }
        }
        finally { flow.ResumeLayout(); }
    }

    // Marker card names and art. Ids 18 (pink slip) and 19 (cash) are reward-only and
    // have no Junkman inventory entry, so they are named here.
    private static int MarkerIndex(int id) { return id <= 16 ? id - 1 : id == 17 ? 16 : id == 20 ? 17 : 18; }
    private static string OfferTitle(int id) { return id == 18 ? UiText.Get("Pembe kâğıt") : id == 19 ? UiText.Get("Ekstra para") : UiText.Get(Markers[MarkerIndex(id)]); }
    private static string OfferIcon(int id) { return id == 18 ? "pink_slip" : id == 19 ? "pol_money" : RewardIcons[MarkerIndex(id)]; }
    private static string OfferGroup(int id)
    {
        int group = BlacklistProgress.MarkerGroup(id);
        return group == 0 ? "BONUS" : group == 1 ? UiText.Get("GÖRSEL") : group == 2 ? UiText.Get("PARÇA") : UiText.Get("PERFORMANS");
    }

    private string OfferDetail(int id, int rank)
    {
        string note = "\r\n\r\nRakip yenilince altı kart kapalı olarak dizilir, ikisini seçersin. Oyun hangi kartları seçtiğini kayıtta saklamaz.";
        if (id == 18) return UiText.Get("Rakibin arabasının pembe kâğıdı: ") + BossBuilds[rank - 1].Replace('_', ' ') + UiText.Get(". Bir sonraki güvenli eve gidişinde araba garajında olur.") + note;
        if (id == 19) return UiText.Get("Ekstra para ödülü. Tutar oyun tarafından belirlenir.") + note;
        return RewardDescription(MarkerIndex(id)) + note;
    }

    private void RenderOfferTiles(int rank)
    {
        offerTiles.SuspendLayout();
        try
        {
            ClearTiles(offerTiles);
            if (progress.Current == 0 || rank == 1)
            {
                offerTiles.Controls.Add(Label(progress.Current == 0 ? UiText.Get("Ödül teklifini görmek için bir kayıt seç.") :
                    UiText.Get("Razor karşılaşmasında ödül işareti teklifi yok."), Muted, 10));
                return;
            }
            // All six cards, in the marker-select order: bonus, visual, part, performance.
            var offers = BlacklistProgress.RewardOffers(rank);
            var cards = offers.Select(id => new BoardItem { Title = OfferTitle(id), Icon = OfferIcon(id),
                Status = OfferGroup(id), Detail = OfferDetail(id, rank), Badge = false }).ToArray();
            for (int i = 0; i < offers.Length; i++)
            {
                int index = i, id = offers[i];
                var tile = new BlacklistTile(OfferTitle(id), OfferIcon(id), "", false, OfferGroup(id));
                tile.Click += (sender, args) => ShowEventBoard("#" + rank + " " + Rivals[rank].ToUpperInvariant() + UiText.Get("  ·  ÖDÜL KARTLARI"), cards, index);
                offerTiles.Controls.Add(tile);
            }
        }
        finally { offerTiles.ResumeLayout(); }
    }

    private void ShowBlacklistDetail(string title, string text)
    {
        using (var window = new Form { Text = title + " · Pursuit Lab", Icon = Icon, ShowIcon = true,
            ClientSize = new Size(560, 390), BackColor = Background, ForeColor = TextColor,
            Font = Font, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false })
        {
            Put(window, Label(title, TextColor, 19, true), 20, 16);
            var details = new TextBox { Multiline = true, ReadOnly = true, Text = text, ScrollBars = ScrollBars.Vertical,
                BackColor = Surface, ForeColor = TextColor, Width = 520, Height = 270,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Put(window, details, 20, 60);
            var close = Button(UiText.Get("Kapat"), 120);
            close.DialogResult = DialogResult.OK;
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Put(window, close, 420, 343);
            window.CancelButton = close;
            window.ShowDialog(DialogOwner);
        }
    }

    private void ChooseStagePreparation()
    {
        if (!Editable || rivalList.SelectedIndex < 0) return;
        var original = snapshot;
        using (var window = new Form { Text = UiText.Get("Aşamayı hazırla · Pursuit Lab"), Icon = Icon, ShowIcon = true,
            ClientSize = new Size(560, 270), BackColor = Background, ForeColor = TextColor,
            Font = Font, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false })
        {
            Put(window, Label(UiText.Get("Aşamayı hazırla"), TextColor, 21, true), 20, 15);
            Put(window, Label(rivalList.Text, RivalPortrait.Cobalt, 13, true), 22, 60);
            var variant = new ComboBox();
            StyleCombo(variant, 514);
            variant.Items.AddRange(stageVariant.Items.Cast<object>().ToArray());
            variant.SelectedIndex = stageVariant.SelectedIndex;
            Put(window, variant, 22, 100);
            Put(window, Wrapped(UiText.Get("Seçim, kariyer ilerlemesini bu aşamaya taşımak üzere hazırlanır. Kayda uygulamadan önce değişiklikleri inceleyebilirsin."),
                Muted, 10, 515, 54), 22, 145);
            var builtIn = Button(UiText.Get("Hazırla"), 145);
            builtIn.BackColor = RivalPortrait.Cobalt;
            builtIn.DialogResult = DialogResult.OK;
            var fromFile = Button(UiText.Get("Şablon dosyası seç…"), 182);
            fromFile.DialogResult = DialogResult.Yes;
            var cancel = Button(UiText.Get("Vazgeç"), 115);
            cancel.DialogResult = DialogResult.Cancel;
            Put(window, builtIn, 22, 215);
            Put(window, fromFile, 180, 215);
            Put(window, cancel, 377, 215);
            window.AcceptButton = builtIn;
            window.CancelButton = cancel;
            var result = window.ShowDialog(DialogOwner);
            if (snapshot != original || (result != DialogResult.OK && result != DialogResult.Yes)) return;
            stageVariant.SelectedIndex = variant.SelectedIndex;
            if (result == DialogResult.Yes) OpenStage();
            else PrepareBundledStage();
        }
    }

    private void PrepareBundledStage()
    {
        int rank = 15 - rivalList.SelectedIndex;
        string resource = "stage." + CareerStage.TemplateName(rank, StageVariant) + ".json";
        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        {
            if (stream == null) throw new System.IO.InvalidDataException(UiText.Get("Bu aşamanın şablonu bulunamadı."));
            using (var reader = new System.IO.StreamReader(stream)) Stage(reader.ReadToEnd(), rank, StageVariant);
        }
    }

    private void UpdateBlacklistControls()
    {
        if (blacklistPrepare == null) return;
        blacklistPrepare.Enabled = Editable && rivalList.SelectedIndex >= 0;
    }

    private void LayoutBlacklistFooter()
    {
        if (blacklistPrepare == null) return;
        // One row, as in Underground 2: the status sentence on the left, the save state
        // (only when it says more than the header badge) and the buttons on the right.
        bool show = activePage == 1;
        int width = studioFooter.ClientSize.Width, height = studioFooter.ClientSize.Height;
        const int inset = 24, gap = 7, tall = 36;
        int top = (height - tall) / 2;
        blacklistPrepare.Visible = show;
        restore.Visible = !show;
        int x = width - inset;
        apply.SetBounds(x - 219, top, 219, tall); x = apply.Left - gap;
        if (show) { blacklistPrepare.SetBounds(x - 177, top, 177, tall); x = blacklistPrepare.Left - gap; }
        reviewChanges.SetBounds(x - 182, top, 182, tall); x = reviewChanges.Left - gap;
        if (!show) { restore.SetBounds(x - restore.Width, top, restore.Width, tall); x = restore.Left - gap; }
        if (pendingShown)
        {
            int w = Math.Min(330, TextRenderer.MeasureText(pending.Text, pending.Font).Width + 6);
            pending.TextAlign = ContentAlignment.MiddleRight;
            pending.SetBounds(x - 14 - w, (height - 25) / 2, w, 25);
            x = pending.Left;
        }
        feedback.AutoSize = false;
        feedback.AutoEllipsis = true;
        feedback.TextAlign = ContentAlignment.MiddleLeft;
        feedback.SetBounds(inset, (height - 25) / 2, Math.Max(60, x - 14 - inset), 25);
    }

    // The footer repeats the save state only when the header badge does not already
    // show it: while changes wait, or when there is no readable save.
    private bool pendingShown = true;
}

internal sealed class RivalStop : Button
{
    private readonly int rank;
    private readonly string rival;
    private bool selected, done, current, previousDone;

    internal RivalStop(int rank, string rival)
    {
        this.rank = rank;
        this.rival = rival;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        Font = Ink.Face(8, false);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    internal void ShowState(bool selected, bool done, bool current, bool previousDone)
    {
        this.selected = selected;
        this.done = done;
        this.current = current;
        this.previousDone = previousDone;
        AccessibleName = "#" + rank + " " + rival + (done ? UiText.Get(" · Tamamlandı") : current ? UiText.Get(" · Kayıttaki rakip") : "");
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = Width / 2, y = 24;
        using (var past = new Pen(previousDone ? Ink.Good : Ink.Line, 3))
        using (var next = new Pen(done ? Ink.Good : Ink.Line, 3))
        {
            if (rank != 15) g.DrawLine(past, 0, y, x, y);
            if (rank != 1) g.DrawLine(next, x, y, Width, y);
        }
        using (var fill = new SolidBrush(done ? Ink.Good : Ink.Field))
        using (var edge = new Pen(current ? Ink.Accent : Ink.Faint, 2))
        {
            g.FillEllipse(fill, x - 11, y - 11, 22, 22);
            if (!done) g.DrawEllipse(edge, x - 11, y - 11, 22, 22);
        }
        if (done)
        {
            using (var tick = new Pen(Ink.Canvas, 2.2f))
                g.DrawLines(tick, new[] { new Point(x - 5, y), new Point(x - 1, y + 4), new Point(x + 6, y - 4) });
        }
        else if (current || selected)
        {
            using (var dot = new SolidBrush(selected ? Ink.Text : Ink.Accent)) g.FillEllipse(dot, x - 4, y - 4, 8, 8);
        }
        else
        {
            using (var latch = new Pen(Ink.Faint, 1.2f))
            using (var lockBody = new SolidBrush(Ink.Faint))
            {
                g.DrawArc(latch, x - 3, y - 6, 6, 7, 180, 180);
                g.FillRectangle(lockBody, x - 4, y - 1, 8, 6);
            }
        }
        if (selected || Focused)
            using (var ring = new Pen(Ink.Accent, selected ? 3 : 1.5f))
                g.DrawEllipse(ring, x - 16, y - 16, 32, 32);
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, "#" + rank, Font, new Rectangle(0, 43, Width, 15), Ink.Muted, flags);
        TextRenderer.DrawText(g, rival, Font, new Rectangle(1, 58, Width - 2, 17), selected ? Ink.Text : Ink.Muted, flags);
    }
}

internal sealed class BlacklistTile : Button
{
    private readonly string title, status, tag;
    private readonly string iconName;
    private readonly bool completed;
    private bool hover;
    private float lift;

    internal BlacklistTile(string title, string iconName, string status, bool completed, string tag = null)
    {
        this.title = title;
        this.status = status;
        this.completed = completed;
        this.tag = tag;
        this.iconName = iconName;
        Font = Ink.Face(8, true);
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 12, 0);
        AccessibleName = title + " " + status + UiText.Get(" · Ayrıntıları aç");
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs args) { base.OnMouseEnter(args); hover = true; Settle(); }
    protected override void OnMouseLeave(EventArgs args) { base.OnMouseLeave(args); hover = false; Settle(); }

    // Ease the hover state instead of snapping, so a pointer crossing the row of
    // tiles leaves a trail of fades rather than a strobe.
    private void Settle()
    {
        float from = lift, to = hover ? 1f : 0f;
        Motion.Finish(this);
        Motion.Run(this, 150, Motion.OutCubic, delegate(float t) {
            lift = from + (to - from) * t;
            if (!IsDisposed) Invalidate();
        });
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = EditorCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), 8))
        using (var fill = new SolidBrush(Ink.Mix(Ink.Field, Ink.Hover, lift)))
        using (var edge = new Pen(Focused ? Ink.Accent : Ink.Mix(Ink.Line, Ink.Accent, lift)))
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        // Big game icon, the name under it, and for events a status row under a hairline:
        // a filled green tick for "Tamamlandı", an empty ring for anything still open.
        bool hasStatus = status.Length > 0, hasTag = !string.IsNullOrEmpty(tag);
        int footer = hasStatus || hasTag ? 32 : 0;
        // Long names ("Kontrol noktası") step down a size rather than being cut off.
        var titleFont = Ink.Face(11, true);
        foreach (float points in new[] { 11f, 10f, 9f })
        {
            titleFont = Ink.Face(points, true);
            if (TextRenderer.MeasureText(args.Graphics, title, titleFont, Size.Empty, TextFormatFlags.NoPadding).Width <= Width - 12) break;
        }
        int iconSize = Math.Max(24, Math.Min(56, Height - footer - 44));
        int block = iconSize + 8 + titleFont.Height;
        int top = Math.Max(8, (Height - footer - block) / 2);
        if (!GameIcons.Draw(g, iconName, (Width - iconSize) / 2, top, iconSize))
        {
            using (var ring = new Pen(Ink.Text, 2.5f))
                g.DrawEllipse(ring, (Width - iconSize) / 2 + 4, top + 4, iconSize - 8, iconSize - 8);
            TextRenderer.DrawText(g, "?", Ink.Face(Math.Max(10, iconSize / 3), true), new Rectangle(0, top, Width, iconSize), Ink.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, title, titleFont, new Rectangle(3, top + iconSize + 6, Width - 6, titleFont.Height + 4), Ink.Text, flags);
        if (!hasStatus && !hasTag) return;
        using (var rule = new Pen(Ink.Line)) g.DrawLine(rule, 12, Height - footer, Width - 13, Height - footer);
        if (hasTag)
        {
            // Card category under the hairline; bonus cards get the accent.
            TextRenderer.DrawText(g, tag, Ink.Face(8, true), new Rectangle(4, Height - footer, Width - 8, footer),
                tag == "BONUS" ? Ink.AccentLit : Ink.Muted, flags);
            return;
        }
        var statusFont = Ink.Face(9, false);
        var size = TextRenderer.MeasureText(g, status, statusFont, Size.Empty, TextFormatFlags.NoPadding);
        // Narrow tiles keep only the mark; the full text is in the tooltip-like detail.
        bool compact = Width < 8 + 16 + 8 + size.Width + 8;
        int mark = 16, span = compact ? mark : mark + 8 + size.Width;
        int x = Math.Max(8, (Width - span) / 2), y = Height - footer / 2;
        if (completed)
        {
            using (var fill = new SolidBrush(Ink.Good)) g.FillEllipse(fill, x, y - mark / 2, mark, mark);
            using (var tick = new Pen(Ink.Canvas, 2f))
                g.DrawLines(tick, new[] { new Point(x + 4, y), new Point(x + 7, y + 3), new Point(x + 12, y - 3) });
        }
        else using (var ring = new Pen(Ink.Muted, 1.6f)) g.DrawEllipse(ring, x + 1, y - mark / 2 + 1, mark - 2, mark - 2);
        if (!compact) TextRenderer.DrawText(g, status, statusFont, new Point(x + mark + 8, y - size.Height / 2),
            completed ? Ink.Good : Ink.Muted, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
    }
}

// Section mark: the slanted blue slash used before every heading on this page.
internal sealed class SlashMark : Control
{
    internal SlashMark()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Parent == null ? Ink.Raised : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var fill = new SolidBrush(Ink.Accent))
            g.FillPolygon(fill, new[] { new Point(Width - 5, 0), new Point(Width, 0), new Point(5, Height), new Point(0, Height) });
    }
}
