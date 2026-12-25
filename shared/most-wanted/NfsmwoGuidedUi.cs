using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// Original WinForms presentation. Icon associations are documented in THIRD-PARTY-NOTICES.txt.
internal sealed partial class SaveWindow
{
    private readonly int[] rewardAdds = new int[19];
    private readonly Label[] rewardNumbers = new Label[19], rewardAfter = new Label[19];
    private readonly Button[] rewardPlus = new Button[19], rewardMinus = new Button[19];
    private readonly EditorCard[] rewardTiles = new EditorCard[19];
    private readonly Button[] categoryButtons = new Button[5];
    private readonly Label rewardSlots = new Label(), rewardTotal = new Label();
    private readonly Label rewardHelpTitle = new Label(), rewardHelpBody = new Label(), rewardHelpUse = new Label();
    private readonly Label rewardSelection = new Label();
    private readonly TextBox rewardSearch = new TextBox();
    private readonly CheckBox rewardChanged = new CheckBox();
    private readonly PictureBox rewardHelpIcon = new PictureBox();
    private readonly SlotMeter rewardMeter = new SlotMeter();
    private readonly ToolTip hints = new ToolTip { AutoPopDelay = 15000, InitialDelay = 350, ReshowDelay = 100 };
    private Button rewardPack, rewardReset;
    private Panel rewardRail;
    private int selectedReward = 1;
    private bool guidedReady;
    private static readonly string[] RewardIcons = {
        "perf_brakes", "perf_engine", "perf_nos", "perf_turbo", "perf_suspension", "perf_tires", "perf_transmission",
        "vis_body", "vis_hood", "vis_spoiler", "vis_rims", "vis_roof", "vis_gauge", "vis_vinyl", "vis_decal", "vis_spray",
        "pol_jail", "pol_impound_strike", "pol_impound_release"
    };
    private static readonly string[] RewardShort = {
        "Özel fren yükseltme hakkı", "Özel motor yükseltme hakkı", "Özel nitro yükseltme hakkı",
        "Uyumlu araç için güç yükseltmesi", "Özel süspansiyon yükseltmesi", "Özel lastik yükseltme hakkı",
        "Özel şanzıman yükseltmesi", "Özel gövde kiti hakkı", "Özel kaput hakkı", "Özel spoiler hakkı",
        "Özel jant hakkı", "Tavan hava girişi hakkı", "Özel gösterge hakkı", "Özel vinil hakkı",
        "Çıkartma ödül hakkı", "Boya ödül hakkı", "Yakalanınca ücretsiz çıkış", "Araç için bir ek haciz çizgisi", "Hacizli aracı geri alma hakkı"
    };

    private static int RewardId(int index) { return index < 17 ? index + 1 : index + 3; }
    private static int RewardCategory(int index) { return index < 7 ? 1 : index < 12 ? 2 : index < 16 ? 3 : 4; }
    private static Label Wrapped(string text, Color color, int size, int width, int height, bool bold = false)
    {
        var label = Label(text, color, size, bold);
        label.AutoSize = false;
        label.Size = new Size(width, height);
        return label;
    }
    private static PictureBox Art(string name, int size)
    {
        var image = new PictureBox { Size = new Size(size, size), SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.Transparent };
        image.Image = GameIcons.Slot(name, size);
        image.Disposed += (sender, args) => { if (image.Image != null) image.Image.Dispose(); };
        return image;
    }
    private static void ButtonIcon(Button button, string name)
    {
        button.Image = GameIcons.Sized(name, 22);
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        button.ImageAlign = ContentAlignment.MiddleLeft;
        button.Padding = new Padding(8, 0, 6, 0);
        button.Disposed += (sender, args) => { if (button.Image != null) button.Image.Dispose(); };
    }

    private void InitializeGuidedUi(Control nav, Control overview, Control footer)
    {
        // Money has one clear home, alongside the current balance on the profile page.
        var moneyPanel = new EditorCard { BackColor = Background, Width = 745, Height = 106, Corner = 7 };
        Put(overview, moneyPanel, 24, 330);
        Put(moneyPanel, Label("PARANI DEĞİŞTİR", Accent, 10, true), 14, 12);
        Put(moneyPanel, Label("Oyunda görmek istediğin toplam tutarı yaz.", Muted, 9), 14, 36);
        Put(moneyPanel, amount, 14, 66);
        for (int i = 0; i < presets.Length; i++) Put(moneyPanel, presets[i], 238 + i * 121, 63);
        moneyPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Action fitProfile = () => {
            if (redesignReady) return;
            for (int i = 0; i < profileStats.Length; i++)
            {
                int columns = i < 2 ? 2 : 3;
                int column = i < 2 ? i : (i - 2) % 3;
                int width = (overview.ClientSize.Width - 48 - (columns - 1) * 11) / columns;
                profileStats[i].Parent.Width = width;
                profileStats[i].Parent.Left = 24 + column * (width + 11);
            }
        };
        overview.Resize += (sender, args) => fitProfile();
        fitProfile();
        rivalPortrait.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        garageCards.Resize += (sender, args) => {
            int width = GarageCardWidth();
            garageCards.SuspendLayout();
            try
            {
                foreach (var card in garageCards.Controls.OfType<EditorCard>())
                    card.Width = width;
            }
            finally { garageCards.ResumeLayout(true); }
        };

        panels[2].Controls.Clear();
        rewardCardsPage.Controls.Clear();
        rewardCardsPage.Dock = DockStyle.Fill;
        rewardCardsPage.BackColor = Surface;
        panels[2].Controls.Add(rewardCardsPage);
        panels[2].AutoScroll = false;
        rewardCardsPage.Visible = true;

        Put(rewardCardsPage, Label(UiText.Get("Junkman atölyesi"), TextColor, 22, true), 8, 26);
        Put(rewardCardsPage, Label(UiText.Get("Ödül hakkı ekle. Oyundaki dükkânda aracına tak."), Muted, 10), 11, 68);

        string[] categories = { UiText.Get("Tümü"), UiText.Get("Performans"), UiText.Get("Gövde"), UiText.Get("Görünüm"), UiText.Get("Polis") };
        string[] icons = { "cat_bonus_markers", "cat_performance", "cat_parts", "cat_visual", "cat_police" };
        int x = Space.Edge;
        for (int i = 0; i < categories.Length; i++)
        {
            int index = i;
            var button = categoryButtons[i] = Button(categories[i], i == 1 ? 132 : i == 3 ? 117 : 95);
            button.Width = Math.Max(button.Width, TextRenderer.MeasureText(button.Text, button.Font).Width + 48);
            button.Height = 38;
            ButtonIcon(button, icons[i]);
            Put(rewardCardsPage, button, x, 102);
            x += button.Width + 6;
            button.Click += (sender, args) => { rewardFilter.SelectedIndex = index; };
        }

        rewardSearch.BackColor = Input;
        rewardSearch.ForeColor = TextColor;
        rewardSearch.BorderStyle = BorderStyle.FixedSingle;
        rewardSearch.AccessibleName = UiText.Get("Ödül adı ara");
        rewardSearch.Size = new Size(240, 28);
        Put(rewardCardsPage, rewardSearch, Space.Edge, 153);
        hints.SetToolTip(rewardSearch, "Örneğin motor, NOS veya haciz yaz. Aramayı temizleyince tüm sonuçlar geri gelir.");
        CueBanner(rewardSearch, UiText.Get("Ödül ara…"));
        rewardChanged.Text = UiText.Get("Eklediklerim");
        Format(rewardChanged, Muted, 9);
        Put(rewardCardsPage, rewardChanged, Space.Edge + 256, 157);
        rewardSearch.TextChanged += (sender, args) => RenderGuidedRewards();
        rewardChanged.CheckedChanged += (sender, args) => RenderGuidedRewards();

        rewardCards.Dock = DockStyle.None;
        rewardCards.Location = new Point(Space.Edge, 196);
        rewardCards.Size = new Size(480, 185);
        rewardCards.Margin = Padding.Empty;
        rewardCards.Padding = Padding.Empty;
        rewardCards.BackColor = Surface;
        rewardCards.AutoScroll = true;
        rewardCards.WrapContents = true;
        rewardCards.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        rewardCardsPage.Controls.Add(rewardCards);

        rewardRail = new EditorCard { BackColor = Background, Corner = 7, Width = 253, Height = 350, AutoScroll = true };
        Put(rewardCardsPage, rewardRail, 521, 102);
        rewardRail.Anchor = AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        rewardRail.AutoScrollMinSize = new Size(0, 378);
        Put(rewardRail, Label(UiText.Get("İLK KEZ Mİ KULLANIYORSUN?"), Accent, 9, true), 15, 15);
        Put(rewardRail, Wrapped("1   Parçalara + ile hak ekle.\n2   Yedekle ve kaydet'e bas.\n3   Oyun sekmesini yenile.", TextColor, 10, 218, 65), 15, 42);
        Put(rewardRail, Wrapped("Ana menüdeyken kaydet. Ardından dükkânın arka odasında (Backroom) hakkını kullan. 1 hak = 1 kullanım.", Muted, 9, 218, 54), 15, 109);

        Put(rewardRail, Label(UiText.Get("HIZLI BAŞLANGIÇ"), Accent, 9, true), 15, 177);
        rewardPack = Button(UiText.Get("7 performans türüne +1"), 220);
        ButtonIcon(rewardPack, "cat_performance");
        Put(rewardRail, rewardPack, 15, 201);
        hints.SetToolTip(rewardPack, UiText.Get("Fren, motor, NOS, turbo, süspansiyon, lastik ve şanzımana birer hak ekler. 7 boş yuva gerekir."));
        rewardPack.Click += (sender, args) => AddPerformancePack();
        Put(rewardRail, Wrapped(UiText.Get("7 parça türüne birer hak.\n7 boş envanter yuvası gerekir."), Muted, 9, 218, 38), 15, 241);

        Format(rewardSlots, TextColor, 10, true);
        Put(rewardRail, rewardSlots, 15, 286);
        rewardMeter.Size = new Size(220, 12);
        Put(rewardRail, rewardMeter, 15, 311);
        Format(rewardTotal, Accent, 9, true);
        Put(rewardRail, rewardTotal, 15, 333);
        rewardReset = Button(UiText.Get("Bu eklemeleri sıfırla"), 220);
        ButtonIcon(rewardReset, "reset");
        Put(rewardRail, rewardReset, 15, 363);
        rewardRail.AutoScrollMinSize = new Size(0, 410);
        rewardReset.Click += (sender, args) => {
            Array.Clear(rewardAdds, 0, rewardAdds.Length);
            RenderGuidedRewards(); UpdatePending();
            Message(UiText.Get("Junkman eklemeleri sıfırlandı. Mevcut ödül hakların korundu."));
        };
        hints.SetToolTip(rewardReset, UiText.Get("Bu ekranda henüz kaydetmediğin eklemeleri geri alır. Kayıttaki mevcut haklar aynı kalır."));

        rewardHelpIcon.Size = new Size(36, 36);
        rewardHelpIcon.SizeMode = PictureBoxSizeMode.CenterImage;
        Format(rewardHelpTitle, Accent, 12, true);
        rewardHelpTitle.AutoSize = false;
        rewardHelpTitle.Size = new Size(178, 42);
        Format(rewardHelpBody, TextColor, 10);
        rewardHelpBody.AutoSize = false;
        rewardHelpBody.Size = new Size(222, 89);
        Format(rewardHelpUse, Muted, 9);
        rewardHelpUse.AutoSize = false;
        rewardHelpUse.Size = new Size(222, 79);

        Format(rewardSelection, Accent, 9, true);
        rewardSelection.AutoSize = false;
        rewardSelection.Size = new Size(310, 24);
        rewardSelection.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        rewardSelection.TextAlign = ContentAlignment.MiddleRight;
        Put(rewardCardsPage, rewardSelection, 462, 34);

        rewardCardsPage.Resize += (sender, args) => LayoutRewards();
        rewardCards.Resize += (sender, args) => SizeRewardTiles();
        guidedReady = true;
        rewardFilter.SelectedIndex = 1;
        LayoutRewards();

        var review = Button(UiText.Get("Değişiklikleri gör"), 165);
        review.Height = 35;
        Put(footer, review, 190, 33);
        review.Click += (sender, args) => ShowChangeReview();
        hints.SetToolTip(apply, "Seçili kaydın yedeğini oluşturur ve tüm bekleyen ayarları birlikte kaydeder. Ardından NFSMWO sekmesini yenile.");

        var navGuide = Wrapped("01  Kaydını seç\n02  Ayarlarını hazırla\n03  Yedekle ve kaydet\n04  Oyun sekmesini yenile", Muted, 9, 143, 95);
        Put(nav, navGuide, 17, 464);
        var about = Button(UiText.Get("İkonlar & kaynak"), 143);
        about.Height = 29;
        Put(nav, about, 15, 574);
        about.Click += (sender, args) => DarkMessage.Show(this,
            "Arayüz ve rehber metinleri bu editör için hazırlandı.\n\nKayıt düzeni ve kariyer şablonları\nsprintstate/nfs-mw-save-editor\nhttps://github.com/sprintstate/nfs-mw-save-editor\n\nNeed for Speed: Most Wanted adı ve oyun görselleri Electronic Arts'a aittir. Referans proje GPL-3.0 lisanslıdır.\n\nBu sürümdeki Junkman kartları envantere kullanılabilir hak ekler. Parçayı doğrudan takmak için Performans bölümünü kullan.",
            "Pursuit Lab · Kaynaklar · v" + AppVersion, MessageBoxButtons.OK, MessageBoxIcon.Information);

        AddGuide(panels[1], "NE OLACAK?", "Rakibin yarışlarını aç seçeneği o kariyer aşamasına geçer. Doğrudan rakip yarışına hazırlan seçeneği karşılaşma şartları hazır bir aşama yükler. Rakibi seç → şablonu hazırla → yedekle ve kaydet.");
        AddGuide(panels[4], "ÖDÜL HAKKI MI, TAKILI PARÇA MI?", "Junkman bölümünde dükkânda kullanacağın hakları eklersin. Burada ise seçtiğin araca takılı parçaları düzenlersin. Aracını seç → Parçaları düzenle → ayarları hazırla → yedekle ve kaydet.");
        AddGuide(panels[3], "YEDEĞİNİ NASIL KULLANIRSIN?", "Şimdi yedek al ile mevcut kaydı sakla. Yedek geçmişi içinden geri döneceğin tarihi seç. Son yedeğe dön en yeni kopyayı yükler. Geri yükledikten sonra oyun sekmesini yenile.");
        hints.SetToolTip(garageCards, "Kariyer araçlarının Heat, bounty, kaçış, yakalanma ve haciz bilgileri doğrudan kartında düzenlenir.");
        FormClosed += (sender, args) => { hints.Dispose(); if (rewardHelpIcon.Image != null) rewardHelpIcon.Image.Dispose(); };
    }

    private static void AddGuide(Control parent, string title, string description, int top = 334)
    {
        var panel = new EditorCard { BackColor = Background, Width = 744, Height = 103, Corner = 7 };
        Put(parent, panel, 24, top);
        Put(panel, Label(title, Accent, 9, true), 14, 12);
        Put(panel, Wrapped(description, Muted, 10, 710, 63), 14, 35);
    }

    private void LayoutRewards()
    {
        if (!guidedReady) return;
        int width = rewardCardsPage.ClientSize.Width;
        int height = rewardCardsPage.ClientSize.Height;
        rewardRail.SetBounds(width - 253 - Space.Edge, 102, 253, Math.Max(180, height - 120));
        rewardCards.SetBounds(Space.Edge, 196, Math.Max(380, rewardRail.Left - 16 - Space.Edge), Math.Max(120, height - 216));
        rewardSelection.Left = width - 330;
        // Keep category tabs above the help rail at narrow widths; no control overlaps.
        rewardRail.Top = width < 900 ? 153 : 102;
        rewardRail.Height = Math.Max(180, height - rewardRail.Top - 18);
        SizeRewardTiles();
    }

    private void SizeRewardTiles()
    {
        int columns = Arrange.Columns(rewardCards.ClientSize.Width - 22, 300, 10);
        int width = Math.Max(190, (rewardCards.ClientSize.Width - 22) / columns - 10);
        // Room under the last row so the bottom tile is never cut by the scroll edge.
        rewardCards.Padding = new Padding(0, 0, 0, Space.Gap);
        foreach (var card in rewardTiles) if (card != null && !card.IsDisposed) card.Width = width;
    }

    private void RenderGuidedRewards()
    {
        if (!guidedReady) return;
        rewardCards.SuspendLayout();
        foreach (Control control in rewardCards.Controls.Cast<Control>().ToArray()) control.Dispose();
        Array.Clear(rewardNumbers, 0, 19); Array.Clear(rewardAfter, 0, 19);
        Array.Clear(rewardPlus, 0, 19); Array.Clear(rewardMinus, 0, 19); Array.Clear(rewardTiles, 0, 19);
        for (int i = 0; i < categoryButtons.Length; i++)
        {
            categoryButtons[i].BackColor = rewardFilter.SelectedIndex == i ? Ink.Accent : Input;
            categoryButtons[i].ForeColor = rewardFilter.SelectedIndex == i ? Ink.OnAccent : TextColor;
        }
        if (snapshot == null)
        {
            rewardCards.Controls.Add(Wrapped(UiText.Get("Önce üstten bir kayıt seç.\n\nBurada her parçanın mevcut hak sayısını göreceksin. Kaydın bulunamazsa Kayıt & Yedek bölümünden dosyanı açabilirsin."), Muted, 11, 400, 150));
        }
        else for (int i = 0; i < Markers.Length; i++)
        {
            int index = i;
            if (rewardFilter.SelectedIndex > 0 && RewardCategory(i) != rewardFilter.SelectedIndex) continue;
            if (rewardChanged.Checked && rewardAdds[i] == 0) continue;
            if (UiCulture.CompareInfo.IndexOf(UiText.Get(Markers[i]), rewardSearch.Text.Trim(), System.Globalization.CompareOptions.IgnoreCase) < 0) continue;
            int owned = SaveMoney.MarkerCount(snapshot, RewardId(i));
            var card = rewardTiles[i] = new EditorCard {
                BackColor = Background, Width = 230, Height = 184, Corner = 7, Margin = new Padding(0, 0, 10, 12),
                AccessibleName = UiText.Get(Markers[i]) + " ödül kartı"
            };
            rewardCards.Controls.Add(card);
            Put(card, Art(RewardIcons[i], 41), 14, 12);
            var title = Wrapped(UiText.Get(Markers[i]), TextColor, 12, 145, 49, true);
            title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Put(card, title, 65, 14);
            var desc = Wrapped(UiText.Get(RewardShort[i]), Muted, 9, 202, 38);
            desc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Put(card, desc, 14, 62);
            Put(card, Label(UiText.Get("ŞİMDİ   ") + owned + UiText.Get(" hak"), Muted, 9, true), 14, 98);
            var after = rewardAfter[i] = Label("", Accent, 9, true);
            Put(card, after, 14, 120);
            var minus = rewardMinus[i] = Button("−", 34);
            minus.Height = 31;
            minus.AccessibleName = UiText.Get(Markers[i]) + " eklemesini azalt";
            Put(card, minus, 14, 145);
            var number = rewardNumbers[i] = Wrapped("+0", TextColor, 12, 61, 30, true);
            number.TextAlign = ContentAlignment.MiddleCenter;
            Put(card, number, 48, 145);
            var plus = rewardPlus[i] = Button("+", 34);
            plus.Height = 31;
            plus.AccessibleName = UiText.Get(Markers[i]) + " bir hak ekle";
            Put(card, plus, 109, 145);
            var info = Button("?", 31);
            info.Height = 31;
            info.AccessibleName = UiText.Get(Markers[i]) + " ne işe yarar";
            info.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Put(card, info, 183, 145);
            hints.SetToolTip(plus, "Bir " + UiText.Get(Markers[i]).ToLower(UiCulture) + " hakkı eklemeyi hazırlar. Bir boş yuva kullanır.");
            hints.SetToolTip(minus, UiText.Get("Bu kartta hazırladığın eklemeyi bir azaltır."));
            hints.SetToolTip(info, UiText.Get("Bu ödül ne işe yarar ve oyunda nerede kullanılır?"));
            plus.Click += (sender, args) => ChangeReward(index, 1);
            minus.Click += (sender, args) => ChangeReward(index, -1);
            info.Click += (sender, args) => ShowRewardHelp(index, true);
            card.Click += (sender, args) => ShowRewardHelp(index, false);
            title.Click += (sender, args) => ShowRewardHelp(index, false);
        }
        if (snapshot != null && rewardCards.Controls.Count == 0)
            rewardCards.Controls.Add(Wrapped(rewardChanged.Checked ? UiText.Get("Henüz bu filtrede ekleme yok.\nEklediklerim işaretini kaldırıp bir parçada + düğmesine bas.") : UiText.Get("Bu adla bir ödül bulunamadı.\nAramayı temizlemeyi veya Tümü kategorisini seçmeyi dene."), Muted, 11, 400, 110));
        SizeRewardTiles();
        rewardCards.ResumeLayout();
        RefreshRewardState();
        ShowRewardHelp(selectedReward, false);
    }

    private void ChangeReward(int index, int delta)
    {
        if (!Editable || index < 0 || index >= rewardAdds.Length) return;
        if (delta != -1 && delta != 1) throw new ArgumentOutOfRangeException("delta");
        int free = SaveMoney.FreeMarkers(snapshot).Count() - rewardAdds.Sum();
        if (delta > 0 && free <= 0) { Message(UiText.Get("Envanter dolu. Hazırladığın eklemelerden birini − ile azaltabilirsin.")); return; }
        rewardAdds[index] = Math.Max(0, rewardAdds[index] + delta);
        selectedReward = index;
        if (rewardChanged.Checked && rewardAdds[index] == 0) RenderGuidedRewards();
        else RefreshRewardState();
        ShowRewardHelp(index, false);
        UpdatePending();
        Message(rewardAdds.Sum() == 0 ? UiText.Get("Junkman eklemesi yok. Kartlardaki + düğmesiyle başlayabilirsin.") : rewardAdds.Sum() + " ödül hakkı hazır. Kaydet düğmesiyle uygulanacak.");
    }

    private void AddPerformancePack()
    {
        if (!Editable) return;
        if (SaveMoney.FreeMarkers(snapshot).Count() - rewardAdds.Sum() < 7)
        { Message(UiText.Get("Bu paket için 7 boş yuva gerekiyor. İstediğin parçaları tek tek ekleyebilirsin.")); return; }
        for (int i = 0; i < 7; i++) rewardAdds[i]++;
        RenderGuidedRewards(); UpdatePending();
        Message(UiText.Get("7 performans türüne birer hak hazırlandı. Kaydet düğmesiyle uygulanacak."));
    }

    private void RefreshRewardState()
    {
        if (!guidedReady) return;
        int available = snapshot == null ? 0 : SaveMoney.FreeMarkers(snapshot).Count();
        int added = rewardAdds.Sum();
        int free = available - added;
        rewardSlots.Text = snapshot == null ? UiText.Get("ENVANTER · Kayıt seç") : UiText.Get("BOŞ YUVA   ") + free + " / 63";
        rewardTotal.Text = added == 0 ? UiText.Get("Henüz ekleme hazırlamadın.") : "+" + added + UiText.Get(" hak kaydedilmeyi bekliyor.");
        rewardSelection.Text = added == 0 ? "" : "+" + added + UiText.Get(" HAK HAZIR");
        rewardMeter.Used = snapshot == null ? 0 : 63 - available;
        rewardMeter.Added = added;
        rewardMeter.Invalidate();
        rewardPack.Enabled = Editable && free >= 7;
        rewardReset.Enabled = added > 0;
        for (int i = 0; i < 19; i++)
        {
            if (rewardNumbers[i] == null) continue;
            rewardNumbers[i].Text = "+" + rewardAdds[i];
            int owned = snapshot == null ? 0 : SaveMoney.MarkerCount(snapshot, RewardId(i));
            rewardAfter[i].Text = UiText.Get("KAYDEDİNCE   ") + (owned + rewardAdds[i]) + UiText.Get(" hak");
            rewardPlus[i].Enabled = Editable && free > 0;
            rewardMinus[i].Enabled = Editable && rewardAdds[i] > 0;
            rewardTiles[i].Stroke = rewardAdds[i] > 0 ? Ink.Accent : Ink.Line;
            rewardTiles[i].Invalidate();
        }
    }

    private string RewardDescription(int index)
    {
        if (index < 7) return UiText.Get(Markers[index]) + " için özel Junkman yükseltme hakkı ekler. Her hak, bu parçayı bir araca takmak için kullanılır.";
        if (index < 14) return UiText.Get(Markers[index]) + " için özel ödül hakkı ekler. Oyunda aracını kişiselleştirirken bu hakkı kullanabilirsin.";
        if (index < 16) return UiText.Get(Markers[index]) + " ödülünü envantere ekler. Bu iki türün oyunda görünmesi web sürümünün desteğine bağlıdır.";
        if (index == 16) return "Bir sonraki yakalanmanda ücretsiz çıkış için kullanılacak ödül hakkını ekler.";
        if (index == 17) return "Bir aracın izin verilen haciz çizgisi sayısını 1 artırmak için hak ekler. Oyunda bir araç için üst sınır 5 çizgidir.";
        return "Hacze alınan bir aracı geri çıkarmak için kullanabileceğin ödül hakkını ekler.";
    }

    private string RewardUsage(int index)
    {
        if (index < 7) return "Kaydet → oyun sekmesini yenile → dükkânın arka odasına gir → parçayı seç. Takılı parçayı doğrudan düzenlemek için Performans bölümüne geç.";
        if (index < 14) return "Kaydet → oyun sekmesini yenile → dükkânın arka oda (Backroom) bölümünde ilgili ödülü kullan.";
        if (index < 16) return "Kaydet ve sayfayı yenile. Oyunun ilgili kişiselleştirme menüsünü kontrol et; bu türler için web sürümünde kullanım doğrulanmadı.";
        return "Kaydet ve oyun sekmesini yenile. Hak, oyundaki ilgili polis / haciz işleminde kullanılmak üzere envanterine eklenir.";
    }

    private void ShowRewardHelp(int index, bool dialog)
    {
        if (!guidedReady) return;
        selectedReward = index;
        rewardHelpTitle.Text = UiText.Get(Markers[index]);
        rewardHelpBody.Text = RewardDescription(index);
        rewardHelpUse.Text = RewardUsage(index);
        if (rewardHelpIcon.Image != null) rewardHelpIcon.Image.Dispose();
        rewardHelpIcon.Image = GameIcons.Slot(RewardIcons[index], 36);
        if (!dialog) return;
        using (var help = new Form { Icon = Icon, ShowIcon = true, Text = UiText.Get(Markers[index]) + UiText.Get(" · Nasıl kullanılır?"), ClientSize = new Size(535, 350),
            BackColor = Background, ForeColor = TextColor, Font = Font, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false })
        {
            Put(help, Art(RewardIcons[index], 56), 24, 22);
            Put(help, Label(UiText.Get(Markers[index]), Accent, 20, true), 100, 32);
            Put(help, Wrapped(RewardDescription(index), TextColor, 12, 481, 92), 24, 100);
            Put(help, Wrapped(RewardUsage(index), Muted, 11, 481, 92), 24, 196);
            var close = Button(UiText.Get("Anladım"), 150); close.DialogResult = DialogResult.OK;
            Put(help, close, 355, 299); help.AcceptButton = close; help.CancelButton = close;
            help.ShowDialog(DialogOwner);
        }
    }

    // One line per prepared change. Shared by the review dialog and the overview card.
    private System.Collections.Generic.List<string> PendingChangeLines()
    {
        var lines = new System.Collections.Generic.List<string>();
        if (snapshot != null)
        {
            if ((uint)amount.Value != currentBalance) lines.Add(UiText.Get("Para   ") + currentBalance.ToString("N0", UiCulture) + " → " + amount.Value.ToString("N0", UiCulture) + " $");
            for (int i = 0; i < 19; i++) if (rewardAdds[i] > 0)
            {
                int owned = SaveMoney.MarkerCount(snapshot, RewardId(i));
                lines.Add(UiText.Get(Markers[i]) + "   " + owned + " → " + (owned + rewardAdds[i]) + UiText.Get(" hak  (+") + rewardAdds[i] + ")");
            }
            if (heat.SelectedIndex > 0) lines.Add(garageTarget.Text + "   " + heat.Text);
            if (strikes.Checked) lines.Add(garageTarget.Text + UiText.Get("   Haciz çizgilerini sıfırla"));
            if (changeBounty.Checked) lines.Add(garageTarget.Text + UiText.Get("   Aranma puanı ") + bounty.Value.ToString("N0", UiCulture));
            if (pendingStage != null)
            {
                var after = BlacklistProgress.Read(pendingStage.Apply(snapshot));
                string target = "#" + pendingStage.Rank + " " + Rivals[pendingStage.Rank];
                lines.Add("Blacklist aşaması  ·  #" + snapshot[0x4038] + " → " + target +
                    "  /  " + (pendingStage.Variant == "boss_ready" ? UiText.Get("Rakip yarışına hazır") : UiText.Get("Yarışları aç")));
                if (after.Races != null && after.Goals != null)
                    lines.Add("Hazırlanan aşama  ·  " + after.Races.Count(item => item.Rank == after.Current && item.Done && !item.Boss)
                        + " galibiyet  /  " + after.Goals.Count(item => item.Rank == after.Current && item.Done) + " polis görevi");
            }
            if (pendingTransfer != null)
                lines.Add(pendingTransfer.Name + "   ·   " + UiText.Get(pendingTransfer.ToCareer ? "Kariyere taşı" : "Arabalarıma taşı"));
            foreach (string race in pendingRaces.Values) lines.Add(UiText.Get("Yarış tamamlandı") + "   ·   " + race);
            foreach (var car in ownedCars.Where(item => pendingVisualParts.ContainsKey(item.Row)))
            {
                var visual = pendingVisualParts[car.Row];
                lines.Add(car.Name + "   ·   " + string.Join(", ", visual.ChangedParts.Select(UiText.Get)));
            }
            if (pendingTuning != null) lines.Add(UiText.Get("Performans ayarı   ") + ownedCars.First(car => car.Row == pendingTuning.Row).Name);
            foreach (var build in pendingBuilds)
                lines.Add(UiText.Get("Araç ekle  ·  ") + build.Name + "  →  " + (build.Career ? UiText.Get("Kariyer") : UiText.Get("Arabalarım")));
            AddCarEditLines(lines);
            AddProfileChangeLines(lines);
        }
        return lines;
    }

    private void ShowChangeReview()
    {
        var lines = PendingChangeLines();
        using (var review = new Form { Icon = Icon, ShowIcon = true, Text = UiText.Get("Kaydetmeden önce · Değişiklik özeti"), ClientSize = new Size(620, 475),
            BackColor = Background, ForeColor = TextColor, Font = Font, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false })
        {
            Put(review, Label(UiText.Get("HAZIRLADIĞIN DEĞİŞİKLİKLER"), Accent, 17, true), 22, 20);
            Put(review, Wrapped(Selected == null ? UiText.Get("Önce bir kayıt seç.") : UiText.Get("Seçili profil  ") + Selected.Name, Muted, 10, 570, 28), 24, 58);
            var list = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = Surface, ForeColor = TextColor, BorderStyle = BorderStyle.None, Size = new Size(572, 245),
                Text = lines.Count == 0 ? UiText.Get("Henüz bir değişiklik hazırlamadın.") : string.Join(Environment.NewLine + Environment.NewLine, lines.ToArray()) };
            Put(review, list, 24, 99);
            Put(review, Wrapped(UiText.Get("Kaydet düğmesi önce yedek oluşturur, sonra bu ayarları dosyaya yazar. İşlem bitince oyun sekmesini yenile."), Muted, 10, 570, 55), 24, 363);
            var close = Button(UiText.Get("Düzenlemeye dön"), 200); close.DialogResult = DialogResult.OK;
            Put(review, close, 396, 421); review.AcceptButton = close; review.CancelButton = close;
            review.Shown += (sender, args) => { list.SelectionStart = 0; list.SelectionLength = 0; close.Focus(); };
            review.ShowDialog(DialogOwner);
        }
    }
}

internal sealed class StreetBrand : Control
{
    internal StreetBrand() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var title = Ink.Display(26);
        var sub = Ink.Face(8, true);
        using (var gold = new SolidBrush(Ink.Accent))
        using (var white = new SolidBrush(Ink.Text))
        {
            var state = e.Graphics.Save();
            e.Graphics.TranslateTransform(10, 10); e.Graphics.RotateTransform(-5);
            e.Graphics.DrawString("MOST", title, white, 0, 0);
            e.Graphics.DrawString("WANTED", title, gold, 0, 31);
            e.Graphics.Restore(state);
            e.Graphics.FillPolygon(gold, new[] { new Point(14, 82), new Point(150, 76), new Point(136, 81), new Point(20, 87) });
            e.Graphics.DrawString("N F S M W O", sub, white, 15, 88);
        }
    }
}

internal sealed class SlotMeter : Control
{
    internal int Used, Added;
    internal SlotMeter() { DoubleBuffered = true; AccessibleName = UiText.Get("Junkman envanter doluluğu"); }
    protected override void OnPaint(PaintEventArgs e)
    {
        using (var gray = new SolidBrush(Ink.Sunken))
        using (var full = new SolidBrush(Ink.Faint))
        using (var added = new SolidBrush(Ink.Warn))
        {
            e.Graphics.FillRectangle(gray, ClientRectangle);
            e.Graphics.FillRectangle(full, 0, 0, Width * Used / 63f, Height);
            e.Graphics.FillRectangle(added, Width * Used / 63f, 0, Width * Added / 63f, Height);
        }
    }
}
