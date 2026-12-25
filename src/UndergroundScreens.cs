using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private readonly Panel[] sections = new Panel[6];
    private readonly Button[] navigation = new Button[6];
    private readonly List<CarTemplate> carLibrary = new List<CarTemplate>();
    private readonly string[] stageNames={"Giriş","Aşama 1","Aşama 2","Aşama 3","Aşama 4","Aşama 5","Kariyer sonrası"};
    private readonly ComboBox visualTarget=new ComboBox(), visualSource=new ComboBox(),
        dynoTarget=new ComboBox(), dynoSetup=new ComboBox(), stagePicker=new ComboBox();
    private readonly Label profileName=new Label(), overviewContext=new Label(), profileGarage=new Label(), profileStage=new Label(), profileIntegrity=new Label(), visualNote=new Label(), dynoNote=new Label(), careerCurrent=new Label();
    private readonly CheckBox[] visualChecks=new CheckBox[UndergroundSave.VisualGroups.Length];
    private readonly NumericUpDown[,] curveValues=new NumericUpDown[2,9];
    private readonly TextBox carSearch=new TextBox();
    private readonly ListBox carList=new ListBox();
    private Button unlockParts, manualVisual;
    private Button addCarsBatch,compareDyno;
    private Button addCar, copyVisual, importVisual, stageCareer, resetCurve, advancedDyno;
    private CurvePlot plot;
    private Label ecuLabel,turboLabel;
    private readonly List<VisualSource> externalVisualSources=new List<VisualSource>();
    private bool updatingSections;
    private int activeSection;
    private readonly Label[] overviewMetrics=new Label[5];
    private Panel navigationUnderline;
    private static readonly int[] NavigationOrder={0,4,1,2,3,5};

    private sealed class VisualSource
    {
        internal UndergroundSave Save;
        internal int Slot;
        internal string Label;
        public override string ToString() { return Label; }
    }

    private void BuildNavigation(Panel header, Panel body)
    {
        string[] names={"Genel bakış","Garaj","Araç atölyesi","Dyno","Kariyer","Mesajlar"};
        var bar=new Panel { Left=16, Top=72, Height=47, Width=ClientSize.Width-32,
            Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right };
        workspaceNavigation=bar;
        header.Controls.Add(bar);
        string[] icons={"nav_profile","nav_garage","cat_visual","nav_tuning","nav_career","mail"};
        for(int i=0;i<names.Length;i++)
        {
            int index=i;
            var button=navigation[i]=ActionButton(names[i],124,()=>SelectSection(index));
            button.Font=Ink.Face(11,false);
            GiveIcon(button,icons[i],29);
            bar.Controls.Add(button);
            var page=sections[i]=new Panel { Dock=DockStyle.Fill, BackColor=Canvas, AutoScroll=true, Padding=new Padding(0,0,10,8) };
            body.Controls.Add(page);
        }
        // Same page transition as Most Wanted: old page cross-fades into the new one
        // and its cards rise into place one after another.
        sectionReveal=new RevealOverlay{Visible=false};
        body.Controls.Add(sectionReveal);
        InitializeSectionShots();
        navigationUnderline=new Panel{Height=3,BackColor=Blue};
        bar.Controls.Add(navigationUnderline);
        navigationUnderline.BringToFront();
        bar.SizeChanged+=(s,e)=>LayoutNavigation();
        bar.VisibleChanged+=(s,e)=>{if(!bar.Visible)LayoutNavigation();};
        navigationUnderline.Disposed+=(s,e)=>Motion.Cancel(navigationUnderline);
        LayoutNavigation();
        SelectSection(0);
    }

    private RevealOverlay sectionReveal;

    private void SelectSection(int index)
    {
        bool changed=activeSection!=index;
        MotionTrace.Mark("select "+index);
        var outgoing=sections[activeSection];
        bool animate=changed&&working!=null&&sectionReveal!=null&&StudioMotion.Enabled&&Visible&&outgoing!=null&&(outgoing.Visible||sectionReveal.Visible);
        if(animate)animate=sectionReveal.CaptureOutgoing(outgoing);
        else if(sectionReveal!=null)sectionReveal.Stop();
        activeSection=index;
        if(wheelScroll!=null)wheelScroll.Cancel();
        for(int i=0;i<sections.Length;i++)
        {
            bool selected=i==index;
            sections[i].Visible=selected&&working!=null;
            Color want=selected?AccentDim:Card;
            // Tabs cross-fade their fill, as in Most Wanted.
            if(changed&&StudioMotion.Enabled&&navigation[i].BackColor!=want)
                Motion.Tint(navigation[i],navigation[i],navigation[i].BackColor,want,190);
            else{Motion.Finish(navigation[i]);navigation[i].BackColor=want;}
            navigation[i].Invalidate();
        }
        LayoutNavigation(changed&&working!=null&&workspaceNavigation.Visible);
        var page=sections[index];
        page.BringToFront();
        page.PerformLayout();
        if(emptyWorkspace!=null&&working==null)emptyWorkspace.BringToFront();
        if(animate)PlaySection(page);
    }

    // Hands the new page's picture to the cross-fade: the one prepared while the app was
    // idle when it is still current, otherwise one taken now (40-170 ms, felt as a hitch
    // before anything moved).
    private void PlaySection(Panel page)
    {
        page.AutoScrollPosition=Point.Empty;
        int index=Array.IndexOf(sections,page);
        var ready=index>=0?sectionShots[index]:null;
        if(ready!=null&&ready.Size==page.Size)
        {
            MotionTrace.Mark("page ready");
            sectionReveal.Play(page,shown=>shown==sections[activeSection]&&working!=null,ready);
            return;
        }
        if(MotionTrace.On)MotionTrace.Mark("no ready picture: "+(ready==null?"none":ready.Size+" vs "+page.Size));
        Bitmap picture=null;
        try
        {
            picture=new Bitmap(page.Width,page.Height);
            page.DrawToBitmap(picture,new Rectangle(Point.Empty,page.Size));
            MotionTrace.Mark("page pictured");
            sectionReveal.Play(page,shown=>shown==sections[activeSection]&&working!=null,picture);
        }
        catch(Exception){sectionReveal.Stop();page.Visible=working!=null;}
        finally{if(picture!=null)picture.Dispose();}
    }

    // --- Pictures of the pages that are not on screen, prepared while idle ----------
    private readonly Bitmap[] sectionShots=new Bitmap[6];
    private Timer sectionShotTimer;
    private DateTime sectionsChangedAt=DateTime.MinValue;

    private void InitializeSectionShots()
    {
        sectionShotTimer=new Timer{Interval=150};
        sectionShotTimer.Tick+=(s,e)=>TakeNextSectionShot();
        sectionShotTimer.Start();
        // The page area also changes height without the window resizing (header and
        // footer settling); any change of it makes the pictures the wrong size.
        if(sectionReveal.Parent!=null)sectionReveal.Parent.SizeChanged+=(s,e)=>MarkSectionShotsStale();
        Disposed+=(s,e)=>{sectionShotTimer.Dispose();MarkSectionShotsStale();};
    }

    // Any change of data or size makes every picture out of date.
    private void MarkSectionShotsStale()
    {
        if(MotionTrace.On)MotionTrace.Mark("stale by "+new System.Diagnostics.StackTrace(1,false).GetFrame(0).GetMethod().Name+" < "+new System.Diagnostics.StackTrace(2,false).GetFrame(0).GetMethod().Name);
        for(int i=0;i<sectionShots.Length;i++)
            if(sectionShots[i]!=null){sectionShots[i].Dispose();sectionShots[i]=null;}
        sectionsChangedAt=DateTime.UtcNow;
    }

    // One page per tick, only when nothing moves, no button is held and the last change
    // is at least 350 ms old. The page is shown behind the open one for the capture
    // (a hidden control draws only its background), so nothing changes on screen.
    private void TakeNextSectionShot()
    {
        if(working==null||!StudioMotion.Enabled||!Visible||WindowState==FormWindowState.Minimized||
            !editor.Visible||Motion.Busy||MouseButtons!=MouseButtons.None||sectionReveal.Visible)return;
        if((DateTime.UtcNow-sectionsChangedAt).TotalMilliseconds<350)return;
        for(int i=0;i<sections.Length;i++)
        {
            if(i==activeSection||sectionShots[i]!=null)continue;
            var page=sections[i];
            if(page.Width<1||page.Height<1)return;
            // Photographed at exactly the open page's place and size (a hidden docked
            // page keeps an old size, and docking it again at the back of the stack
            // gave it a few pixels more than the open page has).
            var open=sections[activeSection].Bounds;
            if(open.Width<1||open.Height<1)return;
            var shot=new Bitmap(open.Width,open.Height);
            var parent=page.Parent;
            if(parent!=null)parent.SuspendLayout();
            try
            {
                page.Dock=DockStyle.None;
                page.Bounds=open;
                page.SendToBack();
                page.Visible=true;
                page.AutoScrollPosition=Point.Empty;
                page.DrawToBitmap(shot,new Rectangle(Point.Empty,open.Size));
            }
            catch(Exception){shot.Dispose();shot=null;}
            finally
            {
                page.Visible=i==activeSection;
                page.Dock=DockStyle.Fill;
                if(parent!=null)parent.ResumeLayout(false);
            }
            if(shot==null)return;
            sectionShots[i]=shot;
            MotionTrace.Mark("shot "+i);
            return;
        }
    }

    private void LayoutNavigation(bool animate=false)
    {
        if(navigationUnderline==null||navigationUnderline.IsDisposed)return;
        Motion.Cancel(navigationUnderline);
        int startLeft=navigationUnderline.Left,startWidth=navigationUnderline.Width;
        int width=workspaceNavigation.ClientSize.Width;
        for(int i=0;i<navigation.Length;i++)
        {
            int left=i*width/navigation.Length;
            int right=(i+1)*width/navigation.Length-(i==navigation.Length-1?0:8);
            var button=navigation[NavigationOrder[i]];
            button.Font=Ink.Face(right-left<155?10:11,false);
            button.SetBounds(left,0,Math.Max(0,right-left),44);
        }
        var selected=navigation[activeSection];
        navigationUnderline.BackColor=Blue;
        int targetLeft=selected.Left+1,targetWidth=Math.Max(0,selected.Width-2);
        navigationUnderline.BringToFront();
        Motion.Run(navigationUnderline,animate?220:0,Motion.OutCubic,progress=>{
            if(navigationUnderline.IsDisposed)return;
            if(!StudioMotion.Enabled)progress=1f;
            int left=startLeft+(int)Math.Round((targetLeft-startLeft)*progress);
            int indicatorWidth=startWidth+(int)Math.Round((targetWidth-startWidth)*progress);
            navigationUnderline.SetBounds(left,44,indicatorWidth,3);
        });
    }

    private string ModelName(uint model)
    {
        string name;
        return models.TryGetValue(model,out name)?name:"Araç "+model.ToString("X8");
    }

    // Page titles in the Most Wanted style: a large title and a muted line under it,
    // content starting at the same height on every page.
    private const int PageContentTop=112;
    private static readonly string[][] PageTitles={
        new[]{"Bayview'de sıra sende.","Profilini, paranı ve kariyer durumunu tek bakışta gör."},
        new[]{"Garaj","Bir yuva seç; araç ekle, değiştir veya performansını düzenle."},
        new[]{"Aracını seç. Tarzını oluştur.","Parçaları tek tek seç veya aynı modeldeki başka bir araçtan aktar."},
        new[]{"Dyno","ECU, turbo ve sürüş ayarlarını yarış türüne göre düzenle."},
        new[]{"Kariyer","Aşamanı seç; yarışları, fotoğraf hedeflerini ve dükkânları tamamla."},
        new[]{"Mesajlar","Oyundaki SMS kutusunu gör ve mesajları okundu olarak işaretle."}};

    // Moves the page's content down to PageContentTop (when it was built higher up)
    // and puts the title above it.
    private Label AddPageTitle(Panel page,int section)
    {
        var content=page.Controls.Cast<Control>().Where(child=>child.Dock==DockStyle.None).ToArray();
        if(content.Length>0)
        {
            int shift=PageContentTop-content.Min(child=>child.Top);
            if(shift>0)foreach(var child in content)child.Top+=shift;
        }
        Put(page,Caption(PageTitles[section][0],TextColor,Ink.Face(22,true)),24,24);
        var line=Caption(PageTitles[section][1],Muted,Ink.Face(10,false));
        Put(page,line,27,66);
        return line;
    }

    private string StageName(uint value) { return value<stageNames.Length?stageNames[value]:"Bilinmeyen aşama ("+value+")"; }

    private void BuildProfileSummary(Panel page,Panel profile)
    {
        var subtitle=AddPageTitle(page,0);
        var hero=new EditorCard{Height=150,BackColor=Ink.Mix(Ink.Surface,Blue,0.11f),
            GradientEnd=Card,Lane=Ink.Alpha(Blue,0.09f),Corner=10};
        Put(page,hero,24,PageContentTop);
        var badge=Caption("KARİYER DOSYASI",Ink.OnAccent,Ink.Face(8,true));
        badge.BackColor=Blue;
        badge.Padding=new Padding(8,2,8,2);
        Put(hero,badge,22,16);
        profileName.Font=Ink.Display(30);
        profileName.ForeColor=TextColor;
        profileName.BackColor=Color.Transparent;
        profileName.Size=new Size(430,54);
        profileName.AutoEllipsis=true;
        profileName.AutoSize=false;
        Put(hero,profileName,19,43);
        overviewContext.AutoSize=false;
        overviewContext.AutoEllipsis=true;
        overviewContext.Height=24;
        overviewContext.ForeColor=AccentText;
        overviewContext.BackColor=Color.Transparent;
        Put(hero,overviewContext,22,109);
        var tiles=new EditorCard[overviewMetrics.Length];
        string[] names={"BAKİYE","GARAJ","AŞAMA","YARIŞLAR","OKUNMAMIŞ SMS"};
        string[] icons={"nav_profile","nav_garage","nav_career","sprint","mail"};
        for(int i=0;i<tiles.Length;i++)
        {
            tiles[i]=new EditorCard{Height=66,BackColor=Card,Corner=10,Edge=i==0?Blue:Color.Empty};
            Put(page,tiles[i],24,PageContentTop+162);
            var icon=IconPicture(icons[i],38);
            Put(tiles[i],icon,12,14);
            int metric=i;
            tiles[i].SizeChanged+=(sender,args)=>icon.Top=(tiles[metric].Height-icon.Height)/2;
            Put(tiles[i],Caption(names[i],Muted,Ink.Face(8,true)),58,10);
            overviewMetrics[i]=Caption("—",TextColor,Ink.Face(10,true));
            overviewMetrics[i].AutoSize=false;
            overviewMetrics[i].AutoEllipsis=true;
            Put(tiles[i],overviewMetrics[i],58,31);
        }
        var card=new EditorCard { BackColor=Card, Corner=10,Size=new Size(484,324)};
        Put(page,card,364,PageContentTop+241);
        profile.Top=PageContentTop+241;
        Put(card,Caption("Kayıt özeti",TextColor,subheading),20,16);
        Put(card,Caption("Garaj",Muted,bold),23,62);
        Put(card,Caption("Kariyer",Muted,bold),240,62);
        profileGarage.AutoSize=profileStage.AutoSize=false;
        profileGarage.AutoEllipsis=profileStage.AutoEllipsis=true;
        profileIntegrity.AutoSize=false;
        profileIntegrity.AutoEllipsis=true;
        profileGarage.ForeColor=profileStage.ForeColor=TextColor;
        Put(card,profileGarage,23,90);
        Put(card,profileStage,240,90);
        Put(card,Caption("Kayıt bütünlüğü",Muted,bold),23,158);
        Put(card,profileIntegrity,23,185);
        var garage=ActionButton("Garajı aç",145,()=>SelectSection(1));
        var career=ActionButton("Kariyeri aç",145,()=>SelectSection(4));
        GiveIcon(garage,"nav_garage",19);
        GiveIcon(career,"nav_career",19);
        Put(card,garage,23,268);
        Put(card,career,178,268);
        Action layout=()=>{
            int width=Math.Max(846,page.ClientSize.Width-48);
            // Compact header whenever the full one would push the cards below the footer.
            // Short window: the page subtitle and the dossier tag step aside and the banner
            // gets lower, so the whole overview fits without scrolling.
            bool compact=page.ClientSize.Height<PageContentTop+581;
            int top=compact?84:PageContentTop;
            subtitle.Visible=!compact;
            badge.Visible=!compact;
            int scrollY=page.AutoScrollPosition.Y;
            hero.SetBounds(24,top+scrollY,width,compact?100:150);
            profileName.Top=compact?16:43;
            overviewContext.Top=compact?68:109;
            profile.Top=card.Top=top+(compact?175:241)+scrollY;
            profileName.Width=hero.Width-55;
            overviewContext.Width=hero.Width-44;
            card.Width=width-340;
            profileGarage.Size=new Size(194,50);
            profileStage.Size=new Size(Math.Max(100,card.Width-263),50);
            profileIntegrity.Size=new Size(card.Width-46,44);
            for(int i=0;i<tiles.Length;i++)
            {
                int left=i*width/tiles.Length;
                int right=(i+1)*width/tiles.Length-(i==tiles.Length-1?0:8);
                tiles[i].SetBounds(24+left,top+(compact?110:162)+scrollY,right-left,compact?55:66);
                overviewMetrics[i].Size=new Size(tiles[i].Width-63,22);
            }
        };
        page.SizeChanged+=(s,e)=>layout();
        layout();
    }

    private void RefreshOverviewDraft()
    {
        profileName.Text=driver.Text.Length==0?"İsimsiz profil":driver.Text;
        Motion.CountTo(overviewMetrics[0],(long)money.Value,value=>value.ToString("N0")+" $");
        workspaceTips.SetToolTip(overviewMetrics[0],money.Value.ToString("N0")+" $");
    }

    private void RefreshOverviewProgress()
    {
        int occupied=Enumerable.Range(0,working.SlotCount).Count(working.HasCar);
        overviewContext.Text="BAYVIEW   ·   "+StageName(working.Stage);
        overviewMetrics[1].Text=occupied+" / "+working.SlotCount;
        overviewMetrics[2].Text=working.Stage==6?"Tamamlandı":working.Stage.ToString();
        overviewMetrics[3].Text="—";
        if(careerCatalog!=null)
        {
            try
            {
                var records=CareerCatalog.Saved(working.Career);
                var races=careerCatalog.Goals.Where(goal=>goal.Kind!=4).ToArray();
                overviewMetrics[3].Text=races.Count(goal=>CareerCatalog.IsComplete(working.Career,records,goal.Hash))+" / "+races.Length;
            }
            catch(InvalidDataException){}
        }
        overviewMetrics[4].Text="—";
        try{Motion.CountTo(overviewMetrics[4],SmsInbox.Read(working.Career,null).Count(message=>message.Unread),value=>value.ToString());}
        catch(InvalidDataException){}
    }

    private void OpenVehicleSection(int section,ComboBox target)
    {
        int slot=slots.SelectedIndex;
        if(!ReadyCar(slot))return;
        target.SelectedIndex=slot;
        SelectSection(section);
    }

    private void BuildVehicleLibrary(Panel page)
    {
        using(var stream=Resource("car-library.tsv"))
        using(var reader=new StreamReader(stream))
        {
            string line;
            while((line=reader.ReadLine())!=null) carLibrary.Add(new CarTemplate(line));
        }
        var card=new EditorCard { BackColor=Card, Corner=10, Size=new Size(430,450) };
        Put(page,card,436,13);
        Put(card,Caption("Araç kataloğu",TextColor,subheading),18,12);
        Put(card,Caption("Bir yuva seçip katalogdan araç ekle veya değiştir.",Muted,regular),20,48);
        carSearch.Width=390;
        carSearch.BackColor=Field;
        carSearch.ForeColor=TextColor;
        carSearch.AccessibleName="Araç kataloğunu filtrele";
        SetSearchCue(carSearch,"Model veya sürücü ara");
        Put(card,carSearch,20,82);
        carList.Size=new Size(390,258);
        carList.BorderStyle=BorderStyle.None;
        carList.ItemHeight=25;
        carList.DrawMode=DrawMode.OwnerDrawFixed;
        carList.DrawItem+=DrawVehicleRow;
        carList.BackColor=Field;
        carList.ForeColor=TextColor;
        carList.IntegralHeight=false;
        carList.AccessibleName="Katalogdaki araçlar";
        Put(card,carList,20,124);
        addCar=ActionButton("Seçili aracı yuvaya ekle",227,()=>{
            var choice=carList.SelectedItem as CarTemplate;
            if(choice==null || !CanUseLibrary()) return;
            int slot=slots.SelectedIndex;
            bool replace=working.HasCar(slot);
            if(replace&&DarkMessage.Show(this,ModelName(working.Model(slot))+" yerine "+choice.Name+
                " hazırlanacak. Bu yuvadaki performans ve Dyno ayarları sıfırlanacak. Devam edilsin mi?",
                "Garajdaki aracı değiştir",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            working.InstallCar(slot,choice,replace);
            RefreshSlots();
            RefreshState();
        },true);
        GiveIcon(addCar,"shop",20);
        Put(card,addCar,20,394);
        addCarsBatch=ActionButton("Toplu ekle…",143,OpenBatchCars);
        Put(card,addCarsBatch,257,394);
        carSearch.TextChanged+=(s,e)=>FilterCars();
        carList.SelectedIndexChanged+=(s,e)=>RefreshVehicleLibrary();
        FilterCars();
        Action layout=()=>{
            card.Width=Math.Max(430,page.ClientSize.Width-460);
            var bounds=FieldFrame.Outer(carSearch);
            bounds.Width=card.Width-40;
            FieldFrame.SetOuter(carSearch,bounds);
            carList.Width=card.Width-40;
        };
        page.SizeChanged+=(s,e)=>layout();
        layout();
    }

    private void DrawVehicleRow(object sender,DrawItemEventArgs e)
    {
        if(e.Index<0)return;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        using(var fill=new SolidBrush(selected?AccentDim:e.Index%2==0?Field:Card))
            e.Graphics.FillRectangle(fill,e.Bounds);
        var text=(CarTemplate)carList.Items[e.Index];
        TextRenderer.DrawText(e.Graphics,text.Name,regular,Rectangle.Inflate(e.Bounds,-9,0),TextColor,
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    }

    private void FilterCars()
    {
        string search=carSearch.Text.Trim();
        var selected=carList.SelectedItem;
        int top=carList.TopIndex;
        carList.BeginUpdate();
        carList.Items.Clear();
        carList.Items.AddRange(carLibrary.Where(item=>item.Name.IndexOf(search,StringComparison.CurrentCultureIgnoreCase)>=0)
            .OrderBy(item=>item.Name).Cast<object>().ToArray());
        if(selected!=null&&carList.Items.Contains(selected))
        {
            carList.SelectedItem=selected;
            carList.TopIndex=Math.Min(top,carList.Items.Count-1);
        }
        carList.EndUpdate();
    }

    private bool CanUseLibrary()
    {
        int slot=slots.SelectedIndex;
        return Editable && slot>=0 && (!working.HasCar(slot)||!working.Locked(slot));
    }
    private void RefreshVehicleLibrary()
    {
        if(addCar==null)return;
        bool available=CanUseLibrary();
        if(addCarsBatch!=null)addCarsBatch.Enabled=Editable&&Enumerable.Range(0,working.SlotCount).Any(working.EmptySlot);
        addCar.Enabled=available&&carList.SelectedItem!=null;
        addCar.Text=available&&working.HasCar(slots.SelectedIndex)?"Yuvadaki aracı değiştir…":"Seçili aracı yuvaya ekle";
        addCar.AccessibleName=addCar.Text;
        addCar.Invalidate();
    }

    private void OpenGarageSlots()
    {
        int source=slots.SelectedIndex;
        if(!Editable||source<0)return;
        using(var dialog=PanelDialog("Garaj yuvaları",628,348))
        {
            Put(dialog,Caption("Garaj yuvaları",TextColor,subheading),23,17);
            var sourceLabel=Caption("Seçili yuva  ·  "+SlotLabel(source),AccentText,bold);
            sourceLabel.AutoSize=false;
            sourceLabel.AutoEllipsis=true;
            sourceLabel.Size=new Size(dialog.ClientSize.Width-48,26);
            workspaceTips.SetToolTip(sourceLabel,sourceLabel.Text);
            Put(dialog,sourceLabel,24,56);
            bool locked=working.Locked(source);
            var open=ActionButton(locked?"Bu yuvanın kilidini aç":"Bu boş yuvayı kilitle",211,()=>{
                if(locked)working.Unlock(source);
                else working.LockEmptySlot(source);
                RefreshSlots();
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            });
            open.Enabled=locked||working.EmptySlot(source);
            Put(dialog,open,24,93);
            var all=ActionButton("Tüm yuvaların kilidini aç",218,()=>{
                for(int i=0;i<working.SlotCount;i++)working.Unlock(i);
                RefreshSlots();
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            });
            all.Enabled=Enumerable.Range(0,working.SlotCount).Any(working.Locked);
            Put(dialog,all,247,93);
            Put(dialog,Caption("Boş yuvaya taşı veya dolu yuvayla takas et. Araç ayarları korunur.",Muted,regular),24,151);
            var targets=Enumerable.Range(0,working.SlotCount)
                .Where(i=>i!=source&&!working.Locked(i)&&(working.HasCar(i)||working.EmptySlot(i))).ToArray();
            var target=new ComboBox{AccessibleName="Hedef garaj yuvası"};
            SetupChoice(target,345);
            target.Items.AddRange(targets.Select(SlotLabel).Cast<object>().ToArray());
            target.Enabled=ReadyCar(source)&&targets.Length>0;
            Put(dialog,target,24,182);
            var transfer=ActionButton("Hedef yuva seç",194,()=>{
                int destination=targets[target.SelectedIndex];
                if(working.EmptySlot(destination))working.MoveCar(source,destination);
                else working.SwapCars(source,destination);
                RefreshSlots();
                slots.SelectedIndex=destination;
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            transfer.Enabled=false;
            target.SelectedIndexChanged+=(s,e)=>{
                transfer.Enabled=target.Enabled&&target.SelectedIndex>=0;
                transfer.Text=!transfer.Enabled?"Hedef yuva seç":
                    working.EmptySlot(targets[target.SelectedIndex])?"Taşımayı hazırla":"Takası hazırla";
            };
            Put(dialog,transfer,386,179);
            if(!target.Enabled)Put(dialog,Caption("İşlem için dolu bir kaynak ve kilidi açık bir hedef gerekli.",Muted,regular),24,229);
            var close=ActionButton("Kapat",109,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,493,281);
            dialog.ShowDialog(this);
        }
    }

    private void OpenBatchCars()
    {
        if(!Editable)return;
        int[] empty=Enumerable.Range(0,working.SlotCount).Where(working.EmptySlot).ToArray();
        if(empty.Length==0)return;
        using(var dialog=PanelDialog("Garaja toplu araç ekle",678,481))
        {
            Put(dialog,Caption("Garaja toplu araç ekle",TextColor,subheading),23,17);
            Put(dialog,Caption("Ctrl ile araç seç. Seçilen araçlar boş yuvalara sırayla yerleşir.",Muted,regular),24,58);
            var list=new ListBox{Size=new Size(629,235),BackColor=Field,ForeColor=TextColor,
                BorderStyle=BorderStyle.None,IntegralHeight=false,SelectionMode=SelectionMode.MultiExtended,
                AccessibleName="Toplu eklenecek araçlar"};
            list.Items.AddRange(carLibrary.OrderBy(car=>car.Name).Cast<object>().ToArray());
            Put(dialog,list,24,94);
            var plan=Caption("",Muted,regular);
            plan.AutoSize=false;
            plan.Size=new Size(629,72);
            Put(dialog,plan,24,341);
            var stage=ActionButton("Araçları hazırla",176,()=>{
                var cars=list.SelectedItems.Cast<CarTemplate>().ToArray();
                working=working.WithCars(empty.Take(cars.Length).ToArray(),cars);
                RefreshSlots();
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            Put(dialog,stage,24,421);
            var close=ActionButton("Vazgeç",114,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,539,421);
            Action sync=()=>{
                var cars=list.SelectedItems.Cast<CarTemplate>().ToArray();
                stage.Enabled=cars.Length>0&&cars.Length<=empty.Length;
                plan.Text=cars.Length+" seçili  ·  "+empty.Length+" boş yuva";
                if(stage.Enabled)
                    plan.Text+=Environment.NewLine+string.Join("    ",cars.Select((car,i)=>
                        (empty[i]+1)+". yuva: "+car.Name));
            };
            list.SelectedIndexChanged+=(s,e)=>sync();
            sync();
            dialog.ShowDialog(this);
        }
    }

    private void OpenPartUnlocks()
    {
        int slot=slots.SelectedIndex;
        using(var dialog=PanelDialog("Parça kilitleri",635,395))
        {
            Put(dialog,Caption("Parça kilitleri",TextColor,subheading),20,17);
            Put(dialog,Caption("Seçili aracın parça erişim işaretlerini düzenle.",Muted,regular),23,57);
            for(int i=0;i<UndergroundSave.UnlockNames.Length;i++)
            {
                int category=i;
                int y=97+i*44;
                Put(dialog,Caption(UndergroundSave.UnlockNames[i],TextColor,bold),23,y+6);
                var count=Caption("",Muted,regular);
                Put(dialog,count,223,y+6);
                var button=ActionButton("Kilitleri aç",133,()=>{
                    working.UnlockParts(slot,category);
                    RefreshState();
                });
                var clear=ActionButton("İşaretleri sıfırla",131,()=>{
                    if(DarkMessage.Show(dialog,"Bu kategorinin erişim işaretleri sıfırlansın mı?",
                        "Parça kilitleri",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                    working.UnlockParts(slot,category,false);
                    RefreshState();
                });
                Action sync=()=>{
                    int current=working.UnlockCount(slot,category), total=UndergroundSave.UnlockCapacity(category);
                    count.Text=current+" / "+total;
                    button.Enabled=current<total;
                    clear.Enabled=current>0;
                };
                button.Click+=(s,e)=>sync();
                clear.Click+=(s,e)=>sync();
                Put(dialog,button,330,y);
                Put(dialog,clear,475,y);
                sync();
            }
            var close=ActionButton("Kapat",120,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,486,329);
            dialog.ShowDialog(this);
        }
    }

    private void BuildVisualSection(Panel page)
    {
        const int transferLeft=376;
        var targetCard=new EditorCard{BackColor=Card,Corner=10,Size=new Size(340,360)};
        var transfer=new EditorCard{BackColor=Card,Corner=10,Size=new Size(533,360)};
        Put(page,targetCard,24,13);
        Put(page,transfer,transferLeft,13);

        Put(targetCard,Caption("Araç atölyesi",TextColor,subheading),20,15);
        Put(targetCard,Caption("Düzenlenecek araç",Muted,bold),22,68);
        SetupChoice(visualTarget,296);
        visualTarget.AccessibleName="Düzenlenecek araç";
        Put(targetCard,visualTarget,22,94);
        manualVisual=ActionButton("Parça kataloğunu aç",296,OpenPartsCatalog,true);
        GiveIcon(manualVisual,"body",20);
        Put(targetCard,manualVisual,22,148);
        appearanceFiles=ActionButton("Görünüm dosyaları…",296,OpenAppearanceFiles);
        GiveIcon(appearanceFiles,"open",20);
        Put(targetCard,appearanceFiles,22,194);
        var targetHint=Caption("Parçaları tek tek seç veya aynı modele ait bir görünüm dosyası kullan.",Muted,regular);
        targetHint.AutoSize=false;
        targetHint.Size=new Size(296,51);
        Put(targetCard,targetHint,22,247);

        Put(transfer,Caption("Başka araçtan aktar",TextColor,subheading),20,15);
        Put(transfer,Caption("Aynı modeldeki kaynak aracı seç.",Muted,regular),22,52);
        SetupChoice(visualSource,307);
        visualSource.AccessibleName="Kaynak araç";
        Put(transfer,visualSource,22,81);
        importVisual=ActionButton("Başka kayıt aç…",155,OpenVisualSource);
        Put(transfer,importVisual,348,79);
        visualNote.AutoSize=false;
        visualNote.ForeColor=Muted;
        visualNote.Height=38;
        Put(transfer,visualNote,22,124);
        for(int i=0;i<visualChecks.Length;i++)
        {
            var check=visualChecks[i]=new DarkCheckBox{Text=UndergroundSave.VisualGroups[i],
                AutoSize=true,ForeColor=TextColor};
            check.CheckedChanged+=(s,e)=>{if(!updatingSections)RefreshVisualChoices();};
            check.EnabledChanged+=(s,e)=>check.ForeColor=check.Enabled?TextColor:Muted;
            Put(transfer,check,22+(i%2)*245,167+(i/2)*25);
        }
        copyVisual=ActionButton("Seçilen görünümü hazırla",235,()=>{
            var source=visualSource.SelectedItem as VisualSource;
            if(source==null)return;
            working.CopyVisual(visualTarget.SelectedIndex,source.Save,source.Slot,
                visualChecks.Select(box=>box.Enabled&&box.Checked).ToArray());
            RefreshState();
        },true);
        GiveIcon(copyVisual,"body",20);
        Put(transfer,copyVisual,22,303);
        Action layout=()=>{
            transfer.Width=Math.Max(526,page.ClientSize.Width-transferLeft-24);
            importVisual.Left=transfer.Width-importVisual.Width-22;
            FieldFrame.SetOuter(visualSource,new Rectangle(22,81,importVisual.Left-34,30));
            visualNote.Width=transfer.Width-44;
        };
        page.SizeChanged+=(s,e)=>layout();
        layout();
        visualTarget.SelectedIndexChanged+=(s,e)=>{if(!updatingSections)RefreshVisualSources();};
        visualSource.SelectedIndexChanged+=(s,e)=>{if(!updatingSections)RefreshVisualChoices();};
    }

    private void OpenVisualSource()
    {
        using(var picker=new OpenFileDialog { Title="Görünüm kaynağını seç", CheckFileExists=true, Filter="Tüm dosyalar|*.*" })
        {
            if(picker.ShowDialog(this)!=DialogResult.OK) return;
            var donorPackage=new SavePackage(picker.FileName);
            var donors=new List<VisualSource>();
            foreach(var profile in donorPackage.Profiles.Where(item=>item.Note==null))
            {
                var donor=profile.Open();
                if(donor.Checksums().All(check=>check))
                    donors.AddRange(VisualSources(donor,profile.Name,-1));
            }
            externalVisualSources.Clear();
            externalVisualSources.AddRange(donors);
            RefreshVisualSources();
        }
    }

    private bool ReadyCar(int slot) { return Editable && slot>=0 && slot<working.SlotCount && working.HasCar(slot) && !working.Locked(slot); }

    private void RefreshVisualSources()
    {
        int target=visualTarget.SelectedIndex;
        string selected=visualSource.SelectedItem==null?null:visualSource.SelectedItem.ToString();
        updatingSections=true;
        visualSource.Items.Clear();
        if(ReadyCar(target))
        {
            uint model=working.Model(target);
            var donors=VisualSources(working,"Açık kayıt",target).Concat(externalVisualSources)
                .Where(donor=>donor.Save.Model(donor.Slot)==model);
            visualSource.Items.AddRange(donors.Cast<object>().ToArray());
            if(visualSource.Items.Count>0)
            {
                int i=visualSource.FindStringExact(selected??"");
                visualSource.SelectedIndex=Math.Max(0,i);
            }
        }
        updatingSections=false;
        RefreshVisualChoices();
    }

    private static IEnumerable<VisualSource> VisualSources(UndergroundSave donor,string name,int exclude)
    {
        for(int i=0;i<donor.SlotCount;i++)
            if(i!=exclude&&donor.HasCar(i)&&!donor.Locked(i))
                yield return new VisualSource{Save=donor,Slot=i,Label=name+"  ·  Yuva "+(i+1)};
    }

    private void RefreshVisualChoices()
    {
        updatingSections=true;
        int target=visualTarget.SelectedIndex;
        var source=visualSource.SelectedItem as VisualSource;
        visualSource.Enabled=visualSource.Items.Count>0;
        importVisual.Enabled=ReadyCar(target);
        manualVisual.Enabled=ReadyCar(target);
        appearanceFiles.Enabled=ReadyCar(target);
        bool differs=false;
        for(int i=0;i<visualChecks.Length;i++)
        {
            var box=visualChecks[i];
            box.Enabled=source!=null && working.VisualDiffers(target,source.Save,source.Slot,i);
            if(!box.Enabled) box.Checked=false;
            differs|=box.Enabled;
        }
        copyVisual.Enabled=source!=null && visualChecks.Any(box=>box.Enabled&&box.Checked);
        visualNote.Text=!ReadyCar(target)?"Dolu ve açık bir garaj yuvası seç.":
            source==null?"Aynı modelin bulunduğu başka bir kayıt veya ZIP aç.":
            differs?"Farklı olan parça gruplarını seç.":"İki araçta da aynı görünüm parçaları takılı.";
        updatingSections=false;
    }

    private void BuildDynoSection(Panel page)
    {
        page=WorkspaceCard(page,830,369);
        Put(page,Caption("Dyno ayarları",TextColor,subheading),22,16);
        Put(page,Caption("ECU ve turbo değerleri değişiklik listesine anında eklenir.",Muted,regular),24,53);
        SetupChoice(dynoTarget,344);
        dynoTarget.AccessibleName="Dyno aracı";
        Put(page,dynoTarget,24,88);
        SetupChoice(dynoSetup,175);
        dynoSetup.AccessibleName="Yarış ayarı";
        dynoSetup.Items.AddRange(UndergroundSave.DynoSetups.Cast<object>().ToArray());
        dynoSetup.SelectedIndex=0;
        Put(page,dynoSetup,386,88);
        plot=new CurvePlot { Size=new Size(748,112) };
        Put(page,plot,24,124);
        ecuLabel=Caption("ECU",AccentText,bold);
        Put(page,ecuLabel,24,252);
        turboLabel=Caption("Turbo",Good,bold);
        Put(page,turboLabel,24,286);
        for(int series=0;series<2;series++)
            for(int point=0;point<9;point++)
            {
                var value=new NumericUpDown { Minimum=0, Maximum=200, Value=100, Width=61, BackColor=Field, ForeColor=TextColor,
                    AccessibleName=(series==0?"ECU":"Turbo")+" nokta "+(point+1) };
                curveValues[series,point]=value;
                value.ValueChanged+=(s,e)=>{if(!updatingSections)StageDynoCurves();};
                Put(page,value,92+point*75,246+series*34);
            }
        resetCurve=ActionButton("Eğri önayarları…",177,ShowDynoCurvePresets);
        Put(page,resetCurve,24,314);
        advancedDyno=ActionButton("Gelişmiş ayarlar…",176,OpenDynoParameters);
        GiveIcon(advancedDyno,"nav_tuning",20);
        Put(page,advancedDyno,602,314);
        previewDyno=ActionButton("Stok önizleme…",156,OpenDynoPreview);
        Put(page,previewDyno,430,314);
        compareDyno=ActionButton("Ayarları karşılaştır…",157,CompareDynoSetup);
        Put(page,compareDyno,249,314);
        dynoNote.AutoSize=false;
        dynoNote.AutoEllipsis=true;
        dynoNote.Height=38;
        dynoNote.ForeColor=Muted;
        Put(page,dynoNote,620,91);
        dynoTarget.SelectedIndexChanged+=(s,e)=>{ if(!updatingSections) RefreshCurve(); };
        dynoSetup.SelectedIndexChanged+=(s,e)=>{ if(!updatingSections) RefreshCurve(); };
        page.SizeChanged+=(s,e)=>LayoutDynoGraph(page);
        LayoutDynoGraph(page);
    }

    private void LayoutDynoGraph(Panel card)
    {
        plot.Width=card.ClientSize.Width-48;
        plot.FirstColumn=Math.Max(ecuLabel.PreferredWidth,turboLabel.PreferredWidth)+60;
        int spacing=(plot.Width-plot.FirstColumn-48)/8;
        int width=Math.Min(88,spacing-9);
        for(int row=0;row<2;row++)
            for(int point=0;point<9;point++)
            {
                int x=plot.Left+plot.PointColumn(point);
                FieldFrame.SetOuter(curveValues[row,point],new Rectangle(x-width/2,246+row*34,width,30));
            }
        advancedDyno.Left=card.ClientSize.Width-advancedDyno.Width-24;
        previewDyno.Left=advancedDyno.Left-previewDyno.Width-10;
        compareDyno.Left=previewDyno.Left-compareDyno.Width-10;
        dynoNote.Width=Math.Max(120,card.ClientSize.Width-dynoNote.Left-24);
    }

    private void StageDynoCurves()
    {
        int slot=dynoTarget.SelectedIndex,setup=dynoSetup.SelectedIndex;
        if(!ReadyCar(slot)||setup<0||!curveValues[0,0].Enabled)return;
        working.SetCurve(slot,setup,false,ReadCurveFields(0));
        working.SetCurve(slot,setup,true,ReadCurveFields(1));
        RefreshCurveButtons();
        RefreshDraftState();
    }

    private int[] ReadCurveFields(int series)
    {
        return Enumerable.Range(0,9).Select(i=>(int)curveValues[series,i].Value).ToArray();
    }

    private void RefreshCurve()
    {
        int slot=dynoTarget.SelectedIndex, setup=dynoSetup.SelectedIndex;
        bool available=ReadyCar(slot) && setup>=0;
        int[] ecu=available?working.ReadCurve(slot,setup,false):Enumerable.Repeat(100,9).ToArray();
        int[] turbo=available?working.ReadCurve(slot,setup,true):Enumerable.Repeat(100,9).ToArray();
        bool valid=ecu.Concat(turbo).All(value=>value<=200);
        updatingSections=true;
        for(int i=0;i<9;i++)
        {
            curveValues[0,i].Value=Math.Min(200,ecu[i]);
            curveValues[1,i].Value=Math.Min(200,turbo[i]);
            curveValues[0,i].Enabled=curveValues[1,i].Enabled=available&&valid;
        }
        updatingSections=false;
        dynoNote.Text=!available?"Dolu ve açık bir yuva seç.":!valid?"Eğri değerleri doğrulanamadı.":"100 = nötr ayar";
        RefreshCurveButtons();
    }

    private void RefreshCurveButtons()
    {
        int[] ecu=ReadCurveFields(0), turbo=ReadCurveFields(1);
        plot.SetCurves(ecu,turbo);
        bool enabled=curveValues[0,0].Enabled;
        int slot=dynoTarget.SelectedIndex, setup=dynoSetup.SelectedIndex;
        resetCurve.Enabled=enabled;
        advancedDyno.Enabled=ReadyCar(slot)&&setup>=0;
        previewDyno.Enabled=ReadyCar(slot);
        compareDyno.Enabled=ReadyCar(slot)&&setup>=0;

    }

    private void ShowDynoCurvePresets()
    {
        var menu=new ContextMenuStrip();
        menu.Items.Add("Nötr · Tüm noktalar 100",null,(s,e)=>Run(()=>
            ApplyDynoCurvePreset(Enumerable.Repeat(100,9).ToArray())));
        menu.Items.Add("Alt devir · İlk noktalara ağırlık",null,(s,e)=>Run(()=>
            ApplyDynoCurvePreset(new[]{125,125,120,115,105,95,90,85,85})));
        menu.Items.Add("Orta devir · Orta noktalara ağırlık",null,(s,e)=>Run(()=>
            ApplyDynoCurvePreset(new[]{85,95,105,115,125,115,105,95,85})));
        menu.Items.Add("Üst devir · Son noktalara ağırlık",null,(s,e)=>Run(()=>
            ApplyDynoCurvePreset(new[]{85,85,90,95,105,115,120,125,125})));
        menu.Closed+=(s,e)=>menu.Dispose();
        menu.Show(resetCurve,new Point(0,resetCurve.Height));
    }

    private void ApplyDynoCurvePreset(int[] points)
    {
        if(!curveValues[0,0].Enabled)return;
        updatingSections=true;
        try
        {
            for(int series=0;series<2;series++)
                for(int point=0;point<points.Length;point++)
                    curveValues[series,point].Value=points[point];
        }
        finally{updatingSections=false;}
        StageDynoCurves();
    }

    private void BuildCareerSection(Panel page)
    {
        var card=new EditorCard { BackColor=Card, Corner=10, Size=new Size(711,252) };
        Put(page,card,24,94);
        careerCurrent.ForeColor=AccentText;
        careerCurrent.Font=subheading;
        careerCurrent.AutoSize=true;
        Put(card,careerCurrent,18,15);
        SetupChoice(stagePicker,252);
        stagePicker.AccessibleName="Hedef kariyer aşaması";
        stagePicker.Items.AddRange(stageNames.Cast<object>().ToArray());
        Put(card,stagePicker,21,71);
        Put(card,Caption("Yarışlar ve dükkânlar oyunun kendi ilerleme koşullarına bağlıdır.",Muted,regular),21,119);
        stageCareer=ActionButton("Aşamayı hazırla",185,()=>{
            if(stagePicker.SelectedIndex<0) return;
            working.SetStage(stagePicker.SelectedIndex);
            RefreshState();
        },true);
        Put(card,stageCareer,21,173);
        stagePicker.SelectedIndexChanged+=(s,e)=>{if(!updatingSections) RefreshCareer();};
        BuildCareerBoard(page,card);
    }

    private void RefreshCareer()
    {
        careerCurrent.Text=working==null?"Kariyer kaydı aç":"Etkin aşama  ·  "+StageName(working.Stage);
        stagePicker.Enabled=Editable;
        stageCareer.Enabled=Editable && stagePicker.SelectedIndex>=0 && (uint)stagePicker.SelectedIndex!=working.Stage;
    }

    private void RefreshSections()
    {
        updatingSections=true;
        FillSlotChoice(visualTarget);
        FillSlotChoice(dynoTarget);
        stagePicker.SelectedIndex=working!=null&&working.Stage<stageNames.Length?(int)working.Stage:-1;
        if(working!=null)
        {
            RefreshOverviewProgress();
            profileGarage.Text=Enumerable.Range(0,working.SlotCount).Count(working.HasCar)+" / "+working.SlotCount+" yuva dolu";
            profileStage.Text=StageName(working.Stage);
            profileIntegrity.Text=repairStaged?"Onarım kayda hazırlanıyor":verified?"Üç kontrol de başarılı":
                "Onarım gerekiyor · "+string.Join(", ",working.Checksums().Select((ok,i)=>ok?null:
                    new[]{"Başlık","Kariyer verisi","Dış başlık"}[i]).Where(name=>name!=null));
            profileIntegrity.ForeColor=verified?Good:Color.FromArgb(242,184,80);
        }
        updatingSections=false;
        RefreshVisualSources();
        RefreshCurve();
        RefreshCareer();
        RefreshCareerBoard();
        RefreshInbox();
    }

    private void FillSlotChoice(ComboBox picker)
    {
        picker.Enabled=working!=null;
        var labels=working==null?new string[0]:Enumerable.Range(0,working.SlotCount).Select(SlotLabel).ToArray();
        if(picker.Items.Cast<string>().SequenceEqual(labels))return;
        int index=picker.SelectedIndex;
        picker.BeginUpdate();
        try
        {
            picker.Items.Clear();
            picker.Items.AddRange(labels.Cast<object>().ToArray());
            if(labels.Length>0)picker.SelectedIndex=Math.Max(0,Math.Min(index,labels.Length-1));
        }
        finally{picker.EndUpdate();}
    }

    private sealed class CurvePlot : Control
    {
        private int[] ecu,turbo;
        internal CurvePlot() { DoubleBuffered=true; ResizeRedraw=true; BackColor=Card; }
        internal int FirstColumn=108;
        internal int PointColumn(int index) { return FirstColumn+index*(Width-FirstColumn-48)/8; }
        internal void SetCurves(int[] a,int[] b) { ecu=a; turbo=b; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Card);
            if(ecu==null || turbo==null) return;
            if(Width<160||Height<40)return;
            var area=new Rectangle(PointColumn(0),11,PointColumn(8)-PointColumn(0),Height-35);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var grid=new Pen(Field))
            {
                for(int i=0;i<5;i++) g.DrawLine(grid,area.Left,area.Top+i*area.Height/4,area.Right,area.Top+i*area.Height/4);
                for(int i=0;i<9;i++) g.DrawLine(grid,area.Left+i*area.Width/8,area.Top,area.Left+i*area.Width/8,area.Bottom);
            }
            for(int i=0;i<3;i++)
                TextRenderer.DrawText(g,(200-100*i).ToString(),Font,new Rectangle(area.Left-40,area.Top+i*area.Height/2-8,34,18),Muted,
                    TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            for(int i=0;i<9;i++)
                TextRenderer.DrawText(g,(i+1).ToString(),Font,new Rectangle(PointColumn(i)-13,area.Bottom+3,26,18),Muted,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
            DrawCurve(g,area,ecu,AccentText,false);
            DrawCurve(g,area,turbo,Good,true);
        }
        private static void DrawCurve(Graphics g,Rectangle area,int[] data,Color color,bool dashed)
        {
            var points=data.Select((value,i)=>new PointF(area.Left+i*area.Width/8f,area.Bottom-value*area.Height/200f)).ToArray();
            using(var pen=new Pen(color,2f){DashStyle=dashed?DashStyle.Dash:DashStyle.Solid})
            using(var fill=new SolidBrush(color))
            {
                g.DrawLines(pen,points);
                using(var marker=new Pen(color,1.4f))
                    foreach(var p in points)
                        if(dashed)g.DrawEllipse(marker,p.X-4,p.Y-4,8,8);
                        else g.FillEllipse(fill,p.X-2,p.Y-2,4,4);
            }
        }
    }
}
