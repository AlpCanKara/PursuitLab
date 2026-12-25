using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class SaveWindow : Form
{
    // Every colour resolves through Ink (PursuitTheme.cs). These aliases keep the
    // existing call sites readable; "Background" now means a raised card, which sits
    // one step lighter than the page it rests on.
    private static readonly Color Background = Ink.Raised;
    private static readonly Color Surface = Ink.Surface;
    private static readonly Color Input = Ink.Field;
    private static readonly Color TextColor = Ink.Text;
    private static readonly Color Muted = Ink.Muted;
    private static Color Accent { get { return Ink.AccentLit; } }   // follows a live accent change
    private static readonly Color Green = Ink.Good;
    private static CultureInfo UiCulture { get { return UiText.Culture; } }
    // Single source for the version shown in the title bar, nav footer and about box.
    // Keep in step with the output name in Build-v50.ps1.
    internal const string AppVersion = "1.0.0";
    // Older backups beyond this count are pruned after each new backup is written.
    private static int BackupRetention { get { return PursuitSettings.BackupKeep; } }   // set in Ayarlar
    private static readonly string[] Rivals = {
        "", "Razor", "Bull", "Ronnie", "JV", "Webster", "Ming", "Kaze",
        "Jewels", "Earl", "Baron", "Big Lou", "Izzy", "Vic", "Taz", "Sonny"
    };
    private static readonly string[] BossBuilds = {
        "BMW_M3_GTR", "Mercedes_SLR_McLaren", "Aston_Martin_DB9", "Dodge_Viper_SRT10",
        "Corvette_C6", "Lamborghini_Gallardo", "Mercedes_CLK_500", "Ford_Mustang_GT",
        "Mitsubishi_Lancer_EVO_VIII", "Porsche_Cayman_S", "Mitsubishi_Eclipse", "Mazda_RX_8",
        "Toyota_Supra", "Lexus_IS300", "VW_Golf_GTI"
    };
    private static readonly string[] Markers = {
        "Fren", "Motor", "NOS", "Turbo", "Süspansiyon", "Lastik", "Şanzıman",
        "Gövde kiti", "Kaput", "Spoiler", "Jant", "Tavan hava girişi",
        "Gösterge", "Vinil", "Çıkartma", "Boya", "Hapisten çıkma", "Ek haciz hakkı", "Aracı hacizden çıkarma"
    };

    private readonly ComboBox profiles = new ComboBox();
    private readonly Label profileDetails = new Label();
    private readonly Label fileDetails = new Label();
    private readonly Label garageMetric = new Label();
    private readonly Label rankMetric = new Label();
    private readonly Label moneyMetric = new Label();
    private readonly Label heatMetric = new Label();
    private readonly Label feedback = new Label();
    private readonly Label pending = new Label();
    private readonly Label garageSummary = new Label();
    private readonly Label garagePreview = new Label();
    private readonly Label garageDetails = new Label();
    private readonly Label careerSummary = new Label();
    private readonly Label junkmanSummary = new Label();
    private readonly ComboBox heat = new ComboBox();
    private readonly ComboBox garageTarget = new ComboBox();
    private readonly ComboBox marker = new ComboBox();
    private readonly NumericUpDown markerQuantity = new NumericUpDown();
    private readonly Label ownedMarker = new Label();
    private readonly CheckBox changeBounty = new CheckBox();
    private readonly NumericUpDown bounty = new NumericUpDown();
    private readonly ComboBox rivalList = new ComboBox();
    private readonly Label rivalDetail = new Label();
    private readonly ComboBox stageVariant = new ComboBox();
    private readonly Button prepareStage;
    private readonly Button openStage;
    private readonly Label live = new Label();
    private readonly Timer watcher = new Timer { Interval = 1500 };
    private readonly CheckBox strikes = new CheckBox();
    private readonly NumericUpDown amount = new NumericUpDown();
    private readonly NumericUpDown junkman = new NumericUpDown();
    private readonly Button refresh;
    private readonly Button apply;
    private readonly Button restore;
    private readonly Button export;
    private readonly Button showFile;
    private readonly Button import;
    private readonly Panel[] panels = new Panel[6];
    private readonly Button[] tabs = new Button[6];
    private readonly Button[] rivalChips = new Button[15];
    private readonly RivalPortrait rivalPortrait = new RivalPortrait();
    private readonly Label[] profileStats = new Label[8];
    private readonly Panel garageCardsPage = new Panel();
    private readonly FlowLayoutPanel garageCards = new EditorFlowPanel();
    private readonly ComboBox garageFilter = new ComboBox();
    private readonly TextBox garageSearch = new TextBox();
    private readonly Panel rewardCardsPage = new Panel();
    private readonly FlowLayoutPanel rewardCards = new EditorFlowPanel();
    private readonly ComboBox rewardFilter = new ComboBox();
    private readonly ComboBox tuningCar = new ComboBox();
    private readonly ComboBox buildCar = new ComboBox();
    private readonly ComboBox buildDestination = new ComboBox();
    private readonly Label tuningSummary = new Label();
    private readonly Button tune, downloadBuild, openBuild, exportBuild;
    private readonly Button[] presets = new Button[4];
    private byte[] snapshot;
    private uint currentBalance;
    private bool busy;
    private bool loading;
    private DateTime lastWrite;
    private int[] garageSlots = new int[0];
    private int? activeSlot;
    private CareerStage pendingStage;
    private GarageData.Tuning pendingTuning;
    private GarageData.Transfer pendingTransfer;
    private readonly Dictionary<uint, string> pendingRaces = new Dictionary<uint, string>();
    private readonly Dictionary<int, GarageData.VisualParts> pendingVisualParts =
        new Dictionary<int, GarageData.VisualParts>();
    private readonly System.Collections.Generic.List<GarageData.Build> pendingBuilds =
        new System.Collections.Generic.List<GarageData.Build>();
    private bool fetchingBuild;
    private bool savedToDisk;
    private readonly bool reopened;
    private GarageData.Owned[] ownedCars = new GarageData.Owned[0];

    public SaveWindow(SaveSource source = SaveSource.Browser, bool reopened = false, SaveSourceSession session = null, Form host = null)
    {
        hostedWindow=host;
        if(hostedWindow!=null){TopLevel=false;FormBorderStyle=FormBorderStyle.None;}
        saveSource = source;
        sourceSession = session ?? new SaveSourceSession();
        this.reopened = reopened;
        if (WindowsMode) windowsSaveFolder = WindowsSaveProfiles.DefaultFolder;
        Text = "Pursuit Lab · Most Wanted Save Studio · v" + AppVersion;
        Font = new Font("Segoe UI", 10);
        BackColor = Background;
        ForeColor = TextColor;
        ClientSize = new Size(1026, 711);
        MinimumSize = new Size(1080, 750);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;

        var nav = new EditorCard {
            Width = 174, Height = 675, BackColor = Ink.Raised,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
        };
        Put(this, nav, 18, 18);
        Put(nav, new StreetBrand { Size = new Size(166, 100) }, 5, 5);
        Put(nav, Label(UiText.Get("KARİYER ATÖLYESİ"), Muted, 8, true), 17, 112);
        var navFoot = Label("V" + AppVersion + "  /  WEB EDITION", Muted, 8, true);
        navFoot.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        Put(nav, navFoot, 17, 639);

        var profilePanel = new EditorCard {
            BackColor = Ink.Raised, GradientEnd = Ink.Field,
            Lane = Ink.Alpha(Ink.Accent, 0.12f), Width = 794, Height = 112,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        Put(this, profilePanel, 214, 18);
        Put(profilePanel, Label("MOST WANTED WEB  /  TEK OYUNCULU", Accent, 8, true), 18, 12);
        Put(profilePanel, Label("Kaydını seç. Kariyerini düzenle.", TextColor, 15, true), 15, 28);
        Format(live, Green, 9, true);
        live.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Put(profilePanel, live, 568, 15);
        StyleCombo(profiles, 580);
        profiles.AccessibleName = "Aktif profil";
        profiles.FormattingEnabled = true;
        profiles.Format += (sender, args) => {
            var record = (SaveRecord)args.ListItem;
            args.Value = WindowsMode ? record.Name + UiText.Get("   ·   Yerel kayıt") :
                record.Name + "   ·   " + UiText.Get(record.Mode) + "   ·   " + UiText.Get(record.Browser);
        };
        profiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Put(profilePanel, profiles, 18, 59);
        refresh = Button(UiText.Get("Profilleri yenile"), 154);
        refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Put(profilePanel, refresh, 620, 55);
        Format(profileDetails, TextColor, 9, true);
        Put(profilePanel, profileDetails, 18, 92);
        Format(fileDetails, Muted, 9);
        Put(profilePanel, fileDetails, 18, 122);
        fileDetails.Visible = false;
        foreach (var label in profilePanel.Controls.OfType<Label>()) label.BackColor = Color.Transparent;

        var metrics = new TableLayoutPanel {
            Width = 794, Height = 66, ColumnCount = 4, RowCount = 1,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        for (int i = 0; i < 4; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Put(this, metrics, 214, 140);
        Metric(metrics, garageMetric, "GARAJ", 0);
        Metric(metrics, rankMetric, "BLACKLIST", 1);
        Metric(metrics, moneyMetric, "KARİYER PARASI", 2);
        Metric(metrics, heatMetric, "AKTİF ARAÇ HEAT", 3);

        string[] names = { UiText.Get("Garaj & Polis"), "Blacklist", "Junkman", "Kayıt & Yedek", UiText.Get("Performans"), "Profil & Para" };
        string[] navIcons = { "garage", "career", "junkman", "save", "tuning", "profile" };
        int[] navigationOrder = { 5, 1, 0, 4, 2, 3 };
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            var tab = tabs[i] = Button(names[i], 148);
            tab.Height = 42;
            tab.TextAlign = ContentAlignment.MiddleLeft;
            tab.Image = GameIcons.Sized("nav_" + navIcons[i], 20);
            tab.ImageAlign = ContentAlignment.MiddleLeft;
            tab.TextImageRelation = TextImageRelation.ImageBeforeText;
            tab.Padding = new Padding(8, 0, 0, 0);
            tab.Click += (sender, args) => SelectTab(index);
            Put(nav, tab, 13, 140 + Array.IndexOf(navigationOrder, i) * 50);
            var page = panels[i] = new EditorCard {
                BackColor = Surface, Width = 794, Height = 389, AutoScroll = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Put(this, page, 214, 216);
        }

        var garage = panels[0];
        Section(garage, "Garaj ve polis takibi", "Bir kariyer aracı seç veya Heat ve haciz ayarlarını tüm garaja uygula.");
        StyleCombo(garageTarget, 310);
        garageTarget.FormattingEnabled = true;
        garageTarget.Format += (sender, args) => {
            if (args.ListItem is int)
            {
                int slot = (int)args.ListItem;
                var vehicle = ownedCars.FirstOrDefault(car => car.Slot == slot);
                args.Value = (vehicle == null ? UiText.Get("Kariyer aracı") : vehicle.Name) + UiText.Get(" · Yuva ") + (slot + 1) +
                    (slot == activeSlot ? UiText.Get(" (aktif)") : "");
            }
        };
        Put(garage, garageTarget, 24, 82);
        StyleCombo(heat, 310);
        heat.AccessibleName = "Polis tehdit seviyesi";
        Put(garage, heat, 24, 127);
        Format(strikes, TextColor, 10);
        strikes.Text = "Haciz çizgilerini sıfırla";
        Put(garage, strikes, 24, 172);
        Put(garage, Label("Bu işlem mevcut çizgileri temizler.", Muted, 9), 43, 194);
        Format(changeBounty, TextColor, 10);
        changeBounty.Text = "Aracın aranma puanını düzenle";
        Put(garage, changeBounty, 380, 82);
        StyleNumber(bounty, 200, uint.MaxValue);
        bounty.AccessibleName = "Aracın aranma puanı";
        Put(garage, bounty, 380, 116);
        Format(garageDetails, Muted, 9);
        Put(garage, garageDetails, 380, 154);
        Format(garageSummary, TextColor, 9, true);
        Put(garage, garageSummary, 24, 219);
        Format(garagePreview, Accent, 9);
        Put(garage, garagePreview, 24, 239);
        var showCards = Button("Araç kartları", 128);
        Put(garage, showCards, 641, 17);
        showCards.Click += (sender, args) => ShowCards(garageCardsPage, true);
        garageCardsPage.Dock = DockStyle.Fill;
        garageCardsPage.BackColor = Surface;
        garage.Controls.Add(garageCardsPage);
        garageCardsPage.BringToFront();
        Section(garageCardsPage, UiText.Get("Garaj"), UiText.Get("Araçları modele veya kayıt bölümüne göre bul."));
        var showGarageEditor = Button(UiText.Get("Heat ve haciz ayarları"), 174);
        Put(garageCardsPage, showGarageEditor, 596, 17);
        showGarageEditor.Click += (sender, args) => ShowCards(garageCardsPage, false);
        StyleCombo(garageFilter, 170);
        garageFilter.Items.AddRange(new object[] { UiText.Get("Tüm araçlar"), UiText.Get("Kariyer"), UiText.Get("Arabalarım") });
        garageFilter.SelectedIndex = 0;
        Put(garageCardsPage, garageFilter, Space.Edge, 100);
        garageSearch.Size = new Size(340, 27);
        garageSearch.BackColor = Input;
        garageSearch.ForeColor = TextColor;
        garageSearch.AccessibleName = "Araç modeli ara";
        Put(garageCardsPage, garageSearch, Space.Edge + 183, 101);
        CueBanner(garageSearch, UiText.Get("Model ara…"));
        garageCards.AutoScroll = true;
        garageCards.Location = new Point(Space.Edge, 141);
        garageCards.Size = new Size(748, 207);
        garageCards.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        garageCardsPage.Controls.Add(garageCards);
        // The card list runs down to 20 px above the page bottom. A bottom anchor would keep
        // whatever gap the page had while it was built, which differs inside the launcher.
        garageCardsPage.Resize += (sender, args) => {
            int height = garageCardsPage.ClientSize.Height - garageCards.Top - 20;
            if (height > 100) garageCards.Height = height;
            int wide = garageCardsPage.ClientSize.Width - garageCards.Left - Space.Edge;
            if (wide > 200) garageCards.Width = wide;
        };
        garageFilter.SelectedIndexChanged += (sender, args) => RenderGarageCards();
        garageSearch.TextChanged += (sender, args) => RenderGarageCards();
        ShowCards(garageCardsPage, true);

        var career = panels[1];
        Section(career, "Blacklist yarışlarını aç", "Rakibi seç ve açılacak kariyer aşamasını hazırla.");
        Format(careerSummary, Accent, 16, true);
        Put(career, careerSummary, 24, 78);
        StyleCombo(rivalList, 370);
        for (int i = 15; i >= 1; i--) rivalList.Items.Add("#" + i + "  " + Rivals[i]);
        rivalList.SelectedIndex = 0;
        Put(career, rivalList, 24, 114);
        StyleCombo(stageVariant, 370);
        stageVariant.Items.AddRange(new object[] { UiText.Get("Rakibin yarışlarını aç"), UiText.Get("Doğrudan rakip yarışına hazırlan") });
        stageVariant.SelectedIndex = 0;
        Put(career, stageVariant, 24, 150);
        Format(rivalDetail, Muted, 10);
        rivalDetail.AutoSize = false;
        rivalDetail.Size = new Size(373, 23);
        rivalDetail.AutoEllipsis = true;
        Put(career, rivalDetail, 24, 184);
        prepareStage = Button(UiText.Get("Seçili aşamayı hazırla"), 187);
        openStage = Button(UiText.Get("Şablon dosyası seç…"), 173);
        Put(career, prepareStage, 24, 215);
        Put(career, openStage, 221, 215);
        rivalPortrait.Size = new Size(345, 230);
        Put(career, rivalPortrait, 425, 21);
        Put(career, Label("BLACKLIST SIRASI", Muted, 8, true), 24, 266);
        for (int index = 0; index < rivalChips.Length; index++)
        {
            int selected = index;
            var chip = rivalChips[index] = Button((15 - index).ToString(), 43);
            chip.Height = 30;
            chip.AccessibleName = "Blacklist " + (15 - index) + " " + Rivals[15 - index];
            chip.Click += (sender, args) => rivalList.SelectedIndex = selected;
            Put(career, chip, 24 + index * 49, 289);
        }
        rivalList.SelectedIndexChanged += (sender, args) => ResetStage();
        stageVariant.SelectedIndexChanged += (sender, args) => ResetStage();

        var economy = panels[2];
        Section(economy, "Kariyer parası ve Junkman", "Para miktarını yaz veya hazır bir tutar seç.");
        StyleNumber(amount, 210, uint.MaxValue);
        amount.AccessibleName = "Kariyer parası";
        Put(economy, amount, 24, 84);
        uint[] values = { 500000, 1000000, 50000000, 999999999 };
        string[] captions = { UiText.Get("500 BİN"), UiText.Get("1 MİLYON"), UiText.Get("50 MİLYON"), UiText.Get("999 MİLYON") };
        for (int i = 0; i < values.Length; i++)
        {
            uint value = values[i];
            var preset = presets[i] = Button(captions[i], 112);
            preset.Height = 30;
            preset.Click += (sender, args) => amount.Value = value;
            Put(economy, preset, 248 + i * 120, 81);
        }
        Put(economy, Label("7 performans türüne toplu ekle", TextColor, 10, true), 24, 127);
        StyleNumber(junkman, 100, 9);
        junkman.AccessibleName = "Her Junkman türüne eklenecek hak";
        Put(economy, junkman, 24, 152);
        Put(economy, Label("Ödül türünü tek tek seç", TextColor, 10, true), 365, 127);
        StyleCombo(marker, 233);
        marker.Items.AddRange(Markers.Select(UiText.Get).Cast<object>().ToArray());
        marker.SelectedIndex = 0;
        Put(economy, marker, 365, 151);
        StyleNumber(markerQuantity, 85, SaveMoney.JunkmanCapacity);
        markerQuantity.AccessibleName = "Seçilen türden eklenecek hak";
        Put(economy, markerQuantity, 613, 152);
        Format(ownedMarker, Muted, 9);
        Put(economy, ownedMarker, 365, 191);
        Format(junkmanSummary, Muted, 9);
        Put(economy, junkmanSummary, 24, 221);
        var showRewards = Button("Ödül kartları", 145);
        Put(economy, showRewards, 624, 17);
        showRewards.Click += (sender, args) => ShowCards(rewardCardsPage, true);
        rewardCardsPage.Dock = DockStyle.Fill;
        rewardCardsPage.BackColor = Surface;
        economy.Controls.Add(rewardCardsPage);
        rewardCardsPage.BringToFront();
        Section(rewardCardsPage, "Junkman ödül kartları", "Mevcut hakları gör ve eklemek istediğin ödülü seç.");
        var backToRewards = Button("Para ve adet ayarları", 174);
        Put(rewardCardsPage, backToRewards, 596, 17);
        backToRewards.Click += (sender, args) => ShowCards(rewardCardsPage, false);
        StyleCombo(rewardFilter, 203);
        rewardFilter.Items.AddRange(new object[] { "Tüm ödüller", UiText.Get("Performans"), "Gövde parçaları", UiText.Get("Görsel"), "Polis ödülleri" });
        rewardFilter.SelectedIndex = 0;
        Put(rewardCardsPage, rewardFilter, 24, 77);
        rewardCards.AutoScroll = true;
        rewardCards.Location = new Point(24, 117);
        rewardCards.Size = new Size(748, 208);
        rewardCards.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        rewardCardsPage.Controls.Add(rewardCards);
        rewardFilter.SelectedIndexChanged += (sender, args) => RenderRewardCards();
        ShowCards(rewardCardsPage, false);

        var files = panels[3];
        Section(files, "Kayıt ve yedek araçları", "Kopya çıkar, aynı profile ait kayıt yükle veya fiziksel dosyayı aç.");
        export = Button(UiText.Get("Kopyayı dışa aktar…"), 221);
        import = Button(UiText.Get("Aynı profile içe aktar…"), 221);
        showFile = Button(UiText.Get("Diskte göster"), 221);
        var open = Button(UiText.Get("Kayıt dosyası aç…"), 221);
        var chooseProfile = Button(SourceFolderAction, 221);
        var history = Button(UiText.Get("Yedek geçmişi…"), 221);
        var recover = Button(UiText.Get("Harici yedekten kurtar…"), 221);
        var backupNow = Button(UiText.Get("Şimdi yedek al"), 221);
        Put(files, export, 24, 85);
        Put(files, import, 260, 85);
        Put(files, showFile, 496, 85);
        Put(files, open, 24, 139);
        Put(files, chooseProfile, 260, 139);
        Put(files, history, 496, 139);
        Put(files, recover, 24, 193);
        Put(files, backupNow, 260, 193);

        var builds = panels[4];
        Section(builds, "Performans ve hazır araç yapıları", "Mevcut bir aracı düzenle veya garaja doğrulanmış bir araç şablonu ekle.");
        StyleCombo(tuningCar, 390);
        tuningCar.FormattingEnabled = true;
        tuningCar.Format += (sender, args) => {
            var car = args.ListItem as GarageData.Owned;
            if (car != null) args.Value = car.Name + (car.Slot == 255 ? UiText.Get("   ·   Arabalarım") :
                UiText.Get("   ·   Kariyer yuvası ") + (car.Slot + 1));
        };
        Put(builds, tuningCar, 24, 79);
        tune = Button(UiText.Get("Parçaları düzenle…"), 174);
        Put(builds, tune, 426, 76);
        Format(tuningSummary, Muted, 9);
        Put(builds, tuningSummary, 24, 113);
        Put(builds, Label("BLACKLIST ARAÇLARI", Accent, 9, true), 24, 150);
        StyleCombo(buildCar, 362);
        for (int i = 0; i < BossBuilds.Length; i++)
            buildCar.Items.Add("#" + (i + 1) + " " + Rivals[i + 1] + " · " + BossBuilds[i].Replace('_', ' '));
        buildCar.SelectedIndex = 0;
        Put(builds, buildCar, 24, 174);
        StyleCombo(buildDestination, 135);
        buildDestination.Items.AddRange(new object[] { UiText.Get("Kariyer"), UiText.Get("Arabalarım") });
        buildDestination.SelectedIndex = 0;
        Put(builds, buildDestination, 398, 174);
        downloadBuild = Button("İndir ve hazırla", 157);
        Put(builds, downloadBuild, 544, 170);
        openBuild = Button("Araç JSON dosyası seç…", 205);
        Put(builds, openBuild, 24, 215);
        exportBuild = Button("Seçili aracı dışa aktar…", 215);
        Put(builds, exportBuild, 241, 215);

        var overview = panels[5];
        Section(overview, "Profil özeti", "Kayıttaki kariyer, polis takibi ve garaj bilgileri.");
        string[] captionsProfile = { "OYUN PROFİLİ", "KARİYER PARASI", UiText.Get("TOPLAM ARANMA"), UiText.Get("KAÇIŞ"), UiText.Get("YAKALANMA"), UiText.Get("KARİYER ARAÇLARI"), "PINK SLIP", UiText.Get("ARABALARIM") };
        for (int i = 0; i < captionsProfile.Length; i++)
        {
            int columns = i < 2 ? 2 : 3;
            int column = i < 2 ? i : (i - 2) % columns;
            int row = i < 2 ? 0 : 1 + (i - 2) / columns;
            int cardWidth = i < 2 ? 364 : 239;
            var card = new EditorCard { BackColor = Background, Width = cardWidth, Height = 73, Corner = 9 };
            Put(overview, card, 24 + column * (cardWidth + 11), 77 + row * 81);
            Put(card, Label(captionsProfile[i], Muted, 8, true), 13, 10);
            var stat = profileStats[i] = Label("—", TextColor, 14, true);
            Put(card, stat, 11, 31);
        }

        var footer = new EditorCard {
            BackColor = Ink.Raised, Width = 794, Height = 76,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        Put(this, footer, 214, 617);
        Format(feedback, Muted, 10);
        feedback.AutoSize = false;
        feedback.AutoEllipsis = true;
        feedback.Size = new Size(536, 22);
        feedback.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Put(footer, feedback, 16, 8);
        Format(pending, Ink.Warn, 9, true);
        pending.AutoSize = false;
        pending.Size = new Size(225, 24);
        pending.TextAlign = ContentAlignment.MiddleRight;
        pending.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Put(footer, pending, 553, 6);
        apply = Button(UiText.Get("Yedekle ve kaydet"), 310);
        apply.Height = 35;
        apply.BackColor = Ink.Accent;
        apply.ForeColor = Ink.OnAccent;
        apply.FlatAppearance.MouseOverBackColor = Ink.AccentLit;
        apply.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Put(footer, apply, 468, 33);
        restore = Button(UiText.Get("Son yedeğe dön"), 162);
        restore.Height = 35;
        Put(footer, restore, 16, 33);

        profiles.SelectedIndexChanged+=(sender,args)=>ChangeProfileSelection();
        refresh.Click+=async (sender,args)=>{if(AllowHostExit())await Scan(null);};
        chooseProfile.Click += async (sender, args) => {
            using (var picker = new FolderBrowserDialog {
                Description = WindowsMode ? UiText.Get("Most Wanted kayıtlarının bulunduğu klasörü seç.") : UiText.Get("Tarayıcı profilinin klasörünü seç."),
                SelectedPath = WindowsMode && Directory.Exists(windowsSaveFolder) ? windowsSaveFolder : "",
                ShowNewFolderButton = false
            })
                if(picker.ShowDialog(DialogOwner)==DialogResult.OK&&AllowHostExit())await Scan(picker.SelectedPath);
        };
        open.Click += (sender, args) => Run(OpenFile);
        showFile.Click += (sender, args) => Run(() => Process.Start("explorer.exe", "/select,\"" + Selected.FilePath + "\""));
        export.Click += (sender, args) => Run(Export);
        import.Click += (sender, args) => Run(Import);
        apply.Click += (sender, args) => Run(Apply);
        restore.Click += (sender, args) => Run(Restore);
        history.Click += (sender, args) => Run(ShowBackups);
        recover.Click += (sender, args) => Run(RecoverFromFile);
        backupNow.Click += (sender, args) => Run(BackupNow);
        openStage.Click += (sender, args) => Run(OpenStage);
        tune.Click += (sender, args) => Run(OpenTuning);
        openBuild.Click += (sender, args) => Run(OpenBuild);
        exportBuild.Click += (sender, args) => Run(ExportBuild);
        downloadBuild.Click += async (sender, args) => await DownloadBuild();
        tuningCar.SelectedIndexChanged += (sender, args) => { if (!loading) DescribeTuning(); };
        prepareStage.Click += (sender, args) => Run(PrepareStage);
        garageTarget.SelectedIndexChanged += (sender, args) => {
            if (loading) return;
            changeBounty.Checked = false;
            DescribeGarage();
            UpdateButtons();
        };
        changeBounty.CheckedChanged += (sender, args) => UpdateButtons();
        marker.SelectedIndexChanged += (sender, args) => DescribeMarkers();
        junkman.ValueChanged += (sender, args) => { DescribeMarkers(); UpdatePending(); };
        amount.ValueChanged += (sender, args) => UpdatePending();
        heat.SelectedIndexChanged += (sender, args) => { UpdatePending(); DescribeGaragePreview(); };
        strikes.CheckedChanged += (sender, args) => { UpdatePending(); DescribeGaragePreview(); };
        markerQuantity.ValueChanged += (sender, args) => UpdatePending();
        bounty.ValueChanged += (sender, args) => UpdatePending();
        watcher.Tick += (sender, args) => WatchProfile();
        Shown += async (sender, args) => {
            await Scan(sourceSession.Folder);
            if (IsDisposed) return;
            WarmTabControls();
            hostedStartupFinished=true;
            if(hostedFile!=null){OpenHostedFile(hostedFile);hostedFile=null;}
            if(Visible)watcher.Start();
        };
        FormClosed += (sender, args) => {
            watcher.Dispose();
            foreach (var tab in tabs) if (tab.Image != null) tab.Image.Dispose();
        };
        InitializeGuidedUi(nav, overview, footer);
        InitializeStudio(nav, profilePanel, metrics, footer);
        SelectTab(5);
        UpdateButtons();
        // Screen.FromControl creates the window handle, which places the window for the
        // smaller design-time size. Centre again once the final size is known.
        if(hostedWindow!=null)return;
        var screen = Screen.FromControl(this).WorkingArea;
        ClientSize = new Size(Math.Min(1480, screen.Width - 64), Math.Min(900, screen.Height - 76));
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Top + (screen.Height - Height) / 2);
    }

    private SaveRecord Selected { get { return profiles.SelectedItem as SaveRecord; } }
    private int MarkerType { get { return marker.SelectedIndex < 17 ? marker.SelectedIndex + 1 : marker.SelectedIndex + 3; } }
    private int? Slot
    {
        get { return garageTarget.SelectedItem is int ? (int?)garageTarget.SelectedItem : null; }
    }

    private static Button Button(string title, int width)
    {
        var button = new EditorButton { Text = title, Width = width, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = Input, ForeColor = TextColor, UseMnemonic = false };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Ink.Hover;
        return button;
    }

    private static Label Label(string title, Color color, int size, bool bold = false)
    {
        var label = new Label { Text = title };
        Format(label, color, size, bold);
        return label;
    }

    private static void Format(Control control, Color color, int size, bool bold = false)
    {
        control.ForeColor = color;
        // Readability floor: running text is never below 9 pt. Small capitals in bold
        // (BOUNTY, HEAT, KAÇIŞ…) stay at 8 pt; they are tags, not sentences.
        if (!bold && size < 9) size = 9;
        control.Font = Ink.Face(size, bold);
        control.AutoSize = true;
    }

    private static void Put(Control parent, Control child, int x, int y)
    {
        child.Location = new Point(x, y);
        parent.Controls.Add(child);
    }

    private static void Metric(TableLayoutPanel parent, Label value, string title, int column)
    {
        var card = new EditorCard {
            BackColor = Surface, Dock = DockStyle.Fill, Corner = 10,
            Margin = new Padding(0, 0, column == 3 ? 0 : 8, 0)
        };
        parent.Controls.Add(card, column, 0);
        Put(card, Label(title, Muted, 8, true), 13, 12);
        Format(value, TextColor, 14, true);
        value.Text = "—";
        Put(card, value, 11, 32);
    }

    private static void Section(Control parent, string title, string description)
    {
        // Same heading style as the other pages: white title, muted line under it.
        // Same size as the other pages' titles (26 pt), muted line under it.
        // Measured against the Overview title: same left edge and the same height on screen.
        Put(parent, Label(title, TextColor, 22, true), 8, 26);
        Put(parent, Label(description, Muted, 10), 11, 68);
    }

    private static void StyleCombo(ComboBox combo, int width)
    {
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.FlatStyle = FlatStyle.Flat;
        combo.BackColor = Input;
        combo.ForeColor = TextColor;
        combo.Width = width;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = 23;
        combo.DrawItem += (sender, args) => {
            bool selected = (args.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selected ? Ink.AccentDim : Input))
                args.Graphics.FillRectangle(fill, args.Bounds);
            if (args.Index < 0) return;
            var area = Rectangle.Inflate(args.Bounds, -5, 0);
            TextRenderer.DrawText(args.Graphics, combo.GetItemText(combo.Items[args.Index]), combo.Font, area, TextColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    private static void StyleNumber(NumericUpDown number, int width, decimal maximum)
    {
        number.BackColor = Input;
        number.ForeColor = TextColor;
        number.BorderStyle = BorderStyle.FixedSingle;
        number.Font = Ink.Face(10, false);
        number.Width = width;
        number.Maximum = maximum;
        number.ThousandsSeparator = true;
    }

    private int previousTab = -1;
    private PageWheelScroll wheelScroll;

    private void SelectTab(int active)
    {
        MotionTrace.Mark("select " + active);
        if (wheelScroll != null) wheelScroll.Cancel();
        var target = panels[active];
        bool changingPage = previousTab >= 0 && previousTab != active;
        Bitmap ready = changingPage && redesignReady && StudioMotion.Enabled && Visible ? FreshPageShot(active) : null;
        bool animate = ready != null;
        if (animate) animate = pageReveal.CaptureOutgoing(target);
        else pageReveal.Stop();
        if (changingPage) MarkPageShotStale(previousTab);

        activePage = active;
        for (int i = 0; i < tabs.Length; i++)
        {
            bool on = i == active;
            panels[i].Visible = on;
            Color want = on ? Ink.AccentDim : Ink.Raised;
            // First pass paints straight; later switches cross-fade the fill.
            if (previousTab < 0 || tabs[i].BackColor == want) tabs[i].BackColor = want;
            else Motion.Tint(tabs[i], tabs[i], tabs[i].BackColor, want, 190);
            tabs[i].ForeColor = on ? Ink.Text : Ink.Muted;
            tabs[i].FlatAppearance.MouseOverBackColor = on ? Ink.AccentDim : Ink.Hover;
        }
        // Title follows the open section.
        Text = "Pursuit Lab · v" + AppVersion + " · " + SourceCaption + " · " + tabs[active].Text;
        PositionTabUnderline(previousTab >= 0);
        LayoutBlacklistFooter();
        previousTab = active;
        // Start every page at its top with focus on the tab, so a page never opens
        // scrolled down to whatever input it would otherwise focus.
        ActiveControl = tabs[active];
        target.AutoScrollPosition = Point.Empty;
        if (animate) pageReveal.Play(target, page => page == panels[activePage], ready);
    }

    private void WarmTabControls()
    {
        foreach (var page in panels) CreateTabHandles(page);
    }

    private static void CreateTabHandles(Control control)
    {
        // Request the handle even when the parent tab is hidden. CreateControl skips
        // hidden controls, which would leave the work for the user's first click.
        if (control.Handle == IntPtr.Zero) return;
        foreach (Control child in control.Controls)
            if (Arrange.IsShown(child)) CreateTabHandles(child);
    }

    private async Task Scan(string profilePath)
    {
        if (busy) return;
        var previous = Selected ?? sourceSession.Selection;
        sourceSession.Selection = null;
        if (WindowsMode && profilePath != null) windowsSaveFolder = profilePath;
        string folder = WindowsMode ? windowsSaveFolder : profilePath;
        sourceSession.Folder = folder;
        busy = true;
        UpdateButtons();
        Message(WindowsMode ? UiText.Get("Windows kayıtları aranıyor…") : UiText.Get("Tarayıcı kayıtları aranıyor…"));
        try
        {
            var result = await Task.Run(() => WindowsMode ? WindowsSaveProfiles.Scan(folder) : SaveScan.Run(folder));
            if (IsDisposed) return;
            var records = result.Records.OrderByDescending(item => item.Modified).ToList();
            if (previous != null && previous.Mode == "Dosya" && File.Exists(previous.FilePath) &&
                !records.Any(item => string.Equals(item.FilePath, previous.FilePath, StringComparison.OrdinalIgnoreCase)))
                records.Insert(0, previous);
            profiles.Items.Clear();
            profiles.Items.AddRange(records.Cast<object>().ToArray());
            int index = records.FindIndex(item => previous != null && (string.Equals(item.FilePath, previous.FilePath, StringComparison.OrdinalIgnoreCase) ||
                (item.BackupIdentity != null && item.BackupIdentity == previous.BackupIdentity)));
            // Review-only: "--save NAME" opens a given save first (no effect without the argument).
            if (index < 0 && StartSave != null) index = records.FindIndex(item => item.Name == StartSave);
            if (records.Count > 0) profiles.SelectedIndex = Math.Max(index, 0);
            LoadSelection();
            if (records.Count == 0 && WindowsMode)
                Message(result.Unreadable == 0 ? UiText.Get("Windows kaydı bulunamadı. Kayıt aç ile dosyayı seçebilirsin.") :
                    UiText.Get("Bazı kayıt dosyaları okunamadı. Kayıt aç ile dosyayı seçebilirsin."));
            else if (result.Unreadable != 0 && records.Count == 0)
                Message(UiText.Get("Bazı tarayıcı dizinleri okunamadı. Kayıt dosyasını elle açabilirsin."));
        }
        catch (Exception error) { if (!IsDisposed) Fail(error.Message); }
        finally { busy = false; if (!IsDisposed) UpdateButtons(); }
    }

    private SaveRecord loadedRecord;
    private bool selectingProfile;

    private void ChangeProfileSelection()
    {
        if(busy||selectingProfile||ReferenceEquals(Selected,loadedRecord))return;
        var requested=Selected;
        selectingProfile=true;
        try
        {
            if(loadedRecord!=null&&profiles.Items.Contains(loadedRecord))
            {
                profiles.SelectedItem=loadedRecord;
                if(!AllowHostExit())return;
                profiles.SelectedIndex=requested==null?-1:profiles.Items.IndexOf(requested);
            }
            LoadSelection();
        }
        finally{selectingProfile=false;}
    }

    private void LoadSelection()
    {
        var save=loadedRecord=Selected;
        loading = true;
        snapshot = null;
        integrity = null;
        savedToDisk = false;
        foreach (var stat in profileStats) stat.Text = "—";
        pendingStage = null;
        pendingRaces.Clear();
        pendingTuning = null;
        pendingTransfer = null;
        pendingVisualParts.Clear();
        pendingBuilds.Clear();
        carEdits.Clear();
        Array.Clear(rewardAdds, 0, rewardAdds.Length);
        ownedCars = new GarageData.Owned[0];
        tuningCar.Items.Clear();
        garageSlots = new int[0];
        activeSlot = null;
        garageMetric.Text = rankMetric.Text = moneyMetric.Text = heatMetric.Text = "—";
        garageSummary.Text = garageDetails.Text = garagePreview.Text = careerSummary.Text = junkmanSummary.Text = "";
        heat.Items.Clear();
        heat.Items.Add("Heat · Mevcut seviyeyi koru");
        heat.SelectedIndex = 0;
        garageTarget.Items.Clear();
        garageTarget.Items.Add("Tüm kariyer araçları");
        garageTarget.SelectedIndex = 0;
        strikes.Checked = false;
        changeBounty.Checked = false;
        bounty.Value = 0;
        markerQuantity.Value = 0;
        junkman.Value = 0;
        amount.Value = 0;
        LoadProfileFields(null);
        lastWrite = save == null ? DateTime.MinValue : File.GetLastWriteTimeUtc(save.FilePath);
        live.Text = save == null ? "" : PursuitSettings.AutoRefresh ? UiText.Get("●  PROFİL TAKİBİ AÇIK") : UiText.Get("●  PROFİL TAKİBİ KAPALI");
        profileDetails.Text = save == null ? UiText.Get("Kayıt seçilmedi") :
            "Profil  " + save.Name + "   ·   " + UiText.Get(save.Browser) + "   ·   " + UiText.Get(save.Mode) +
            (string.IsNullOrEmpty(save.Account) ? "" : "   ·   Hesap " + save.Account);
        fileDetails.Text = save == null ? "" :
            UiText.Get("Dosya  ") + Path.GetFileName(save.FilePath) + "   ·   Son kayıt " +
            lastWrite.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", UiCulture);
        if (save == null) Message(UiText.Get("Kayıt bulunamadı. Kayıt dosyaları sekmesinden bir dosya açabilirsin."));
        else
        {
            try
            {
                byte[] data = LevelData.ReadShared(save.FilePath);
                try { integrity = SaveMoney.InspectIntegrity(data); } catch (InvalidDataException) { integrity = null; }
                fileDetails.Text += "   ·   " + data.Length.ToString("N0", UiCulture) + UiText.Get(" bayt");
                currentBalance = SaveMoney.Read(data);
                LoadProfileFields(data);
                amount.Value = currentBalance;
                moneyMetric.Text = currentBalance.ToString("N0", UiCulture) + " $";
                int rank = data[0x4038], cap = SaveMoney.MaxHeat(rank);
                bool knownRank = rank > 0 && rank < Rivals.Length;
                rankMetric.Text = knownRank ? "#" + rank + "  " + Rivals[rank] : "—";
                careerSummary.Text = knownRank ? rankMetric.Text + "   ·   Heat sınırı x" + cap : "Rakip bilgisi okunamadı";
                heat.Items.Add("Heat · Başlangıç düzeyine sıfırla");
                for (int i = 1; i <= cap; i++) heat.Items.Add("Heat x" + i + (i == 1 ? " · En düşük seviye" : i == cap ? " · Kariyer sınırı" : ""));
                garageSlots = SaveMoney.GarageSlots(data).ToArray();
                ownedCars = GarageData.OwnedCars(data);
                UpdateProfileStats(save, data);
                tuningCar.Items.AddRange(ownedCars.Cast<object>().ToArray());
                if (ownedCars.Length > 0)
                {
                    int active = Array.FindIndex(ownedCars, car => car.Number == data[0x4034] && car.Slot != 255);
                    tuningCar.SelectedIndex = Math.Max(0, active);
                }
                activeSlot = SaveMoney.ActiveGarageSlot(data, garageSlots);
                foreach (int offset in garageSlots) garageTarget.Items.Add((int)data[offset]);
                garageMetric.Text = garageSlots.Length + " / " + SaveMoney.GarageCapacity + "  ·  " +
                    (SaveMoney.GarageCapacity - garageSlots.Length) + " boş";
                if (activeSlot.HasValue)
                {
                    int active = garageSlots.Single(at => data[at] == activeSlot.Value);
                    heatMetric.Text = HeatText(data, active) + "  ·  Yuva " + (activeSlot.Value + 1);
                }
                int free = SaveMoney.FreeMarkers(data).Count();
                junkman.Maximum = Math.Min(9, free / 7);
                snapshot = data;
                if (knownRank) rivalList.SelectedIndex = 15 - rank;
                Message(WindowsMode ? UiText.Get("Windows kaydı hazır. Kaydetmeden önce oyunu kapat.") :
                    save.Mode == "Çevrimiçi" ? UiText.Get("Çevrimiçi kayıt seçildi. Dışa aktarabilirsin.") :
                    UiText.Get("Profil hazır. Uygulamadan önce oyunda ana menüye dön."));
                if (save.Mode != "Çevrimiçi")
                {
                    try { if (LatestBackup() == null) StoreBackup(data, ".bak"); }
                    catch (IOException error) { Fail(UiText.Get("İlk yedek yazılamadı. ") + error.Message); }
                    catch (UnauthorizedAccessException error) { Fail(UiText.Get("İlk yedek yazılamadı. ") + error.Message); }
                }
            }
            catch (Exception error) { Fail(error.Message); }
        }
        loading = false;
        DescribeGarage();
        RenderGarageCards();
        DescribeMarkers();
        RenderRewardCards();
        DescribeRival();
        DescribeTuning();
        UpdateButtons();
    }

    private void WatchProfile()
    {
        if (busy || Selected == null || !PursuitSettings.AutoRefresh) return;
        Run(() => {
            if (File.GetLastWriteTimeUtc(Selected.FilePath) == lastWrite) return;
            if (PendingCount() > 0)
            {
                live.Text = UiText.Get("●  DOSYA DEĞİŞTİ");
                Message(UiText.Get("Oyun yeni kayıt yazdı. Bekleyen ayarları korudum. Uygulamak için önce Yenile'ye bas."));
                return;
            }
            LoadSelection();
            if (snapshot != null) Message(UiText.Get("Oyun kaydı güncellendi. Profil bilgileri yenilendi."), true);
        });
    }

    private void DescribeGarage()
    {
        if (snapshot == null) return;
        if (!Slot.HasValue)
        {
            int withStrikes = garageSlots.Count(at => snapshot[at + 3] != 0 && snapshot[at + 4] == 0);
            garageDetails.Text = garageSlots.Length + " kariyer aracı" + Environment.NewLine +
                withStrikes + " araçta silinebilir haciz çizgisi var.";
            garageSummary.Text = "Hedef  ·  Tüm kariyer garajı";
            bounty.Value = 0;
            LoadCountFields();
            DescribeGaragePreview();
            return;
        }
        int offset = garageSlots.Single(at => snapshot[at] == Slot.Value);
        uint score = BitConverter.ToUInt32(snapshot, offset + 0x10);
        garageSummary.Text = "Hedef  ·  Yuva " + (Slot.Value + 1) + (Slot == activeSlot ? "  /  Aktif araç" : "");
        garageDetails.Text = "Mevcut Heat " + HeatText(snapshot, offset) + UiText.Get("   ·   Haciz ") +
            snapshot[offset + 3] + " / " + snapshot[offset + 2] + Environment.NewLine +
            "Aranma puanı " + score.ToString("N0", UiCulture) +
            (snapshot[offset + 4] == 0 ? "" : "   ·   Araç hacizde");
        bounty.Value = score;
        LoadCountFields();
        DescribeGaragePreview();
    }

    private void RenderGarageCards()
    {
        garageCards.SuspendLayout();
        try
        {
            foreach (Control control in garageCards.Controls.Cast<Control>().ToArray()) control.Dispose();
            var matching = ownedCars.Where(car =>
                (garageFilter.SelectedIndex != 1 || car.Slot != 255) &&
                (garageFilter.SelectedIndex != 2 || car.Slot == 255) &&
                car.Name.IndexOf(garageSearch.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0);
            foreach (var car in matching)
            {
                var card = new EditorCard {
                    BackColor = Background, Width = GarageCardWidth(), Height = 130, Corner = 10,
                    Margin = new Padding(0, 0, 10, 10)
                };
                bool career = car.Slot != 255;
                AddGarageCardHeading(card, car, career);
                // Career cars carry their police record right on the card; My Cars only
                // have parts, so they keep the short card.
                bool police = career && snapshot != null && garageSlots.Any(at => snapshot[at] == car.Slot);
                int buttons = 88, collapsed = 130;
                if (police)
                {
                    card.Height = BuildPursuitCard(card, car, garageSlots.First(at => snapshot[at] == car.Slot));
                    buttons = card.Height - 42; collapsed = card.Height;
                }
                else Put(card, Label(car.Parts < 0 ? UiText.Get("Parça kaydı doğrulanamadı.") : UiText.Get("Performans kaydı bağlı."), Muted, 9), 12, 57);
                var performance = Button(UiText.Get("Performans"), 105);
                performance.Height = 29;
                performance.Click += (sender, args) => {
                    tuningCar.SelectedItem = car;
                    SelectTab(4);
                };
                Put(card, performance, 12, buttons);
                AddGarageDiagnostics(card, car, 126, buttons, collapsed);
                garageCards.Controls.Add(card);
            }
            if (garageCards.Controls.Count == 0)
                garageCards.Controls.Add(Label(UiText.Get("Bu filtreyle gösterilecek araç bulunamadı."), Muted, 10));
        }
        finally { garageCards.ResumeLayout(true); }
        RefreshPoliceShortcuts();
    }

    private static void ShowCards(Control page, bool cardsVisible)
    {
        foreach (Control child in page.Parent.Controls)
            child.Visible = child == page ? cardsVisible : !cardsVisible;
    }

    private static string HeatText(byte[] bytes, int offset)
    {
        float raw = BitConverter.ToSingle(bytes, offset + 0x0C);
        if (float.IsNaN(raw) || float.IsInfinity(raw)) return "—";
        return "x" + Math.Max(1, Math.Min(5, raw)).ToString("0.0", UiCulture);
    }

    private void DescribeGaragePreview()
    {
        if (loading || snapshot == null) return;
        string heatChange = heat.SelectedIndex < 1 ? "" :
            (heat.SelectedIndex == 1 ? "Heat → başlangıç" : "Heat → x" + (heat.SelectedIndex - 1));
        int eligible = strikes.Checked ? garageSlots.Count(at => (!Slot.HasValue || snapshot[at] == Slot.Value) &&
            snapshot[at + 3] != 0 && snapshot[at + 4] == 0) : 0;
        string strikeChange = !strikes.Checked ? "" : "Haciz → " + eligible + " araçta çizgi temizliği";
        string preview = string.Join("   ·   ", new[] { heatChange, strikeChange }.Where(value => value.Length > 0));
        garagePreview.Text = preview.Length == 0 ? "Heat ve haciz için bekleyen ayar yok." : "Uygulanacak  ·  " + preview;
    }

    private void DescribeMarkers()
    {
        if (loading || snapshot == null) { ownedMarker.Text = junkmanSummary.Text = ""; return; }
        int free = SaveMoney.FreeMarkers(snapshot).Count();
        int available = free - (int)junkman.Value * 7;
        markerQuantity.Maximum = Math.Max(0, available);
        ownedMarker.Text = "Mevcut " + SaveMoney.MarkerCount(snapshot, MarkerType) + "   ·   Eklenebilir " + available;
        junkmanSummary.Text = "Boş yuva " + free + " / " + SaveMoney.JunkmanCapacity + "   ·   Toplu adet 7 türün her birine eklenir.";
    }

    private void RenderRewardCards()
    {
        RenderGuidedRewards();
    }

    private void DescribeRival()
    {
        for (int index = 0; index < rivalChips.Length; index++)
        {
            bool selected = index == rivalList.SelectedIndex;
            bool current = snapshot != null && 15 - index == snapshot[0x4038];
            rivalChips[index].BackColor = selected ? Accent : Input;
            rivalChips[index].ForeColor = selected ? Background : current ? Green : TextColor;
            rivalChips[index].FlatAppearance.MouseOverBackColor = selected ? Ink.AccentLit : Ink.Hover;
        }
        if (rivalList.SelectedIndex < 0) { rivalDetail.Text = ""; return; }
        int rank = 15 - rivalList.SelectedIndex;
        rivalPortrait.SelectRival(rank, Rivals[rank], BossBuilds[rank - 1].Replace('_', ' ').Replace("RX 8", "RX-8"));
        RefreshCareerStudio();
        if (snapshot == null) { rivalDetail.Text = ""; return; }
        rivalDetail.Text = (rank == snapshot[0x4038] ? "Mevcut rakip" : "Blacklist listesi") +
            "   ·   Bu aşamada Heat sınırı x" + SaveMoney.MaxHeat(rank);
    }

    private void UpdateProfileStats(SaveRecord save, byte[] data)
    {
        const int history = 0xE865;
        long total = garageSlots.Sum(at => (long)BitConverter.ToUInt32(data, at + 0x10)) + BitConverter.ToUInt32(data, history);
        int escapes = garageSlots.Sum(at => (int)BitConverter.ToUInt16(data, at + 0x14)) + BitConverter.ToUInt16(data, history + 4);
        int busts = garageSlots.Sum(at => (int)BitConverter.ToUInt16(data, at + 0x16)) + BitConverter.ToUInt16(data, history + 6);
        profileStats[0].Text = save.Name;
        Count(profileStats[1], currentBalance, " $");
        Count(profileStats[2], total, "");
        Count(profileStats[3], escapes, "");
        Count(profileStats[4], busts, "");
        profileStats[5].Text = garageSlots.Length.ToString() + " / " + SaveMoney.GarageCapacity;
        Count(profileStats[6], ownedCars.Count(car => BitConverter.ToUInt16(data, car.Row + 12) == 66), "");
        Count(profileStats[7], ownedCars.Count(car => car.Slot == 255), "");
    }

    // Figures roll up to their value rather than snapping, so loading a save reads as
    // something arriving. The profile watcher re-runs this on a timer, so a value that
    // has not moved is left alone instead of replaying the count.
    private static void Count(Label target, long value, string suffix)
    {
        Motion.CountTo(target, value, number => number.ToString("N0", UiCulture) + suffix);
    }

    private string StageVariant { get { return stageVariant.SelectedIndex == 1 ? "boss_ready" : "chapter_start"; } }

    private void ResetStage()
    {
        DescribeRival();
        UpdatePending();
    }

    private void OpenStage()
    {
        if (!Editable) return;
        string path = ChooseFile("Seçilen Blacklist aşamasının JSON şablonunu aç");
        if (path == null) return;
        if (new FileInfo(path).Length > 100000) throw new InvalidDataException("Şablon dosyası çok büyük.");
        Stage(File.ReadAllText(path), 15 - rivalList.SelectedIndex, StageVariant);
    }

    // Stage templates ship inside the exe (Build-v50.ps1 embeds work\career-stages as
    // "stage.*" resources), so preparing a stage no longer depends on GitHub.
    private void PrepareStage()
    {
        if (!Editable || rivalList.SelectedIndex < 0) return;
        PrepareBundledStage();
    }

    // Boss builds are fetched from a fixed commit of the reference project and must
    // match the SHA256 recorded here, so upstream changes or a moved branch cannot
    // silently alter what gets written into a save. To update: pick a new commit,
    // re-hash all 15 files and replace both the commit and the table together.
    private const string TemplateCommit = "39f5829e950de1f42d60f91c6c647092b71da03a";
    private static readonly string[] BossBuildHashes = {
        "3f5c5c68059d182b1f04c8cae733718af664ff566294ea7842a2fcfd88ea5769", // BMW_M3_GTR
        "f51d138fb21048ecf60113e99cad9902f2b08c5ffc921bc49d491ffbd1980a5a", // Mercedes_SLR_McLaren
        "54faea1b5ea5f4d400fe15d427f4b7bd5393915e17f0f40b633a56d1f6f51dbd", // Aston_Martin_DB9
        "66cf911a25fde4c3efe9181ada9674f25e341ec7607472c9f631d233c1c49dcd", // Dodge_Viper_SRT10
        "4190b8a6fb104ae1cbaca3b05e0f526f0ed03d50f65ca1b876f731d2270ab3dd", // Corvette_C6
        "bfa5c7b85047f8c85646f64d5d335a991e24347527ab0f7e92e401e064dc9db4", // Lamborghini_Gallardo
        "76a3dce5aee86459347db589bd894e72f4e6c6c443b928371ba6621ec428ddde", // Mercedes_CLK_500
        "312064523a4156e921ba677a6f7862f253ac40d5e355469ba3a14baeced3e9f6", // Ford_Mustang_GT
        "257c1f6e8bedbe8a5a0999866241e73c1fde5db8456b07554c7e8d2dab8bebb4", // Mitsubishi_Lancer_EVO_VIII
        "72688992c5dceac9be7f9dcd2e050b8f64acfad85d1b58c0706c0f9efed648e6", // Porsche_Cayman_S
        "10a02ca4f862631008750b16dcc26fe584473e62dc2b582b15b026c7b68e5777", // Mitsubishi_Eclipse
        "f146153f8c93ade80bb6ff1832953121b04368caed2ed451a0cfc48b32542ff3", // Mazda_RX_8
        "eebdad33dde79eeac26d41629efe50cf4a7f221bb8d2aabf2878af93ee6d44e0", // Toyota_Supra
        "beca5c77da680ac9dcb12031cc28de6f7e5a5426812d061d3a0209343dfcc3d4", // Lexus_IS300
        "b9d87d9b64574a78f20f0896535f230fd361798f75db95e0aced028fdb952ecb"  // VW_Golf_GTI
    };

    private static string VerifiedTemplate(byte[] data, string expectedSha256)
    {
        string actual;
        using (var sha = SHA256.Create())
            actual = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        if (actual != expectedSha256)
            throw new InvalidDataException("İndirilen şablon beklenen sürümle eşleşmiyor. JSON dosyasını elle seçebilirsin.");
        return Encoding.UTF8.GetString(data).TrimStart('﻿');
    }

    private void Stage(string json, int rank, string variant)
    {
        var stage = CareerStage.Read(json, rank, variant);
        stage.Apply(snapshot);
        if (pendingRaces.Count > 0) throw new InvalidDataException(UiText.Get("Aşama hazırlamadan önce bekleyen yarış değişikliklerini kaydet veya geri al."));
        pendingStage = stage;
        rivalDetail.Text = "#" + rank + " " + Rivals[rank] + "   ·   " +
            (variant == "boss_ready" ? UiText.Get("Rakip yarışına hazır") : UiText.Get("Kariyer yarışları açık")) + UiText.Get("   ·   Uygulama bekliyor");
        UpdatePending();
        RefreshCareerStudio();
        Message(UiText.Get("Kariyer aşaması hazır. Uygulama sırasında mevcut kaydın yedeği alınacak."));
    }

    private void DescribeTuning()
    {
        var car = tuningCar.SelectedItem as GarageData.Owned;
        tune.Enabled = Editable && car != null && car.Parts >= 0 && car.Limits != null;
        exportBuild.Enabled = tune.Enabled;
        visualPartsButton.Enabled = Editable && GarageData.VisualParts.Supports(snapshot, car);
        visualPartsButton.Text = car != null && pendingVisualParts.ContainsKey(car.Row) ?
            UiText.Get("Görsel parçalar hazır…") : UiText.Get("Görsel parçalar…");
        transferButton.Enabled = visualPartsButton.Enabled && !car.PinkSlip &&
            (pendingTransfer == null || pendingTransfer.Row == car.Row);
        transferButton.Text = car != null && pendingTransfer != null && pendingTransfer.Row == car.Row ?
            UiText.Get("Taşımayı geri al") : car != null && car.Slot == 255 ?
                UiText.Get("Kariyere taşı") : UiText.Get("Arabalarıma taşı");
        tuningSummary.Text = car == null ? UiText.Get("Düzenlenebilir araç bulunamadı.") :
            (car.Parts < 0 || car.Limits == null) ? UiText.Get("Bu aracın parça bağlantısı veya model sınırı doğrulanamadı.") :
            car.Name + UiText.Get("   ·   Parçaları veya hazır performans ayarlarını seçebilirsin.");
        if (pendingTuning != null && car != null && pendingTuning.Row == car.Row)
            tuningSummary.Text = car.Name + UiText.Get("   ·   Performans değişikliği uygulama bekliyor.");
        RefreshPartTable();
    }

    private void OpenTuning()
    {
        var car = tuningCar.SelectedItem as GarageData.Owned;
        if (!Editable || car == null || car.Parts < 0 || car.Limits == null) return;
        var existing = pendingTuning != null && pendingTuning.Row == car.Row ? pendingTuning : null;
        var values = new NumericUpDown[7];
        var checks = new CheckBox[7];
        int mask = existing == null ? snapshot[car.Parts + GarageData.MaskOffset] : existing.Junkman;
        using (var dialog = new Form { Icon = Icon, ShowIcon = true,
            Text = car.Name + UiText.Get(" · Performans atölyesi"), ClientSize = new Size(740, 590), Font = Font,
            BackColor = Surface, ForeColor = TextColor, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        })
        {
            Put(dialog, Label(car.Name, Accent, 17, true), 20, 12);
            Put(dialog, Wrapped(UiText.Get("Burada seçtiğin araca takılı parçaları düzenlersin. Seviye sayısı büyüdükçe daha üst paket seçilir."), Muted, 10, 697, 43), 22, 47);
            Put(dialog, Label(UiText.Get("PARÇA"), Muted, 9, true), 65, 96);
            Put(dialog, Label(UiText.Get("PAKET SEVİYESİ"), Muted, 9, true), 290, 96);
            Put(dialog, Label(UiText.Get("EK JUNKMAN PARÇASI"), Muted, 9, true), 480, 96);
            string[] tuningIcons = { "perf_tires", "perf_brakes", "perf_suspension", "perf_transmission", "perf_engine", "perf_turbo", "perf_nos" };
            for (int i = 0; i < 7; i++)
            {
                int part = i;
                int y = 126 + 43 * i;
                uint value = existing == null ? BitConverter.ToUInt32(snapshot, car.Parts + GarageData.UpgradeStart + i * 4) :
                    (uint)existing.Levels[i];
                if (value > car.Limits[i]) throw new InvalidDataException("Mevcut parça seviyesi bu model için doğrulanamadı.");
                Put(dialog, Art(tuningIcons[i], 29), 23, y - 4);
                Put(dialog, Label(UiText.Get(GarageData.PartNames[i]), TextColor, 11, true), 65, y);
                var number = values[i] = new NumericUpDown { AccessibleName = UiText.Get(GarageData.PartNames[i]) + " seviyesi" };
                StyleNumber(number, 70, car.Limits[i]);
                number.Value = value;
                Put(dialog, number, 290, y - 2);
                Put(dialog, Label("/ " + car.Limits[i] + " en yüksek", Muted, 9), 371, y);
                var check = checks[i] = new CheckBox { Text = UiText.Get("Junkman tak"), AccessibleName = UiText.Get(GarageData.PartNames[i]) + " Junkman" };
                Format(check, TextColor, 9);
                Put(dialog, check, 480, y - 1);
                Action refresh = () => {
                    check.Enabled = car.Limits[part] > 0 && (part < 5 || number.Value > 0);
                    // A disabled system checkbox is unreadable on the dark background; hide it.
                    check.Visible = check.Enabled;
                    if (!check.Enabled) check.Checked = false;
                };
                number.ValueChanged += (sender, args) => refresh();
                refresh();
                check.Checked = check.Enabled && (mask & (1 << i)) != 0;
            }
            string[] labels = { UiText.Get("En üst paketler"), UiText.Get("Tüm Junkman'ı tak"), UiText.Get("Fabrika ayarları"), UiText.Get("Junkman'ı kaldır") };
            for (int i = 0; i < labels.Length; i++)
            {
                int option = i;
                var shortcut = Button(labels[i], 167);
                shortcut.Click += (sender, args) => {
                    for (int part = 0; part < 7; part++)
                    {
                        if (option == 0 || (option == 1 && part >= 5 && values[part].Value == 0))
                            values[part].Value = car.Limits[part];
                        if (option == 2) values[part].Value = 0;
                        if (option != 0) checks[part].Checked = option == 1 && checks[part].Enabled;
                    }
                };
                Put(dialog, shortcut, 22 + i * 176, 435);
            }
            Put(dialog, Wrapped("0 = standart paket. Junkman kutusu o parçanın özel yükseltmesini takar. Modelin desteklediği sınırlar kullanılır. Hazırla'ya bastıktan sonra ana ekranda Yedekle ve kaydet'i kullan.", Muted, 10, 694, 58), 22, 482);
            var ready = Button(UiText.Get("Bu ayarları hazırla"), 205);
            ready.DialogResult = DialogResult.OK;
            ready.BackColor = Ink.Accent; ready.ForeColor = Ink.OnAccent; ready.FlatAppearance.MouseOverBackColor = Ink.AccentLit;
            ready.ForeColor = Background;
            Put(dialog, ready, 22, 544);
            var cancel = Button(UiText.Get("Vazgeç"), 120);
            cancel.DialogResult = DialogResult.Cancel;
            Put(dialog, cancel, 596, 544);
            dialog.CancelButton = cancel;
            dialog.AcceptButton = ready;
            if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
            int requestedMask = 0;
            for (int i = 0; i < 7; i++) if (checks[i].Checked) requestedMask |= 1 << i;
            pendingTuning = new GarageData.Tuning {
                Row = car.Row, Number = car.Number, Levels = values.Select(value => (int)value.Value).ToArray(), Junkman = requestedMask
            };
        }
        DescribeTuning();
        UpdatePending();
        Message(UiText.Get("Performans ayarları hazır. Alttan Yedekle ve kaydet'e bas."));
    }

    private void OpenBuild()
    {
        if (!Editable) return;
        string path = ChooseFile("Uyumlu araç yapısı JSON dosyasını seç");
        if (path == null) return;
        if (new FileInfo(path).Length > 64000) throw new InvalidDataException("Araç şablonu çok büyük.");
        StageBuild(File.ReadAllText(path), buildDestination.SelectedIndex == 0);
    }

    private void ExportBuild()
    {
        var car = tuningCar.SelectedItem as GarageData.Owned;
        if (!Editable || car == null) return;
        string json = GarageData.Build.Export(snapshot, car);
        using (var picker = new SaveFileDialog {
            FileName = car.Name + ".json", Filter = "Araç yapısı|*.json",
            DefaultExt = "json", AddExtension = true, OverwritePrompt = true
        })
        {
            if (picker.ShowDialog(DialogOwner) != DialogResult.OK) return;
            if (string.Equals(Path.GetFullPath(picker.FileName), Selected.FilePath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Araç yapısını kayıt dosyasından ayrı bir yere kaydet.");
            File.WriteAllText(picker.FileName, json, Encoding.UTF8);
        }
        Message("Araç yapısı dışa aktarıldı.", true);
    }

    private async Task DownloadBuild()
    {
        if (!Editable || fetchingBuild) return;
        var original = snapshot;
        int index = buildCar.SelectedIndex;
        bool career = buildDestination.SelectedIndex == 0;
        string url = "https://raw.githubusercontent.com/sprintstate/nfs-mw-save-editor/" + TemplateCommit +
            "/nfs_mw_save_editor/assets/unique_cars/blacklist/boss_car_snapshot_" + BossBuilds[index] + ".json";
        fetchingBuild = true;
        downloadBuild.Enabled = false;
        Message("Seçilen araç yapısı GitHub'dan alınıyor…");
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string json;
            byte[] data;
            using (var client = new WebClient()) data = await client.DownloadDataTaskAsync(new Uri(url));
            json = VerifiedTemplate(data, BossBuildHashes[index]);
            if (!IsDisposed && snapshot == original && buildCar.SelectedIndex == index &&
                (buildDestination.SelectedIndex == 0) == career) StageBuild(json, career);
        }
        catch (WebException) { if (!IsDisposed) Fail("Araç şablonu indirilemedi. JSON dosyasını elle seçebilirsin."); }
        catch (Exception error) { if (!IsDisposed) Fail(error.Message); }
        finally { fetchingBuild = false; if (!IsDisposed) UpdateButtons(); }
    }

    private void StageBuild(string json, bool career)
    {
        StageBuilds(new[] { GarageData.Build.Read(json, career) });
    }

    private void StageBuilds(GarageData.Build[] builds)
    {
        if (!Editable) throw new InvalidOperationException(UiText.Get("Önce düzenlenebilir bir kayıt seç."));
        if (builds.Length == 0) return;
        var preview = BuildPendingData();
        foreach (var build in builds)
        {
            try { build.Apply(preview); }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException(build.Name + " · " + error.Message, error);
            }
        }
        pendingBuilds.AddRange(builds);
        UpdatePending();
        Message(pendingBuilds.Count + " araç hazır. Garaja yazmak için Yedekle ve kaydet'e bas.", true);
    }

    private bool Editable { get { return !busy && snapshot != null && Selected != null && Selected.Mode != "Çevrimiçi"; } }
    private bool Restorable { get { return !busy && Selected != null && Selected.Mode != "Çevrimiçi"; } }

    private void UpdateButtons()
    {
        bool active = !busy && Selected != null;
        bool editable = Editable;
        refresh.Enabled = profiles.Enabled = !busy;
        if (sourceButton != null) sourceButton.Enabled = !busy && !fetchingBuild;
        export.Enabled = showFile.Enabled = active;
        import.Enabled = apply.Enabled = heat.Enabled = strikes.Enabled = amount.Enabled = junkman.Enabled =
            garageTarget.Enabled = marker.Enabled = markerQuantity.Enabled = editable;
        prepareStage.Enabled = editable;
        openStage.Enabled = editable;
        downloadBuild.Enabled = editable && !fetchingBuild;
        openBuild.Enabled = editable;
        DescribeTuning();
        changeBounty.Enabled = editable && Slot.HasValue;
        bounty.Enabled = changeBounty.Enabled && changeBounty.Checked;
        UpdateProfileControls(editable);
        foreach (var preset in presets) preset.Enabled = editable;
        restore.Enabled = Restorable && LatestBackup() != null;
        RefreshRewardState();
        UpdatePending();
        UpdateBlacklistControls();
    }

    private int PendingCount()
    {
        if (!Editable || loading) return 0;
        return new[] { (uint)amount.Value != currentBalance, heat.SelectedIndex > 0, strikes.Checked,
            changeBounty.Checked, junkman.Value > 0, markerQuantity.Value > 0, pendingStage != null,
            pendingTuning != null, pendingTransfer != null, AliasPending, CountsPending }.Count(value => value) + pendingBuilds.Count + pendingVisualParts.Count + pendingRaces.Count + rewardAdds.Count(value => value > 0) +
            carEdits.Count(pair => !pair.Value.Empty);
    }

    private int lastPendingCount;

    private void UpdatePending()
    {
        int count = PendingCount();
        pending.ForeColor = count > 0 ? Ink.Warn : snapshot != null ? Green : Muted;
        pending.Text = count > 0 ? UiText.Get("●  Kaydetmeye hazır  ·  ") + count + UiText.Get(" değişiklik") :
            savedToDisk ? UiText.Get("✓  Diske yazıldı") : snapshot != null ? UiText.Get("✓  Kayıt doğrulandı") :
            Selected != null ? UiText.Get("●  Kayıt okunamadı") : UiText.Get("●  Kayıt seçilmedi");
        apply.Enabled = Editable && count > 0;
        // A new prepared change: the save button catches the eye once.
        var save = apply as EditorButton;
        if (count > lastPendingCount && save != null) save.Pulse();
        lastPendingCount = count;
        bool shown = count > 0 || snapshot == null || !PursuitSettings.HealthChips;
        pending.Visible = shown;
        if (shown != pendingShown || shown) { pendingShown = shown; LayoutBlacklistFooter(); }
        RefreshHomeCards();
    }

    private void Message(string text, bool success = false)
    {
        Say(text, success ? Ink.Good : Ink.Muted);
    }

    // Failures used to arrive in the same muted grey as ordinary status, so there was
    // nothing to tell the two apart.
    private void Fail(string text)
    {
        Say(UiText.Get(text), Ink.Bad);
    }

    private void Say(string text, Color tone)
    {
        feedback.Text = text;
        hints.SetToolTip(feedback, text);
        Motion.Finish(feedback);
        Motion.Run(feedback, 260, Motion.OutCubic, delegate(float t) {
            if (!feedback.IsDisposed) feedback.ForeColor = Ink.Mix(Ink.Faint, tone, t);
        });
    }

    private void Run(Action work)
    {
        try { work(); }
        catch (Exception error) { Fail(error.Message); }
    }

    private void OpenFile()
    {
        if (busy) return;
        string path = WindowsMode ? ChooseFile(UiText.Get("Windows kayıt dosyasını aç"), windowsSaveFolder) : ChooseFile(UiText.Get("Kayıt dosyasını aç"));
        if (path != null) OpenFilePath(path);
    }

    private void OpenFilePath(string path)
    {
        foreach (SaveRecord existing in profiles.Items)
        {
            if (!string.Equals(existing.FilePath, path, StringComparison.OrdinalIgnoreCase)) continue;
            profiles.SelectedItem = existing;
            return;
        }
        var save = WindowsMode ? WindowsSaveProfiles.ReadRecord(path) :
            new SaveRecord { Name = Path.GetFileName(path), FilePath = path, Browser = "Windows" };
        if (save == null) throw new InvalidDataException(UiText.Get("Bu dosya Windows Most Wanted 2005 v1.3 kaydı olarak tanınmadı."));
        save.Mode = "Dosya";
        profiles.Items.Insert(0, save);
        profiles.SelectedItem = save;
        if(ReferenceEquals(Selected,save)&&hostFileOpened!=null)hostFileOpened(path);
    }

    private string ChooseFile(string title, string initialFolder = null)
    {
        using (var picker = new OpenFileDialog { Title = title, CheckFileExists = true, Filter = "Tüm dosyalar|*.*" })
        {
            if (Directory.Exists(initialFolder)) picker.InitialDirectory = initialFolder;
            return picker.ShowDialog(DialogOwner) == DialogResult.OK ? picker.FileName : null;
        }
    }

    private void Export() { ExportCopy(null); }

    private void ExportCopy(byte[] prepared)
    {
        using (var picker = new SaveFileDialog { FileName = Selected.Name, AddExtension = false, OverwritePrompt = true })
        {
            if (picker.ShowDialog(DialogOwner) != DialogResult.OK) return;
            string path = Path.GetFullPath(picker.FileName);
            string source = Selected.FilePath;
            string protectedFolder = Path.GetDirectoryName(Path.GetDirectoryName(source));
            if (string.Equals(path, source, StringComparison.OrdinalIgnoreCase) ||
                (!WindowsMode && Selected.Mode != "Dosya" && path.StartsWith(protectedFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new IOException(WindowsMode ? UiText.Get("Kopyayı asıl kayıttan farklı bir konuma kaydet.") :
                    UiText.Get("Kopyayı tarayıcı depolaması dışında bir konuma kaydet."));
            SaveFileUpdate.WriteCopy(path,prepared??LevelData.ReadShared(source));
            Message(UiText.Get("Kayıt kopyası kaydedildi."), true);
        }
    }

    private void Import()
    {
        string path = ChooseFile(UiText.Get("Aynı profile ait bir kayıt seç"));
        if (path == null) return;
        byte[] data = File.ReadAllBytes(path);
        SaveMoney.Read(data);
        if (!snapshot.Take(4).SequenceEqual(data.Take(4)) ||
            !snapshot.Skip(0x5A31).Take(36).SequenceEqual(data.Skip(0x5A31).Take(36)))
            throw new InvalidDataException(UiText.Get("Dosya biçimi veya oyun içi profil adı seçili kayıtla eşleşmiyor."));
        if (DarkMessage.Show(this, Selected.Name + UiText.Get(" için bu kayıt yüklensin mi?"), UiText.Get("Kayıt içe aktar"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            WriteWithBackup(data);
    }

    private byte[] BuildPendingData()
    {
        bool resetHeat = heat.SelectedIndex == 1;
        int? level = heat.SelectedIndex > 1 ? (int?)(heat.SelectedIndex - 1) : null;
        uint? score = changeBounty.Checked ? (uint?)bounty.Value : null;
        byte[] updated = SaveMoney.Edit(snapshot, (uint)amount.Value, (int)junkman.Value, resetHeat, level, strikes.Checked,
            Slot, score, MarkerType, (int)markerQuantity.Value);
        for (int i = 0; i < rewardAdds.Length; i++)
            if (rewardAdds[i] > 0)
                updated = SaveMoney.Edit(updated, (uint)amount.Value, 0, false, null, false, null, null,
                    RewardId(i), rewardAdds[i]);
        if (pendingStage != null) updated = pendingStage.Apply(updated);
        BlacklistProgress.CompleteRaces(updated, pendingRaces.Keys);
        if (pendingTuning != null) pendingTuning.Apply(updated);
        foreach (var build in pendingBuilds) build.Apply(updated);
        foreach (var visual in pendingVisualParts.Values) visual.Apply(updated);
        if (pendingTuning != null || pendingBuilds.Count > 0 || pendingVisualParts.Count > 0 || pendingRaces.Count > 0)
            SaveMoney.RefreshIntegrity(updated);
        updated = ApplyCarEdits(ApplyProfileEdits(updated));
        if (pendingTransfer != null)
        {
            pendingTransfer.Apply(updated);
            SaveMoney.RefreshIntegrity(updated);
        }
        return updated;
    }

    private void Apply()
    {
        if (PursuitSettings.ConfirmSave)
        {
            var lines = PendingChangeLines();
            string list = string.Join(Environment.NewLine, lines.Take(14).Select(line => "•  " + line).ToArray()) +
                (lines.Count > 14 ? Environment.NewLine + "+" + (lines.Count - 14) + UiText.Get(" değişiklik daha") : "");
            if (DarkMessage.Show(this, UiText.Get("Önce yedek alınacak, sonra şunlar kayda yazılacak:") + Environment.NewLine + Environment.NewLine + list,
                UiText.Get("Kaydetmeden önce"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        }
        byte[] prepared=BuildPendingData();
        try{WriteWithBackup(prepared);}
        catch(SaveChangedException){ShowSaveConflict(prepared);}
    }

    private void ShowSaveConflict(byte[] prepared)
    {
        using(var dialog=new Form{Text="Pursuit Lab · "+UiText.Get("Dosya diskte değişti"),Icon=Icon,
            Font=Ink.Face(10,false),BackColor=Ink.Canvas,ForeColor=Ink.Text,ClientSize=new Size(632,215),
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false,MinimizeBox=false})
        {
            Put(dialog,Label(UiText.Get("Dosya diskte değişti"),Ink.Warn,15,true),22,18);
            Put(dialog,Label(UiText.Get("Bekleyen düzenlemelerin hâlâ açık. Diskteki dosyaya yazılmadı."),Ink.Text,10),25,62);
            var exportCopy=Button(UiText.Get("Kopyayı dışa aktar…"),185);
            exportCopy.DialogResult=DialogResult.Retry;
            Put(dialog,exportCopy,25,145);
            var close=Button(UiText.Get("Düzenlemeye dön"),162);
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,443,145);
            if(dialog.ShowDialog(DialogOwner)==DialogResult.Retry)ExportCopy(prepared);
        }
    }

    private string BackupFolder(bool legacy = false)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string key;
        string identity = legacy ? Selected.FilePath.ToUpperInvariant() :
            (Selected.BackupIdentity ?? Selected.FilePath.ToUpperInvariant());
        using (var sha = SHA256.Create())
            key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
        return Path.Combine(appData, "NFSMWO Kayit Editoru", UiText.Get("Yedekler"), key);
    }

    private string LatestBackup()
    {
        return Backups().FirstOrDefault();
    }

    // UpdateButtons asks for the latest backup on every UI refresh, and the legacy
    // folder check reads each backup in full. Cache the listing per profile and
    // snapshot; StoreBackup clears it after writing.
    private string[] backupCache;
    private string backupCacheFolder;
    private byte[] backupCacheSnapshot;

    private string[] Backups()
    {
        string folder = BackupFolder();
        if (backupCache != null && backupCacheFolder == folder && ReferenceEquals(backupCacheSnapshot, snapshot))
            return backupCache;
        var listing = ListBackups();
        backupCache = listing;
        backupCacheFolder = folder;
        backupCacheSnapshot = snapshot;
        return listing;
    }

    private string[] ListBackups()
    {
        try
        {
            string stable = BackupFolder(), legacy = BackupFolder(true);
            var backups = Directory.Exists(stable) ? Directory.GetFiles(stable, "*.bak") : new string[0];
            if (stable != legacy && Directory.Exists(legacy))
            {
                byte[] profile = snapshot ?? LevelData.ReadShared(Selected.FilePath);
                backups = backups.Concat(Directory.GetFiles(legacy, "*.bak")
                    .Where(path => MatchingRecoveryProfile(profile, File.ReadAllBytes(path)))).ToArray();
            }
            return backups.OrderByDescending(Path.GetFileName).ToArray();
        }
        catch (IOException) { return new string[0]; }
        catch (UnauthorizedAccessException) { return new string[0]; }
    }

    private void WriteWithBackup(byte[] updated)
    {
        if (snapshot.SequenceEqual(updated)) { Message(UiText.Get("Uygulanacak değişiklik yok.")); return; }
        if (!LevelData.ReadShared(Selected.FilePath).SequenceEqual(snapshot))
            throw new SaveChangedException();
        StoreBackup(snapshot, ".bak");
        SaveFileUpdate.Apply(Selected.FilePath, snapshot, updated);
        LoadSelection();
        savedToDisk = true;
        UpdatePending();
        Message(UiText.Get("Kaydedildi ve yedeklendi. ") + ReloadGameHint, true);
        if (healthBadge != null) healthBadge.Confirm();
    }

    private void StoreBackup(byte[] data, string suffix)
    {
        string folder = BackupFolder();
        Directory.CreateDirectory(folder);
        string filename = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + suffix;
        string path = Path.Combine(folder, filename);
        string staged = path + ".tmp";
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
            File.Move(staged, path);
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
            backupCache = null;
        }
        PruneBackups(folder);
    }

    // Keeps the newest BackupRetention ".bak" files. ".damaged" copies taken during
    // recovery are never pruned. A failed delete must not fail the save itself.
    private static void PruneBackups(string folder)
    {
        try
        {
            foreach (string old in Directory.GetFiles(folder, "*.bak")
                .OrderByDescending(Path.GetFileName).Skip(BackupRetention))
                File.Delete(old);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void BackupNow()
    {
        if (!Editable) { Message(UiText.Get("Yedek almak için sağlam bir tek oyunculu kayıt seç.")); return; }
        byte[] current = LevelData.ReadShared(Selected.FilePath);
        SaveMoney.Read(current);
        StoreBackup(current, ".bak");
        UpdateButtons();
        Message(UiText.Get("Seçili profilin sağlam kopyası yedeklendi."), true);
    }

    private void Restore()
    {
        string backup = LatestBackup();
        if (backup != null) RestoreFrom(backup);
    }

    private void ShowBackups()
    {
        if (!Restorable) { Message(UiText.Get("Yedek geçmişi için tek oyunculu bir kayıt seç.")); return; }
        var backups = Backups();
        if (backups.Length == 0) { Message(UiText.Get("Bu profilin henüz yedeği yok.")); return; }
        using (var dialog = new Form { Icon = Icon, ShowIcon = true,
            Text = UiText.Get("Yedek geçmişi  ·  ") + Selected.Name, ClientSize = new Size(480, 315),
            BackColor = Surface, ForeColor = TextColor, Font = Font, StartPosition = FormStartPosition.CenterParent
        })
        {
            var list = new ListBox {
                BackColor = Input, ForeColor = TextColor, Width = 440, Height = 210,
                FormattingEnabled = true, BorderStyle = BorderStyle.None, IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 26, Font = Ink.Face(10, false)
            };
            // Themed rows: dark blue selection instead of the system highlight.
            list.DrawItem += (sender, args) => {
                if (args.Index < 0) return;
                bool chosen = (args.State & DrawItemState.Selected) != 0;
                using (var fill = new SolidBrush(chosen ? Ink.AccentDim : Input)) args.Graphics.FillRectangle(fill, args.Bounds);
                TextRenderer.DrawText(args.Graphics, list.GetItemText(list.Items[args.Index]), list.Font,
                    Rectangle.Inflate(args.Bounds, -10, 0), TextColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            list.Format += (sender, args) => args.Value = File.GetLastWriteTime((string)args.ListItem).ToString("dd MMM yyyy HH:mm:ss", UiCulture);
            list.Items.AddRange(backups.Cast<object>().ToArray());
            list.SelectedIndex = 0;
            Put(dialog, Label(UiText.Get("Geri yüklemek istediğin yedeği seç."), Muted, 10), 20, 12);
            Put(dialog, list, 20, 40);
            var select = Button(UiText.Get("Seçili yedeği yükle"), 200);
            select.DialogResult = DialogResult.OK;
            Put(dialog, select, 20, 266);
            dialog.AcceptButton = select;
            if (dialog.ShowDialog(DialogOwner) == DialogResult.OK && list.SelectedItem != null)
                RestoreFrom((string)list.SelectedItem);
        }
    }

    private void RestoreFrom(string backup)
    {
        byte[] previous = File.ReadAllBytes(backup);
        SaveMoney.Read(previous);
        if (DarkMessage.Show(this, Selected.Name + UiText.Get(" son yedeğe döndürülsün mü?"), UiText.Get("Yedeği geri yükle"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (Editable) WriteWithBackup(previous);
        else Recover(previous, LevelData.ReadShared(Selected.FilePath));
    }

    private void RecoverFromFile()
    {
        if (!Restorable) { Message(UiText.Get("Önce kurtarılacak tek oyunculu kaydı seç.")); return; }
        string path = ChooseFile(UiText.Get("Bu profile ait sağlam yedeği seç"));
        if (path == null) return;
        byte[] backup = File.ReadAllBytes(path);
        SaveMoney.Read(backup);
        byte[] current = LevelData.ReadShared(Selected.FilePath);
        if (!MatchingRecoveryProfile(current, backup))
            throw new InvalidDataException(UiText.Get("Yedeğin aynı profile ait olduğu doğrulanamadı."));
        if (DarkMessage.Show(this, Selected.Name + UiText.Get(" seçilen yedekten geri yüklensin mi?"), UiText.Get("Harici yedekten kurtar"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (Editable) WriteWithBackup(backup);
        else Recover(backup, current);
    }

    internal static bool MatchingRecoveryProfile(byte[] current, byte[] backup)
    {
        const int aliasOffset = 0x5A31;
        const int aliasSize = 36;
        if (current.Length != backup.Length || current.Length < aliasOffset + aliasSize) return false;
        int currentLength = Array.IndexOf(current, (byte)0, aliasOffset, aliasSize) - aliasOffset;
        int backupLength = Array.IndexOf(backup, (byte)0, aliasOffset, aliasSize) - aliasOffset;
        return currentLength > 0 && currentLength == backupLength &&
            current.Skip(aliasOffset).Take(currentLength).SequenceEqual(backup.Skip(aliasOffset).Take(backupLength));
    }

    private void Recover(byte[] backup, byte[] damaged)
    {
        if (damaged.Length != backup.Length)
            throw new InvalidDataException("Kayıt ve yedeğin boyutu farklı. Otomatik kurtarma uygulanamadı.");
        StoreBackup(damaged, ".damaged");
        SaveFileUpdate.Apply(Selected.FilePath, damaged, backup);
        LoadSelection();
        savedToDisk = true;
        UpdatePending();
        Message(UiText.Get("Yedek geri yüklendi. ") + ReloadGameHint, true);
    }

    // Set by "--tab N" on the command line. Opens straight onto that page, maximised,
    // so the interface can be captured for review without anyone driving the mouse.
    // Normal startup passes no arguments and is unaffected.
    internal static int StartTab = -1;
    // Set by "--size 1080x750" (review only): opens at that client size instead of
    // maximised, to check the layout at small windows.
    internal static Size StartSize = Size.Empty;
    internal static string StartSave;

    [STAThread]
    private static void Main(string[] args)
    {
        SaveSource? source = null;
        if (args != null)
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--tab") int.TryParse(args[i + 1], out StartTab);
                if (args[i] == "--save") StartSave = args[i + 1];
                if (args[i] == "--source" && args[i + 1] == "windows") source = SaveSource.Windows;
                if (args[i] == "--source" && args[i + 1] == "browser") source = SaveSource.Browser;
                if (args[i] == "--motion-test") MotionTestFile = args[i + 1];
                if (args[i] == "--settings-shot") SettingsShotFile = args[i + 1];
                if (args[i] == "--accent-live") int.TryParse(args[i + 1], out AccentLiveTest);
                if (args[i] == "--size")
                {
                    var parts = args[i + 1].Split('x');
                    int w, h;
                    if (parts.Length == 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h))
                        StartSize = new Size(w, h);
                }
            }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (!source.HasValue)
            source = StartTab >= 0 || StartSave != null || MotionTestFile != null || SettingsShotFile != null || AccentLiveTest >= 0 ?
                (SaveSource?)SaveSource.Browser : ChooseSaveSource();
        Rectangle bounds = Rectangle.Empty;
        FormWindowState state = FormWindowState.Normal;
        var browserSession = new SaveSourceSession();
        var windowsSession = new SaveSourceSession();
        while (source.HasValue)
        {
            UiText.ApplyCulture();
            var session = source.Value == SaveSource.Windows ? windowsSession : browserSession;
            using (var window = new SaveWindow(source.Value, !bounds.IsEmpty, session))
            {
                if (!bounds.IsEmpty)
                {
                    window.StartPosition = FormStartPosition.Manual;
                    window.Bounds = bounds;
                    window.WindowState = state;
                }
                Application.Run(window);
                source = window.nextSource;
                bounds = window.reopenBounds;
                state = window.reopenState;
            }
        }
    }
}
