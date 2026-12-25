using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SaveWindow
{
    private bool redesignReady;
    private readonly Panel newNavigation = new Panel(), newSession = new Panel();
    private static readonly int[] NavOrder={5,1,0,4,2,3};   // visual tab order: overview first
    private readonly Panel brandRule=new Panel(), tabUnderline=new Panel();
    private int ContentLeft { get { return 16; } }
    private int PageWidth { get { return ClientSize.Width-32; } }

    // The bright bar under the active tab; follows SelectTab and resizes.
    private void PositionTabUnderline() { PositionTabUnderline(false); }

    // animate: glide from the old tab to the new one instead of jumping.
    private void PositionTabUnderline(bool animate)
    {
        if(!redesignReady) return;
        var tab=tabs[activePage];
        Motion.Finish(tabUnderline);
        int fromLeft=tabUnderline.Left, fromWidth=tabUnderline.Width;
        if(!animate||fromWidth<=0||fromLeft==tab.Left) { tabUnderline.SetBounds(tab.Left,tab.Bottom,tab.Width,3); return; }
        Motion.Run(tabUnderline,0,220,Motion.OutCubic,delegate(float t){
            tabUnderline.SetBounds(fromLeft+(int)((tab.Left-fromLeft)*t),tab.Bottom,fromWidth+(int)((tab.Width-fromWidth)*t),3);
        },null);
    }
    private readonly IntegrityChip[] integrityChips=new IntegrityChip[4];
    private bool[] integrity;
    private readonly HeaderWordmark newBrand = new HeaderWordmark();


    private readonly Panel newHome = new Panel();
    private readonly EditorCard homeMoney = new EditorCard();
    private readonly EditorCard[] homeStats = new EditorCard[8];
    private CareerHero homeHero;
    private readonly EditorCard homePending = new EditorCard(), homeCar = new EditorCard(), homeBackups = new EditorCard();
    private readonly Label homePendingText = new Label(), homeCarName = new Label(), homeCarDetail = new Label(), homeBackupsText = new Label();
    private Button homeHistory;
    // "Şimdi:" tags: the value stored in the save, under the field that edits it.
    // Muted while untouched, amber once the field differs from the save.
    private readonly Label moneyNow = new Label(), bountyNow = new Label();

    private void RefreshCurrentTags()
    {
        moneyNow.Visible=snapshot!=null;
        if(snapshot!=null)
        {
            moneyNow.Text=UiText.Get("Şimdi: ")+currentBalance.ToString("N0",UiCulture)+" $";
            moneyNow.ForeColor=(uint)amount.Value!=currentBalance?Ink.Accent:Muted;
        }
        if(bountyNow.Parent==null&&bounty.Parent!=null) { Format(bountyNow,Muted,9); bounty.Parent.Controls.Add(bountyNow); garageCardsPage.BringToFront(); }
        bool slot=snapshot!=null&&Slot.HasValue&&garageSlots.Any(at=>snapshot[at]==Slot.Value);
        bountyNow.Visible=slot&&!Arrange.IsShown(garageCardsPage);
        if(slot)
        {
            uint stored=BitConverter.ToUInt32(snapshot,garageSlots.First(at=>snapshot[at]==Slot.Value)+0x10);
            bountyNow.Text=UiText.Get("Şimdi: ")+stored.ToString("N0",UiCulture);
            bountyNow.ForeColor=changeBounty.Checked&&(uint)bounty.Value!=stored?Ink.Accent:Muted;
            var field=FieldFrame.Outer(bounty);
            bountyNow.Location=new Point(field.Right+12,field.Top+(field.Height-bountyNow.Height)/2);
        }
    }
    private EditorCard toolsTune, toolsBuild;
    // Read-only part table on the workshop page: one row per upgrade.
    private readonly Label[] partLabels = new Label[7], partValues = new Label[7], partJunk = new Label[7];
    private readonly PictureBox[] partIcons = new PictureBox[7];
    private readonly Panel[] partTracks = new Panel[7], partFills = new Panel[7];
    private readonly float[] partRatios = new float[7];
    private readonly Label partUnsaved = new Label();
    private Button[] fileActions;
    private Label fileNote;

    private void InitializeRedesign()
    {
        BackColor=Ink.Canvas;
        studioNav.Visible=false; studioHeader.Visible=false; studioMetrics.Visible=false;
        // Shell: one header row (logo and name on the left; active save, refresh, open
        // and the health badges on the right) above a row of six icon tabs. The active
        // tab gets a dark blue fill and a bright underline.
        newNavigation.BackColor=Ink.Canvas; newSession.BackColor=Ink.Canvas;
        Controls.Add(newNavigation); Controls.Add(newSession);
        Put(newSession,newBrand,0,4);
        if(hostedWindow!=null)newBrand.Hide();
        brandRule.BackColor=Ink.Line; brandRule.Size=new Size(1,26); newSession.Controls.Add(brandRule);
        if(hostedWindow!=null)brandRule.Hide();
        sourceButton = Button(SourceCaption + "  ▾", 124);
        sourceButton.AccessibleName = UiText.Get("Kayıt kaynağını değiştir");
        sourceButton.Click += (s,e) => SwitchSaveSource();
        hints.SetToolTip(sourceButton, UiText.Get("Kayıt kaynağını değiştir"));
        newSession.Controls.Add(sourceButton);
        var open=Button(UiText.Get("Kayıt aç"),110);
        open.Click+=(s,e)=>Run(OpenFile);
        newSession.Controls.Add(open);
        newSession.Tag=open;
        string[] names={UiText.Get("Garaj & Polis"),"Blacklist","Junkman",UiText.Get("Yedekler"),UiText.Get("Araç atölyesi"),UiText.Get("Genel bakış")};
        int[] order=NavOrder;
        for(int i=0;i<order.Length;i++)
        {
            var button=tabs[order[i]]; button.Text=names[order[i]];
            button.Height=44; button.Font=Ink.Face(11,false);
            button.TextAlign=ContentAlignment.MiddleCenter; button.ImageAlign=ContentAlignment.MiddleCenter;
            button.TextImageRelation=TextImageRelation.ImageBeforeText; button.Padding=new Padding(0);
            button.Anchor=AnchorStyles.Top|AnchorStyles.Left;
            newNavigation.Controls.Add(button);
        }
        tabUnderline.BackColor=Ink.Accent; newNavigation.Controls.Add(tabUnderline); tabUnderline.BringToFront();
        newSession.Controls.Add(profiles); profiles.Anchor=AnchorStyles.Left|AnchorStyles.Top;
        newSession.Controls.Add(refresh); refresh.Anchor=AnchorStyles.Top|AnchorStyles.Left;
        newSession.Controls.Add(live); live.Anchor=AnchorStyles.Top|AnchorStyles.Left;
        live.AutoSize=false; live.Size=new Size(190,18); live.TextAlign=ContentAlignment.MiddleLeft; live.Font=Ink.Face(8,true);
        newSession.Controls.Add(motionSetting); motionSetting.Anchor=AnchorStyles.Top|AnchorStyles.Left;
        string[] checks={"MD5","CRC1",UiText.Get("VERİ"),"CRC2"};
        for(int i=0;i<4;i++)
        {
            var chip=integrityChips[i]=new IntegrityChip(checks[i]);
            chip.Cursor=Cursors.Hand;
            chip.Click+=(s,e)=>Run(OpenIntegrity);
            hints.SetToolTip(chip,"Kayıt sağlığı: "+checks[i]+" kontrolü. Ayrıntı için tıkla.");
            newSession.Controls.Add(chip);
        }
        profileDetails.Visible=false; fileDetails.Visible=false;
        readOnlyStrip.BackColor=Ink.Mix(Ink.Canvas,Ink.Warn,0.14f); readOnlyStrip.Visible=false;
        Format(readOnlyText,Ink.Warn,10,true);
        readOnlyStrip.Controls.Add(readOnlyText);
        readOnlySwitch=Button(UiText.Get("Tek oyunculu kayda geç"),210);
        readOnlySwitch.Click+=(s,e)=>{
            var target=profiles.Items.Cast<SaveRecord>().FirstOrDefault(record=>record.Mode!="Çevrimiçi");
            if(target!=null) profiles.SelectedItem=target;
        };
        readOnlyStrip.Controls.Add(readOnlySwitch);
        Controls.Add(readOnlyStrip);
        studioFooter.BackColor=BackColor;
        foreach(var page in panels) { page.BackColor=Surface; page.Anchor=AnchorStyles.None; }
        RebuildHome(); BuildBlacklistPage(); RebuildTools();
        redesignReady=true;
        LayoutRedesign(); SelectTab(5);
        // Capture mode. InitializeComponent calls SelectTab(5) after this method returns,
        // and the profile scan settles later still, so the requested page is applied once
        // startup has finished rather than during it.
        if(StartTab>=0&&StartTab<tabs.Length)
        {
            if(StartSize.IsEmpty) WindowState=FormWindowState.Maximized;
            else Shown+=delegate{ WindowState=FormWindowState.Normal; ClientSize=StartSize; };
            var settle=new Timer{Interval=3500};
            settle.Tick+=delegate{ settle.Stop(); settle.Dispose(); if(!IsDisposed) SelectTab(StartTab); };
            Shown+=delegate{ settle.Start(); };
        }
        StartMotionTest();
        StartSettingsShot();
        pending.Font=Ink.Face(10,true);
        InitializeProfileEditing();
        InitializePoliceShortcuts(garageCardsPage,34);
        InitializeSettings();
        InitializeHeader();
        InitializeWindowBackdrop();
        InitializePageShots();
        FieldFrame.WrapAll(this);
        InitializeDarkChrome();
        PrepareIntro();
    }

    // Workshop page. The two forms sit side by side when there is room and stack when
    // there is not. Both are as tall as their content; side by side they share a height.
    private void LayoutTools(int width,int pageHeight)
    {
        if(toolsTune==null) return;
        var page=panels[4];
        Motion.Finish(page);
        page.SuspendLayout();
        try
        {
            page.AutoScroll=true;
            var scroll=page.AutoScrollPosition;
            int left=Space.Edge+scroll.X, top=123+scroll.Y;
            int content=width-2*Space.Edge-SystemInformation.VerticalScrollBarWidth;
            var cells=Arrange.Grid(2,left,top,content,520,1,Space.Gap);
            bool side=cells[1].Top==cells[0].Top;
            toolsTune.Width=side?cells[0].Width:content;
            toolsBuild.Width=side?cells[1].Width:content;
            // The car picker has the whole first row so the car name is never cut; its
            // buttons share one row under the summary (see LayoutPartTable).
            var pickerBox=FieldFrame.Outer(tuningCar);
            FieldFrame.SetOuter(tuningCar,new Rectangle(Space.Inner,pickerBox.Top,toolsTune.Width-2*Space.Inner,pickerBox.Height));
            tuningSummary.MaximumSize=new Size(Math.Max(220,toolsTune.Width-44),52);
            LayoutPartTable();
            const int galleryRows=300;
            LayoutGallery(toolsBuild.Width,galleryRows);
            toolsTune.FitHeight(); toolsBuild.FitHeight();
            if(side)
            {
                int height=Math.Max(toolsTune.Height,toolsBuild.Height);
                // The gallery takes any extra height so both cards end on one line.
                if(toolsBuild.Height<height) LayoutGallery(toolsBuild.Width,galleryRows+height-toolsBuild.Height);
                toolsTune.SetBounds(cells[0].X,top,cells[0].Width,height);
                toolsBuild.SetBounds(cells[1].X,top,cells[1].Width,height);
            }
            else
            {
                toolsTune.Location=new Point(left,top);
                toolsBuild.Location=new Point(left,toolsTune.Bottom+Space.Gap);
            }
            page.AutoScrollMargin=new Size(0,Space.Page);
        }
        finally { page.ResumeLayout(true); }
    }

    // Garage cards fill the row: as many columns of at least 340 px as fit.
    private int GarageCardWidth()
    {
        int usable=garageCards.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-2;
        return Math.Max(330,usable/Arrange.Columns(usable,340,10)-10);
    }

    // Columns: icon, part name, "level / max", a bar for the level, Junkman badge.
    // Under the table: the quick presets, then the read-only diagnostics.
    private void LayoutPartTable()
    {
        int width=toolsTune.Width;
        // One row of equal buttons for the selected car: edit, visual parts, move, export.
        var actions=new Control[]{tune,visualPartsButton,transferButton,exportBuild}.Where(Arrange.IsShown).ToArray();
        int rowTop=Math.Max(140,tuningSummary.Bottom+Space.Row);
        var slots=Arrange.Grid(actions.Length,Space.Inner,rowTop,width-2*Space.Inner,100,34,8);
        for(int i=0;i<actions.Length;i++) actions[i].Bounds=slots[i];
        int y=(actions.Length>0?Arrange.Bottom(slots):rowTop)+Space.Row;
        int track=Math.Max(60,width-(Space.Inner+290)-Space.Inner-90);
        for(int i=0;i<7;i++,y+=34)
        {
            partIcons[i].Location=new Point(Space.Inner,y);
            partLabels[i].Location=new Point(Space.Inner+34,y+3);
            partValues[i].Location=new Point(Space.Inner+200,y+3);
            partTracks[i].SetBounds(Space.Inner+290,y+10,track,6);
            partFills[i].SetBounds(0,0,(int)(track*partRatios[i]),6);
            partJunk[i].Location=new Point(width-Space.Inner-80,y+5);
        }
        if(quickButtons[0]==null) return;
        var cells=Arrange.Grid(4,Space.Inner,y+6,width-2*Space.Inner,130,32,8);
        for(int i=0;i<4;i++) quickButtons[i].Bounds=cells[i];
        partDiag.MaximumSize=new Size(width-2*Space.Inner,0);
        partDiag.Location=new Point(Space.Inner,Arrange.Bottom(cells)+Space.Row);
    }

    // --- Quick tuning presets and diagnostics on the workshop card ------------
    private readonly Button[] quickButtons=new Button[4];
    private readonly Label partDiag=new Label();

    private void BuildQuickTuning()
    {
        string[] captions={UiText.Get("En üst performans"),UiText.Get("Stok"),UiText.Get("Junkman tak"),UiText.Get("Junkman kaldır")};
        for(int i=0;i<4;i++)
        {
            int action=i;
            var button=quickButtons[i]=Button(captions[i],130);
            button.Height=32;
            button.Click+=(s,e)=>Run(()=>QuickTune(action));
            toolsTune.Controls.Add(button);
        }
        hints.SetToolTip(quickButtons[0],UiText.Get("Bütün parçaları modelin en üst paketine çıkarır."));
        hints.SetToolTip(quickButtons[1],UiText.Get("Bütün parçaları standart pakete indirir."));
        hints.SetToolTip(quickButtons[2],UiText.Get("Takılabilen her parçaya Junkman yükseltmesini takar."));
        hints.SetToolTip(quickButtons[3],UiText.Get("Junkman yükseltmelerini söker."));
        Format(partDiag,Ink.Faint,8);
        toolsTune.Controls.Add(partDiag);
    }

    // Prepares a tuning change the same way the tuning dialog does; nothing reaches
    // the file until "Yedekle ve kaydet".
    private void QuickTune(int action)
    {
        var car=tuningCar.SelectedItem as GarageData.Owned;
        if(!Editable||car==null||car.Parts<0||car.Limits==null) return;
        bool prepared=pendingTuning!=null&&pendingTuning.Row==car.Row;
        int[] limits=car.Limits;
        int[] levels=prepared?(int[])pendingTuning.Levels.Clone():
            Enumerable.Range(0,7).Select(i=>(int)BitConverter.ToUInt32(snapshot,car.Parts+GarageData.UpgradeStart+i*4)).ToArray();
        int mask=prepared?pendingTuning.Junkman:snapshot[car.Parts+GarageData.MaskOffset];
        if(action==0) levels=QuickTuning(limits,0);
        if(action==1) levels=QuickTuning(limits,1);
        if(action==2) mask=QuickMask(levels,limits,true);
        if(action==3) mask=0;
        mask&=QuickMask(levels,limits,true);   // never leave a badge on a part that cannot carry it
        pendingTuning=new GarageData.Tuning{Row=car.Row,Number=car.Number,Levels=levels,Junkman=mask};
        DescribeTuning();
        UpdatePending();
        Message(car.Name+" · hızlı ayar hazır. Kaydetmek için Yedekle ve kaydet'e bas.");
    }

    private string PartDiagnostics(GarageData.Owned car)
    {
        int start=car.Parts+GarageData.UpgradeStart;
        var hex=new System.Text.StringBuilder();
        for(int i=0;i<28;i++) { if(i>0&&i%4==0) hex.Append(' '); hex.Append(snapshot[start+i].ToString("X2")); }
        return "TEŞHİS   Parça bloğu 0x"+car.Parts.ToString("X4")+"   ·   Satır 0x"+car.Row.ToString("X4")+
            "   ·   Junkman maskesi 0x"+snapshot[car.Parts+GarageData.MaskOffset].ToString("X2")+
            Environment.NewLine+"+0x118  "+hex;
    }

    // Garage card diagnostics: a small toggle that opens the raw facts behind the card.
    private void AddGarageDiagnostics(EditorCard card,GarageData.Owned car,int left,int top=88,int collapsed=130)
    {
        if(snapshot==null||!PursuitSettings.GarageDiagnostics) return;
        string text;
        if(car.Slot!=255&&garageSlots.Any(at=>snapshot[at]==car.Slot))
        {
            int at=garageSlots.First(offset=>snapshot[offset]==car.Slot);
            float heat=BitConverter.ToSingle(snapshot,at+0x0C);
            text=UiText.Get("Yuva ")+(car.Slot+1)+"  ·  Ofset 0x"+at.ToString("X4")+"  ·  Heat ham "+heat.ToString("0.000",UiCulture)+
                Environment.NewLine+UiText.Get("Haciz ")+snapshot[at+3]+" / "+snapshot[at+2]+"  ·  Hacizde "+(snapshot[at+4]!=0?"evet":"hayır")+
                "  ·  Kaçış "+BitConverter.ToUInt16(snapshot,at+0x14)+"  ·  Yakalanma "+BitConverter.ToUInt16(snapshot,at+0x16);
        }
        else
            text="Kayıt satırı 0x"+car.Row.ToString("X4")+"  ·  Parça bloğu "+(car.Parts<0?"bağlı değil":"0x"+car.Parts.ToString("X4"));
        var detail=Label(text,Ink.Faint,8);
        detail.Visible=false;
        Put(card,detail,12,top+40);
        var toggle=Button(UiText.Get("Teşhis ▾"),112);
        toggle.Height=29;
        toggle.Click+=(s,e)=>{
            detail.Visible=!detail.Visible;
            toggle.Text=detail.Visible?UiText.Get("Teşhis ▴"):UiText.Get("Teşhis ▾");
            card.Height=detail.Visible?detail.Bottom+12:collapsed;
        };
        Put(card,toggle,left,top);
    }

    // Shows the selected car's upgrade levels, or the prepared ones while a tuning
    // change waits to be saved. Reads the same fields OpenTuning reads.
    private void RefreshPartTable()
    {
        if(toolsTune==null) return;
        var car=tuningCar.SelectedItem as GarageData.Owned;
        bool valid=snapshot!=null&&car!=null&&car.Parts>=0&&car.Limits!=null;
        bool prepared=valid&&pendingTuning!=null&&pendingTuning.Row==car.Row;
        partUnsaved.Visible=prepared;
        foreach(var button in quickButtons) if(button!=null) button.Enabled=valid&&Editable;
        partDiag.Visible=valid&&PursuitSettings.PartDiagnostics; if(valid) partDiag.Text=PartDiagnostics(car);
        int mask=!valid?0:prepared?pendingTuning.Junkman:snapshot[car.Parts+GarageData.MaskOffset];
        for(int i=0;i<7;i++)
        {
            partIcons[i].Visible=partLabels[i].Visible=partValues[i].Visible=partTracks[i].Visible=valid;
            partJunk[i].Visible=valid&&(mask&(1<<i))!=0;
            if(!valid) continue;
            long level=prepared?(long)pendingTuning.Levels[i]:(long)BitConverter.ToUInt32(snapshot,car.Parts+GarageData.UpgradeStart+i*4);
            int limit=car.Limits[i];
            partValues[i].Text=limit<=0?UiText.Get("paket yok"):level+" / "+limit;
            partRatios[i]=limit<=0?0f:Math.Min(1f,(float)level/limit);
        }
        if(redesignReady) LayoutTools(PageWidth,0);
    }

    private readonly Button visualPartsButton = Button("", 225);
    private readonly Button transferButton = Button("", 224);

    private void StageTransfer()
    {
        var car = tuningCar.SelectedItem as GarageData.Owned;
        if (!Editable || car == null || !transferButton.Enabled) return;
        if (pendingTransfer != null) pendingTransfer = null;
        else
        {
            var transfer = new GarageData.Transfer(car);
            transfer.Apply(BuildPendingData());
            pendingTransfer = transfer;
        }
        DescribeTuning();
        MarkPageShotStale(4);
        UpdatePending();
        Message(UiText.Get(pendingTransfer == null ? "Taşıma hazırlığı geri alındı." :
            "Taşıma hazır. Alttan Yedekle ve kaydet'e bas."));
    }

    private void OpenVisualParts()
    {
        var target = tuningCar.SelectedItem as GarageData.Owned;
        if (!Editable || !GarageData.VisualParts.Supports(snapshot, target)) return;

        using (var dialog = new Form {
            Icon = Icon, ShowIcon = true, Text = UiText.Get("Pursuit Lab · Görsel parçalar"),
            ClientSize = new Size(640, 502), Font = Font, BackColor = Surface, ForeColor = TextColor,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false
        })
        {
            Put(dialog, Label(target.Name, TextColor, 17, true), 22, 16);
            Put(dialog, Wrapped(UiText.Get("Aynı model bir kaynak araç seç ve kopyalanacak parçaları işaretle."),
                Muted, 10, 590, 42), 22, 54);

            var selector = new ComboBox { AccessibleName = UiText.Get("Kaynak araç") };
            StyleCombo(selector, 594);
            Put(dialog, Label(UiText.Get("Kaynak araç"), TextColor, 10, true), 22, 104);
            Put(dialog, selector, 22, 131);
            var browse = Button(UiText.Get("Başka kayıt aç…"), 182);
            Put(dialog, browse, 434, 91);
            var sourceInfo = Wrapped("", Muted, 9, 594, 42);
            Put(dialog, sourceInfo, 22, 167);

            var choices = GarageData.VisualParts.Names.Select((name, index) => {
                string label = UiText.Get(name);
                var box = new CheckBox { AccessibleName = label, Size = new Size(19, 22) };
                var caption = Label(label, TextColor, 10);
                int x = 22 + (index % 3) * 200, y = 215 + (index / 3) * 34;
                Put(dialog, box, x, y);
                Put(dialog, caption, x + 21, y + 2);
                caption.Click += (s, e) => { if (box.Enabled) box.Checked = !box.Checked; };
                box.EnabledChanged += (s, e) => caption.ForeColor = box.Enabled ? TextColor : Muted;
                return box;
            }).ToArray();
            Put(dialog, Wrapped(UiText.Get("Hazırladığın parçaları ana ekranda inceleyip yedek alarak kaydedebilirsin."),
                Muted, 9, 590, 39), 22, 400);

            var prepare = Button(UiText.Get("Görsel parçaları hazırla"), 225);
            prepare.BackColor = Ink.Accent;
            prepare.ForeColor = Ink.OnAccent;
            prepare.FlatAppearance.MouseOverBackColor = Ink.AccentLit;
            prepare.DialogResult = DialogResult.OK;
            Put(dialog, prepare, 22, 450);
            var cancel = Button(UiText.Get("Vazgeç"), 120);
            cancel.DialogResult = DialogResult.Cancel;
            Put(dialog, cancel, 496, 450);
            if (pendingVisualParts.ContainsKey(target.Row))
            {
                var remove = Button(UiText.Get("Hazırlığı geri al"), 170);
                remove.DialogResult = DialogResult.No;
                Put(dialog, remove, 257, 450);
            }
            var difference = Label("", Muted, 9);
            Put(dialog, difference, 22, 368);
            dialog.AcceptButton = prepare;
            dialog.CancelButton = cancel;

            byte[] donor = snapshot;
            GarageData.VisualParts staged = null;
            Action update = () => {
                var car = selector.SelectedItem as GarageData.Owned;
                bool paintCompatible = car != null && GarageData.VisualParts.PaintCompatible(snapshot, donor);
                foreach (var box in choices) box.Enabled = car != null;
                choices[GarageData.VisualParts.PaintChoice].Enabled = paintCompatible;
                staged = car == null ? null :
                    GarageData.VisualParts.Prepare(snapshot, target, donor, car, choices.Select(box => box.Enabled && box.Checked).ToArray());
                prepare.Enabled = staged != null && staged.ChangedParts.Length > 0;
                difference.Text = staged != null && choices.Any(box => box.Enabled && box.Checked) && !prepare.Enabled ?
                    UiText.Get("Seçtiğin parçalar iki araçta da aynı.") : car != null && !paintCompatible ?
                        UiText.Get("Bu kaynakla boya eşleşmiyor. Diğer parçaları seçebilirsin.") : "";
            };
            Action<string> setSources = label => {
                selector.Items.Clear();
                selector.Items.AddRange(GarageData.VisualParts.Donors(snapshot, target, donor));
                selector.Enabled = selector.Items.Count > 0;
                sourceInfo.Text = selector.Enabled ? label : UiText.Get("Bu kayıtta uygun araç yok. Aynı modelin bulunduğu başka bir kayıt aç.");
                if (selector.Enabled) selector.SelectedIndex = 0;
                update();
            };
            selector.SelectedIndexChanged += (s, e) => update();
            foreach (var box in choices) box.CheckedChanged += (s, e) => update();
            browse.Click += (s, e) => {
                using (var picker = new OpenFileDialog { Title = UiText.Get("Kaynak kayıt dosyasını aç"),
                    CheckFileExists = true, Filter = UiText.Get("Tüm dosyalar") + "|*.*" })
                {
                    if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                    try
                    {
                        if (new FileInfo(picker.FileName).Length != SaveMoney.Size)
                            throw new InvalidDataException(UiText.Get("Kaynak dosya desteklenen kayıt boyutunda değil."));
                        byte[] candidate = File.ReadAllBytes(picker.FileName);
                        SaveMoney.Read(candidate);
                        donor = candidate;
                        setSources(Path.GetFileName(picker.FileName));
                    }
                    catch (Exception error)
                    {
                        if (!(error is IOException) && !(error is InvalidDataException) &&
                            !(error is UnauthorizedAccessException)) throw;
                        DarkMessage.Show(dialog, error.Message, dialog.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            setSources(UiText.Get("Açık kayıt"));
            FieldFrame.WrapAll(dialog);

            var result = dialog.ShowDialog(DialogOwner);
            if (result == DialogResult.No) pendingVisualParts.Remove(target.Row);
            else if (result == DialogResult.OK && staged != null) pendingVisualParts[target.Row] = staged;
            else return;
        }
        DescribeTuning();
        MarkPageShotStale(4);
        UpdatePending();
        Message(pendingVisualParts.ContainsKey(target.Row) ?
            UiText.Get("Görsel parçalar hazır. Alttan Yedekle ve kaydet'e bas.") :
            UiText.Get("Görsel parça hazırlığı geri alındı."));
    }

    private void RebuildTools()
    {
        var workshop=panels[4];
        var bonus=workshop.Controls.OfType<Button>().First(b=>b.Name=="bonusLibrary");
        workshop.Controls.Clear();
        Put(workshop,Label(UiText.Get("Aracını seç. Tarzını oluştur."),TextColor,22,true),8,24);
        Put(workshop,Label(UiText.Get("Takılı parçaları düzenle veya koleksiyonuna yeni bir araç ekle."),Muted,10),11,66);
        toolsTune=new EditorCard {Width=700,Height=170,BackColor=Background,Corner=10};
        Put(workshop,toolsTune,Space.Edge,123);
        Put(toolsTune,Label(UiText.Get("01 / Mevcut aracım"),Accent,15,true),20,18);
        Put(toolsTune,tuningCar,22,61); Put(toolsTune,tune,425,58);
        tuningSummary.MaximumSize=new Size(650,52); Put(toolsTune,tuningSummary,22,106);
        Format(partUnsaved,Ink.Warn,9,true); partUnsaved.Text=UiText.Get("KAYDEDİLMEDİ"); partUnsaved.Visible=false;
        Put(toolsTune,partUnsaved,240,24);
        string[] icons={"perf_tires","perf_brakes","perf_suspension","perf_transmission","perf_engine","perf_turbo","perf_nos"};
        for(int i=0;i<7;i++)
        {
            partIcons[i]=Art(icons[i],24); toolsTune.Controls.Add(partIcons[i]);
            partLabels[i]=Label(UiText.Get(GarageData.PartNames[i]),TextColor,10,true); toolsTune.Controls.Add(partLabels[i]);
            partValues[i]=Label("",Muted,10); toolsTune.Controls.Add(partValues[i]);
            partTracks[i]=new Panel{BackColor=Input,Height=6}; toolsTune.Controls.Add(partTracks[i]);
            partFills[i]=new Panel{BackColor=Ink.Accent,Height=6}; partTracks[i].Controls.Add(partFills[i]);
            partJunk[i]=Label("JUNKMAN",Ink.Good,8,true); toolsTune.Controls.Add(partJunk[i]);
        }
        BuildQuickTuning();
        visualPartsButton.Click+=(s,e)=>Run(OpenVisualParts);
        toolsTune.Controls.Add(visualPartsButton);
        transferButton.Click+=(s,e)=>Run(StageTransfer);
        toolsTune.Controls.Add(transferButton);
        toolsBuild=new EditorCard {Width=700,Height=220,BackColor=Background,Corner=10};
        Put(workshop,toolsBuild,Space.Edge,307);
        BuildGallery(toolsBuild);
        // Exporting belongs to the car on the left, next to its tuning button.
        exportBuild.Text=UiText.Get("Dışa aktar…"); exportBuild.Width=120; exportBuild.Height=tune.Height;
        Put(toolsTune,exportBuild,300,58);
        hints.SetToolTip(exportBuild,UiText.Get("Seçili aracın yapısını JSON dosyası olarak kaydet."));
        var files=panels[3];
        var fileButtons=files.Controls.OfType<Button>().ToArray();
        files.Controls.Clear(); files.AutoScroll=true;
        Put(files,Label(UiText.Get("Kayıtların güvende olsun."),TextColor,22,true),8,24);
        Put(files,Label(UiText.Get("Yedek oluştur, eski bir kayda dön veya dosyanın sağlığını kontrol et."),Muted,10),11,66);
        // Nine equal buttons gave a risky restore the same weight as a harmless backup.
        // They are now three named groups, safest first.
        string[][] groups={
            new[]{UiText.Get("Şimdi yedek al"),UiText.Get("Kopyayı dışa aktar…"),UiText.Get("Diskte göster")},
            new[]{UiText.Get("Yedek geçmişi…"),UiText.Get("Harici yedekten kurtar…"),UiText.Get("Aynı profile içe aktar…")},
            new[]{UiText.Get("Kayıt dosyası aç…"),SourceFolderAction,UiText.Get("Kayıt sağlığı / Checksums")}};
        string[] groupNames={UiText.Get("Yedekle"),UiText.Get("Geri yükle"),UiText.Get("Dosya ve denetim")};
        for(int g=0;g<3;g++)
        {
            var card=fileGroups[g]=new EditorCard{BackColor=Background,Corner=10};
            files.Controls.Add(card);
            Put(card,Label(groupNames[g],TextColor,13,true),Space.Inner,16);
            fileGroupButtons[g]=groups[g].Select(text=>fileButtons.First(b=>b.Text==text)).ToArray();
            foreach(var button in fileGroupButtons[g]) card.Controls.Add(button);
        }
        Put(fileGroups[1],Label(UiText.Get("Geri yüklemeden önce mevcut kayıt otomatik yedeklenir."),Ink.Warn,9),22,44);
        var primary=fileGroupButtons[0][0];
        primary.BackColor=Ink.Accent; primary.ForeColor=Ink.OnAccent; primary.FlatAppearance.MouseOverBackColor=Ink.AccentLit;
        fileActions=fileGroupButtons.SelectMany(group=>group).ToArray();

        fileListCard=new EditorCard{BackColor=Background,Corner=10};
        files.Controls.Add(fileListCard);
        Put(fileListCard,Label(UiText.Get("Son yedekler"),TextColor,13,true),Space.Inner,16);
        Put(fileListCard,Label(UiText.Get("Geri yüklemek için çift tıkla."),Muted,9),22,44);
        fileBackupList=new ListBox{BackColor=Input,ForeColor=TextColor,BorderStyle=BorderStyle.None,
            Font=Ink.Face(10,false),IntegralHeight=false,ItemHeight=24,DrawMode=DrawMode.OwnerDrawFixed};
        fileBackupList.DrawItem+=(s,e)=>{
            if(e.Index<0) return;
            bool selected=(e.State&DrawItemState.Selected)!=0&&fileBackupPaths.Length>0;
            using(var fill=new SolidBrush(selected?Ink.AccentDim:Input)) e.Graphics.FillRectangle(fill,e.Bounds);
            TextRenderer.DrawText(e.Graphics,fileBackupList.Items[e.Index].ToString(),fileBackupList.Font,
                Rectangle.Inflate(e.Bounds,-8,0),fileBackupPaths.Length==0?Muted:TextColor,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        };
        fileBackupList.DoubleClick+=(s,e)=>{
            int index=fileBackupList.SelectedIndex;
            if(!Restorable||index<0||index>=fileBackupPaths.Length) return;
            string path=fileBackupPaths[index];
            Run(()=>RestoreFrom(path));
        };
        Put(fileListCard,fileBackupList,Space.Inner,72);
        fileNote=Label(ReloadGameHint+UiText.Get(" Checksum onarımı yeni bir kopya oluşturur; bozulmuş kariyer verisinin kurtarılması anlamına gelmez."),Muted,9);
        fileListCard.Controls.Add(fileNote);
    }

    private readonly EditorCard[] fileGroups=new EditorCard[3];
    private readonly Button[][] fileGroupButtons=new Button[3][];
    private EditorCard fileListCard;
    private ListBox fileBackupList;
    private string[] fileBackupPaths=new string[0];

    private void RefreshBackupList()
    {
        if(fileBackupList==null) return;
        fileBackupPaths=Selected==null?new string[0]:Backups().Take(8).ToArray();
        fileBackupList.BeginUpdate();
        fileBackupList.Items.Clear();
        if(fileBackupPaths.Length==0) fileBackupList.Items.Add(UiText.Get("Henüz yedek yok."));
        else foreach(var path in fileBackupPaths) fileBackupList.Items.Add(BackupCaption(path));
        fileBackupList.EndUpdate();
    }

    // Backup page: three action groups stacked on the left, the recent-backup list on
    // the right when the window is wide enough, below the groups when it is not.
    private void LayoutFiles(int width,int pageHeight)
    {
        if(fileListCard==null) return;
        var page=panels[3];
        Motion.Finish(page);
        var scroll=page.AutoScrollPosition;
        int left=Space.Edge+scroll.X, top=130+scroll.Y;
        int content=width-2*Space.Edge-SystemInformation.VerticalScrollBarWidth;
        bool side=content>=1280;
        int listWidth=side?380:content;
        int groupsWidth=side?content-listWidth-Space.Gap:content;
        int y=top;
        for(int g=0;g<3;g++)
        {
            var card=fileGroups[g];
            card.Width=groupsWidth;
            var cells=Arrange.Grid(3,Space.Inner,g==1?72:54,groupsWidth-2*Space.Inner,220,48,Space.Row);
            for(int i=0;i<3;i++) fileGroupButtons[g][i].Bounds=cells[i];
            card.FitHeight();
            card.Location=new Point(left,y);
            y=card.Bottom+Space.Gap;
        }
        int groupsBottom=y-Space.Gap;
        int inner=listWidth-2*Space.Inner;
        fileNote.MaximumSize=new Size(inner,0);
        // Beside the groups the list fills their height; below them it shows all eight rows.
        int listHeight=side?Math.Max(8*24,groupsBottom-top-72-fileNote.Height-3*Space.Inner):8*24;
        fileBackupList.SetBounds(Space.Inner,72,inner,listHeight);
        fileNote.Location=new Point(22,fileBackupList.Bottom+Space.Row);
        fileListCard.Width=listWidth;
        fileListCard.FitHeight();
        fileListCard.Location=side?new Point(left+groupsWidth+Space.Gap,top):new Point(left,groupsBottom+Space.Gap);
        page.AutoScrollMargin=new Size(0,Space.Page);
    }

    private void RebuildHome()
    {
        panels[5].Controls.Clear(); panels[5].AutoScroll=true;
        Put(panels[5],Label(UiText.Get("Kariyerin. Kontrol sende."),TextColor,22,true),8,24);
        Put(panels[5],Label(UiText.Get("Bir bölüm seç, değişiklikleri hazırla ve kaydetmeden önce gözden geçir."),Muted,10),11,66);
        // Career dossier banner first; the player name and total bounty live in it.
        homeHero=new CareerHero {Height=244};
        panels[5].Controls.Add(homeHero);
        string[] labels={"OYUNCU",UiText.Get("BAKİYE"),UiText.Get("TOPLAM ARANMA"),UiText.Get("KAÇIŞ"),UiText.Get("YAKALANMA"),UiText.Get("KARİYER ARAÇLARI"),"PINK SLIP",UiText.Get("ARABALARIM")};
        string[] icons={null,"pol_money",null,"pursuit_duration","pol_jail","nav_career","pink_slip","nav_garage"};
        for(int i=0;i<8;i++)
        {
            // Compact plates: game icon, label, figure. Name and bounty are in the banner,
            // so their plates stay hidden (the labels still need a parent).
            var card=homeStats[i]=new EditorCard {BackColor=Background,Height=72,Width=200,Corner=10};
            panels[5].Controls.Add(card);
            card.Visible=i!=0&&i!=2;
            if(icons[i]!=null)
            {
                const int iconSize=36;
                var art=GameIcons.Slot(icons[i],iconSize,30);
                if(art!=null)
                {
                    var icon=new PictureBox {Image=art,SizeMode=PictureBoxSizeMode.CenterImage,
                        Size=new Size(iconSize,iconSize),BackColor=Color.Transparent};
                    icon.Disposed+=(s,e)=>art.Dispose();
                    Put(card,icon,14,(card.Height-iconSize)/2);
                }
            }
            Put(card,Label(labels[i],Muted,8,true),58,13);
            profileStats[i].Font=Ink.Face(15,true);
            Put(card,profileStats[i],56,32);
            // The balance is the figure people come here to change, so it carries the
            // accent strip. Everything else stays neutral.
            if(i==1) card.Edge=Ink.Accent;
        }
        homeMoney.BackColor=Background; homeMoney.Corner=10;
        panels[5].Controls.Add(homeMoney);
        Put(homeMoney,Label(UiText.Get("Profil ve bakiye"),TextColor,14,true),Space.Inner,18);
        Put(homeMoney,Label(UiText.Get("Oyunda görünen parayı ve profil adını düzenle."),Muted,10),22,47);
        Put(homeMoney,amount,24,92); Format(moneyNow,Muted,9); Put(homeMoney,moneyNow,24,128);
        Arrange.Row(250,87,10,presets.Cast<Control>().ToArray());
        foreach(var preset in presets) homeMoney.Controls.Add(preset);

        HomeCard(homePending,UiText.Get("Bekleyen değişiklikler"));
        homePendingText.AutoSize=true; homePendingText.Font=Ink.Face(10,false);
        Put(homePending,homePendingText,22,52);

        HomeCard(homeCar,UiText.Get("Aktif araç"));
        homeCarName.AutoSize=false; homeCarName.AutoEllipsis=true; homeCarName.Height=32;
        homeCarName.Font=Ink.Face(16,true); homeCarName.ForeColor=TextColor;
        Put(homeCar,homeCarName,20,54);
        homeCarDetail.AutoSize=true; homeCarDetail.Font=Ink.Face(10,false); homeCarDetail.ForeColor=Muted;
        Put(homeCar,homeCarDetail,22,90);

        HomeCard(homeBackups,UiText.Get("Son yedekler"));
        homeBackupsText.AutoSize=true; homeBackupsText.Font=Ink.Face(10,false);
        Put(homeBackups,homeBackupsText,22,52);
        homeHistory=Button(UiText.Get("Yedek geçmişi…"),160);
        homeHistory.Click+=(s,e)=>Run(ShowBackups);
        homeBackups.Controls.Add(homeHistory);
    }

    private void HomeCard(EditorCard card,string title)
    {
        card.BackColor=Background; card.Corner=10;
        panels[5].Controls.Add(card);
        Put(card,Label(title,TextColor,14,true),Space.Inner,18);
    }

    // Fills the overview cards from data the window already holds. Runs after every
    // pending-change update, so it reads nothing from disk except the cached backup list.
    private readonly Panel readOnlyStrip=new Panel();
    private readonly Label readOnlyText=new Label();
    private Button readOnlySwitch;

    // Online and unreadable saves cannot be edited. Say so above the page, and offer
    // the newest single-player save, instead of leaving the controls grey with no reason.
    private void RefreshReadOnlyStrip()
    {
        bool show=Selected!=null&&!busy&&(Selected.Mode=="Çevrimiçi"||snapshot==null);
        readOnlyText.Text=snapshot==null?UiText.Get("Bu kayıt okunamadı; yalnızca dışa aktarılabilir."):
            UiText.Get("Bu kayıt çevrimiçi; yalnızca görüntülenir ve dışa aktarılabilir.");
        readOnlySwitch.Visible=profiles.Items.Cast<SaveRecord>().Any(record=>record.Mode!="Çevrimiçi");
        if(Arrange.IsShown(readOnlyStrip)==show) return;
        readOnlyStrip.Visible=show;
        LayoutRedesign();
    }

    private void RefreshHomeCards()
    {
        if(!redesignReady) return;
        RefreshReadOnlyStrip();
        RefreshCurrentTags();
        RefreshGalleryState();
        RefreshProfileTags();
        MarkPageShotsStale();
        var health=IntegrityState(integrity);
        for(int i=0;i<4;i++) integrityChips[i].State=health[i];
        RefreshHealthBadge(health);
        var lines=PendingChangeLines();
        homePendingText.ForeColor=lines.Count==0?Muted:TextColor;
        homePendingText.Text=lines.Count==0?UiText.Get("Henüz hazırlanmış değişiklik yok."):
            string.Join(Environment.NewLine,lines.Take(6).ToArray())+
            (lines.Count>6?Environment.NewLine+"+"+(lines.Count-6)+UiText.Get(" değişiklik daha"):"");

        bool hasCar=snapshot!=null&&activeSlot.HasValue&&garageSlots.Any(at=>snapshot[at]==activeSlot.Value);
        homeCar.Visible=hasCar;
        if(hasCar)
        {
            int at=garageSlots.First(offset=>snapshot[offset]==activeSlot.Value);
            var car=ownedCars.FirstOrDefault(item=>item.Slot==activeSlot.Value);
            homeCarName.Text=car==null?UiText.Get("Kariyer aracı"):car.Name;
            homeCarDetail.Text=UiText.Get("Yuva ")+(activeSlot.Value+1)+"   ·   Heat "+HeatText(snapshot,at)+
                "   ·   Bounty "+BitConverter.ToUInt32(snapshot,at+0x10).ToString("N0",UiCulture)+
                UiText.Get("   ·   Haciz ")+snapshot[at+3]+" / "+snapshot[at+2];
        }

        RefreshHero();
        RefreshPoliceShortcuts();

        var backups=Selected==null?new string[0]:Backups();
        homeBackupsText.ForeColor=backups.Length==0?Muted:TextColor;
        homeBackupsText.Text=backups.Length==0?UiText.Get("Henüz yedek yok."):
            string.Join(Environment.NewLine,backups.Take(3).Select(BackupCaption).ToArray());
        homeHistory.Enabled=Restorable&&backups.Length>0;
        RefreshBackupList();
        LayoutHome(PageWidth);
    }

    // Fills the career dossier banner. Shares the Blacklist page's parsed progress, so
    // the save is read once per snapshot whichever page asks first.
    private byte[] heroSource;

    private void RefreshHero()
    {
        if(homeHero==null) return;
        bool fresh=heroSource!=snapshot;
        heroSource=snapshot;
        if(snapshot==null)
        {
            homeHero.Show(Selected==null?UiText.Get("Kayıt seçilmedi"):Selected.Name,0,
                Selected==null?UiText.Get("Bir kayıt seç; kariyerin burada özetlenir."):UiText.Get("Bu kayıt okunamadı."),"",0,new CareerHero.Meter[0],false);
            return;
        }
        if(progress==null||progressSource!=snapshot) { progressSource=snapshot; progress=BlacklistProgress.Read(snapshot); }
        int rank=progress.Current;
        string alias=SaveProfile.ReadAlias(snapshot);
        if(string.IsNullOrEmpty(alias)) alias=Selected==null?"":Selected.Name;
        string line=rank==0?UiText.Get("Kariyer bilgisi okunamadı."):progress.Endgame?UiText.Get("BLACKLIST TAMAMLANDI  ·  #1 Razor yenildi"):
            "BLACKLIST #"+rank+"  ·  "+Rivals[rank].ToUpperInvariant()+UiText.Get("  ·  SIRADAKİ RAKİP");
        var meters=new System.Collections.Generic.List<CareerHero.Meter>();
        if(rank>0)
        {
            int needWins=BlacklistProgress.RequiredWins[rank], needGoals=BlacklistProgress.RequiredGoals[rank];
            long needBounty=BlacklistProgress.RequiredBounty[rank];
            int wins=progress.Races==null?-1:progress.Races.Count(e=>e.Rank==rank&&e.Done&&!e.Boss);
            int goals=progress.Goals==null?-1:progress.Goals.Count(e=>e.Rank==rank&&e.Done);
            meters.Add(new CareerHero.Meter {Label=UiText.Get("YARIŞ ZAFERİ"),Segments=needWins,
                Value=wins<0?"—":Math.Min(wins,needWins)+" / "+needWins,Fill=wins<0?0:Math.Min(1f,wins/(float)needWins),Met=wins>=needWins});
            meters.Add(new CareerHero.Meter {Label=UiText.Get("POLİS HEDEFİ"),Segments=needGoals,
                Value=goals<0?"—":Math.Min(goals,needGoals)+" / "+needGoals,Fill=goals<0?0:Math.Min(1f,goals/(float)needGoals),Met=goals>=needGoals});
            meters.Add(new CareerHero.Meter {Label=UiText.Get("BOUNTY  ·  HEDEF ")+ShortNumber(needBounty),
                Value=progress.Bounty.ToString("N0",UiCulture),Fill=Math.Min(1f,progress.Bounty/(float)needBounty),Met=progress.Bounty>=needBounty});
        }
        float heatLevel=0; string carName="";
        if(activeSlot.HasValue&&garageSlots.Any(at=>snapshot[at]==activeSlot.Value))
        {
            int at=garageSlots.First(offset=>snapshot[offset]==activeSlot.Value);
            float raw=BitConverter.ToSingle(snapshot,at+0x0C);
            heatLevel=float.IsNaN(raw)||float.IsInfinity(raw)?0:Math.Max(1,Math.Min(5,raw));
            var car=ownedCars.FirstOrDefault(item=>item.Slot==activeSlot.Value);
            carName=car==null?UiText.Get("Kariyer aracı"):car.Name;
        }
        homeHero.Show(alias,rank,line,carName,heatLevel,meters.ToArray(),fresh);
    }

    private static string ShortNumber(long value)
    {
        if(value>=1000000) return (value/1000000.0).ToString("0.##",UiCulture)+" Mn";
        if(value>=1000) return (value/1000.0).ToString("0.#",UiCulture)+" B";
        return value.ToString(UiCulture);
    }
    private static string BackupCaption(string path)
    {
        return File.GetLastWriteTime(path).ToString("dd.MM.yyyy  HH:mm",UiCulture)+
            (path.EndsWith(".damaged",StringComparison.OrdinalIgnoreCase)?UiText.Get("   ·   hasarlı kopya"):"");
    }

    // Overview: stat tiles in two rows of four, then [balance | pending] and
    // [active car | backups]. Every card is as tall as its content.
    private void LayoutHome(int width)
    {
        var page=panels[5];
        // An entrance animation remembers each card's Left and keeps writing it; laying
        // out underneath it would leave new widths at old positions.
        Motion.Finish(page);
        var scroll=page.AutoScrollPosition;   // children are placed relative to the scrolled view
        int left=Space.Edge+scroll.X;
        int content=width-2*Space.Edge-SystemInformation.VerticalScrollBarWidth;
        int top=119+scroll.Y;
        homeHero.SetBounds(left,top,content,homeHero.Height);
        top=homeHero.Bottom+Space.Row;
        // Six plates in one row when there is room, otherwise three per row.
        var plates=new[]{1,3,4,5,6,7}.Select(i=>homeStats[i]).ToArray();
        var cells=Arrange.Grid(6,left,top,content,content>=1050?150:Math.Max(150,(content-2*Space.Row)/3),72,Space.Row);
        for(int i=0;i<plates.Length;i++) plates[i].Bounds=cells[i];
        top=Arrange.Bottom(cells)+Space.Row;
        top=LayoutPair(homeMoney,homePending,left,top-Space.Row+Space.Gap,content)+Space.Gap;
        top=LayoutPair(homeCar,homeBackups,left,top,content);
        page.AutoScrollMargin=new Size(0,Space.Page);
    }

    // Two cards side by side when there is room, stacked when there is not. Side by
    // side they share the taller one's height so the row ends on one line.
    private int LayoutPair(EditorCard a,EditorCard b,int left,int top,int content)
    {
        bool aShown=Arrange.IsShown(a);
        var cells=aShown?Arrange.Grid(2,left,top,content,520,1,Space.Gap):new Rectangle[0];
        int aWidth=aShown?cells[0].Width:0, bWidth=aShown?cells[1].Width:content;
        if(aShown) { a.Width=aWidth; FitCard(a); }
        b.Width=bWidth; FitCard(b);
        if(!aShown) { b.SetBounds(left,top,bWidth,b.Height); return b.Bottom; }
        if(cells[1].Top==cells[0].Top)
        {
            int height=Math.Max(a.Height,b.Height);
            a.SetBounds(cells[0].X,top,aWidth,height);
            b.SetBounds(cells[1].X,top,bWidth,height);
            return top+height;
        }
        a.SetBounds(left,top,content,a.Height);
        b.SetBounds(left,a.Bottom+Space.Gap,content,b.Height);
        return b.Bottom;
    }

    // Sizes the text inside an overview card to its width, then fits the card.
    private void FitCard(EditorCard card)
    {
        int inner=card.Width-2*Space.Inner;
        foreach(Control child in card.Controls)
        {
            var label=child as Label;
            if(label!=null&&label.AutoSize) label.MaximumSize=new Size(inner,0);
        }
        if(card==homeCar) homeCarName.Width=inner;
        if(card==homeMoney)
        {
            // Presets sit beside the amount when the card is wide enough, under it when not.
            int need=250+presets.Sum(p=>p.Width+10)-10;
            bool beside=need<=card.Width-Space.Inner;
            Arrange.Row(beside?250:24,beside?87:150,10,presets.Cast<Control>().ToArray());
            LayoutAliasRow();
        }
        if(card==homeBackups) homeHistory.Location=new Point(Space.Inner,homeBackupsText.Bottom+Space.Row);
        card.FitHeight();
    }

    private void LayoutRedesign()
    {
        if(!redesignReady) return;
        if(WindowState==FormWindowState.Minimized||ClientSize.Height<1) return;
        laidOutSize=ClientSize;
        int width=PageWidth, height=ClientSize.Height, left=ContentLeft;
        // Header: brand on the left; from the right edge the health badges, refresh,
        // open and the save picker, with the tracking state and motion switch under it.
        newSession.SetBounds(left,8,width,60);
        brandRule.Location=new Point(newBrand.Right+16,17);
        sourceButton.SetBounds(hostedWindow==null?brandRule.Right+14:0,5,sourceButton.Width,32);
        bool narrow=width<1300;
        int x=width;
        // Right end of the header row: settings gear, then the one save-health indicator.
        if(settingsButton!=null) { settingsButton.SetBounds(x-settingsButton.Width,5,settingsButton.Width,32); x=settingsButton.Left-8; }
        if(healthBadge!=null&&PursuitSettings.HealthChips) { int badge=narrow?132:150; healthBadge.SetBounds(x-badge,5,badge,32); x=healthBadge.Left-8; }
        x-=4;
        refresh.Text=narrow?UiText.Get("Yenile"):WindowsMode?UiText.Get("Kayıtları yenile"):UiText.Get("Profilleri yenile"); refresh.Width=narrow?90:150;
        refresh.SetBounds(x-refresh.Width,5,refresh.Width,32); x=refresh.Left-8;
        var open=(Button)newSession.Tag; open.Visible=!narrow||WindowsMode;
        if(!narrow||WindowsMode)
        {
            int openWidth=narrow?104:110;
            open.SetBounds(x-openWidth,5,openWidth,32);
            x=open.Left-10;
        }
        int pickerLeft=hostedWindow!=null?sourceButton.Right+12:Math.Max(sourceButton.Right+16,x-560);
        // Centred on the 32 px button row (the combo box is a few pixels shorter).
        FieldFrame.SetOuter(profiles,new Rectangle(pickerLeft,5,Math.Max(200,x-pickerLeft),32));
        live.Location=new Point(pickerLeft+2,40);
        // Tabs: six equal cells with 8 px gaps; the last tab ends on the same right edge
        // as the header row and the footer.
        newNavigation.SetBounds(left,78,width,47);
        for(int i=0;i<6;i++)
        {
            var tab=tabs[NavOrder[i]];
            int cellLeft=i*(width+8)/6, cellRight=(i+1)*(width+8)/6-8;
            tab.SetBounds(cellLeft,0,cellRight-cellLeft,44);
        }
        PositionTabUnderline();
        if (wheelScroll != null) wheelScroll.Cancel();
        // A resize must not land on top of a running entrance animation.
        foreach(var page in panels) Motion.Finish(page);
        pageReveal.Stop();
        MarkPageShotsStale();
        // The read-only strip, when shown, sits under the tabs and pushes the pages
        // down by its height.
        int top=134;
        int strip=Arrange.IsShown(readOnlyStrip)?36+8:0;
        if(strip>0)
        {
            readOnlyStrip.SetBounds(left,top,width,36);
            readOnlySwitch.SetBounds(width-226,3,210,30);
            readOnlyText.Location=new Point(16,9);
        }
        int pageHeight=Math.Max(330,height-top-strip-78);
        // Resize and reflow the workshop in one layout pass. Intermediate card
        // bounds otherwise briefly overflow when crossing the two-column breakpoint.
        var workshop = panels[4];
        workshop.SuspendLayout();
        try
        {
            foreach(var page in panels) page.SetBounds(left,top+strip,width,pageHeight);
            LayoutTools(width,pageHeight);
        }
        finally { workshop.ResumeLayout(true); }
        // Same size and place as the Underground 2 footer: 58 px, 10 px off the bottom.
        studioFooter.SetBounds(left,height-68,width,58);
        LayoutBlacklistFooter();

        LayoutHome(width);
        LayoutFiles(width,pageHeight);
        LayoutBlacklist(); LayoutRewards();
    }
}
