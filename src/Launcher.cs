using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

internal sealed partial class Launcher : Form
{
    private static readonly Color Canvas=Ink.Canvas, Card=Ink.Raised, Field=Ink.Field, TextColor=Ink.Text, Muted=Ink.Muted;
    private static Color Blue { get { return Ink.Accent; } }
    private readonly Font regular=Ink.Face(10,false), bold=Ink.Face(10,true);
    private readonly Font title=Ink.Display(31), subheading=Ink.Face(15,true);
    private readonly Dictionary<uint, string> models = new Dictionary<uint, string>();
    private readonly Panel home = new Panel(), editor = new Panel();
    private readonly Label status = new Label(), slotState = new Label();
    private readonly ComboBox profiles = new ComboBox(), slots = new ComboBox();
    private readonly TextBox driver = new TextBox();
    private readonly NumericUpDown money = new NumericUpDown();
    private readonly CheckBox[] unique = new CheckBox[UndergroundSave.UniqueNames.Length];
    private readonly List<PerformancePart> performance = new List<PerformancePart>();
    private Button tune, addMoney, openAppearance, openDyno;
    private Button unlock, review, saveButton, export, repair;
    private SavePackage package;
    private SavePackage.Profile activeProfile;
    private UndergroundSave working;
    private bool loading, verified, repairStaged;
    private PageWheelScroll wheelScroll;
    private Button undoButton;
    private readonly List<UndoState> undoHistory=new List<UndoState>();
    private UndoState currentDraft;

    private sealed class UndoState
    {
        internal byte[] Career, Garage;
        internal string Driver;
        internal decimal Money;
        internal bool Repair;
    }

    private sealed class PerformancePart
    {
        internal int Id;
        internal int Level;
        internal string Name;
        internal int[] Conflicts;
        public override string ToString() { return Name; }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var window = new Launcher(true,DefaultRecentFile()))
        {
            MotionTrace.Touch();
            window.RestoreWindowPlacement();
            window.FormClosing += (s, e) => window.StoreWindowPlacement();
            if (args.Length == 1) window.Shown += (s, e) => window.Run(() => window.OpenFromLibrary(args[0]));
            Application.Run(window);
        }
    }

    internal Launcher(bool playIntro=true,string recentPath=null,string assetCache=null,string gameDirectory=null)
    {
        Text="Pursuit Lab · v"+Version;
        Font = regular;
        ForeColor = TextColor;
        BackColor = Canvas;
        var area=Screen.PrimaryScreen.WorkingArea;
        ClientSize=new Size(Math.Min(1380,Math.Max(925,area.Width-64)),
            Math.Min(850,Math.Max(625,area.Height-80)));
        MinimumSize = new Size(940, 665);
        StartPosition = FormStartPosition.CenterScreen;
        using (var icon = Resource("pursuit-lab.ico")) Icon = new Icon(icon);
        using (var stream = Resource("vehicles.tsv"))
        using (var reader = new StreamReader(stream))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] fields = line.Split('\t');
                models.Add(uint.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture), fields[1]);
            }
        }
        using (var stream = Resource("performance.tsv"))
        using (var reader = new StreamReader(stream))
        {
            string line;
            while ((line=reader.ReadLine())!=null)
            {
                string[] values=line.Split('	');
                performance.Add(new PerformancePart { Id=int.Parse(values[0]), Level=int.Parse(values[2]), Name=values[1]+"  ·  Seviye "+values[2],
                    Conflicts=values[3].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray() });
            }
        }
        recentFile=recentPath;
        catalogCache=assetCache??DefaultCatalogCache;
        installedGame=gameDirectory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "EA GAMES","Need for Speed Underground 2");
        if(!HasResource("icon.open.png"))GameArt.Load(catalogCache,installedGame);
        if(!HasResource("nav_career.png"))
            BrowserArt.Start(Path.Combine(Path.GetDirectoryName(catalogCache),"Most Wanted Art"));
        GameArt.Changed+=RefreshIcons;
        Disposed+=(s,e)=>GameArt.Changed-=RefreshIcons;
        LoadRecentSaves();
        BuildApplicationShell();
        BuildHome();
        BuildEditor();
        FieldFrame.WrapAll(this,true);
        workspaceLayout();
        LayoutWorkspaceDensity();
        ShowHome();
        wheelScroll=new PageWheelScroll(this,()=>editor.Visible&&working!=null?sections[activeSection]:null,
            viewport=>viewport.Invalidate());
        Disposed+=(s,e)=>{wheelScroll.Dispose();if(recentMenu!=null)recentMenu.Dispose();workspaceTips.Dispose();};
        BindWindowChrome(this);
        FormClosed+=(sender,args)=>DisposeMostWanted();
        FormClosing+=(s,e)=>{if(!CanDiscard()||mostWanted!=null&&!mostWanted.AllowHostExit())e.Cancel=true;};
        if(playIntro)PursuitOpening.Prepare(this);
    }

    private static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
    private static bool HasResource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceInfo(name)!=null; }

    private Label Caption(string text, Color color, Font font)
    {
        return new Label { Text = text, ForeColor = color, Font = font, AutoSize = true, UseMnemonic = false };
    }

    private Button ActionButton(string text, int width, Action action, bool primary = false)
    {
        var button=new EditorButton{Text=text,Width=width,Height=36,Font=regular,UseMnemonic=false,
            AccessibleName=text,FlatStyle=FlatStyle.Flat,BackColor=primary?Blue:Field,ForeColor=TextColor};
        button.FlatAppearance.BorderSize=0;
        button.FlatAppearance.MouseOverBackColor=primary?AccentText:Ink.Hover;
        if(primary)button.Tag=true;
        button.Click+=(s,e)=>Run(action);
        return button;
    }

    private static void Put(Control parent, Control child, int x, int y)
    {
        child.Location = new Point(x,y);
        parent.Controls.Add(child);
    }

    private void BuildEditor()
    {
        editor.Dock=DockStyle.Fill;
        var header=workspaceHeader=new Panel { Dock=DockStyle.Top, Height=128, BackColor=Canvas };
        // The footer card keeps the tabs' side margins and stands 10 px off the bottom,
        // the same as the Most Wanted footer.
        var footerHost=editorFooter=new Panel { Dock=DockStyle.Bottom, Height=68, BackColor=Canvas, Padding=new Padding(16,0,16,10) };
        var footer=new EditorCard { BackColor=Card, Corner=10, Dock=DockStyle.Fill };
        footerHost.Controls.Add(footer);
        var body=new Panel { Dock=DockStyle.Fill };
        editor.Controls.Add(body);
        editor.Controls.Add(footerHost);
        editor.Controls.Add(header);
        workspaceState=Caption("",Muted,Ink.Face(9,false));
        workspaceState.AutoSize=false;
        workspaceState.AutoEllipsis=true;
        Put(header,workspaceState,18,44);
        var open=workspaceOpen=ActionButton("Kayıt aç",106,ChooseFile);
        GiveIcon(open,"open",17);
        Put(header,open,0,13);
        SetupChoice(profiles,335);
        profiles.AccessibleName="Açık profil";
        profiles.FormattingEnabled=true;
        profiles.Format+=(s,e)=>{
            var entry=e.ListItem as SavePackage.Profile;
            if(entry!=null)e.Value=Path.GetFileName(entry.Name);
        };
        profiles.SelectedIndexChanged+=(s,e)=>{if(!loading&&profiles.SelectedItem!=activeProfile)ChangeSelection();};
        Put(header,profiles,0,13);
        var local=workspaceLocal=ActionButton("Yerel kayıtlar",125,OpenLocalSaves);
        Put(header,local,0,13);
        workspaceHealth=new HealthBadge(new[]{"Başlık","Kariyer verisi","Dış başlık"});
        workspaceHealth.Click+=(s,e)=>OpenWorkspaceIntegrity();
        Put(header,workspaceHealth,0,13);
        Action layoutHeader=()=>{
            int right=header.ClientSize.Width-16;
            workspaceHealth.SetBounds(right-135,13,135,32);
            open.SetBounds(workspaceHealth.Left-114,13,106,32);
            local.SetBounds(open.Left-133,13,125,32);
            int left=16;
            FieldFrame.SetOuter(profiles,new Rectangle(left,13,Math.Max(140,local.Left-left-8),32));
            workspaceState.SetBounds(left+2,48,Math.Max(0,header.ClientSize.Width-left-20),19);
        };
        workspaceLayout=layoutHeader;
        header.SizeChanged+=(s,e)=>layoutHeader();
        layoutHeader();

        BuildNavigation(header,body);
        var profile=new EditorCard { BackColor=Card, Corner=10,Size=new Size(326,324)};
        Put(sections[0],profile,24,13);
        var garage=new EditorCard { BackColor=Card, Corner=10,Size=new Size(400,450)};
        Put(sections[1],garage,24,13);

        Put(profile, Caption("Sürücü profili", TextColor, subheading), 18, 16);
        Put(profile, Caption("Sürücü adı", Muted, bold), 20, 72);
        driver.Width=248;
        driver.MaxLength=31;
        driver.BackColor=Field;
        driver.ForeColor=TextColor;
        driver.AccessibleName="Sürücü adı";
        Put(profile,driver,20,99);
        Put(profile, Caption("Para", Muted, bold), 20, 146);
        money.Width=248;
        money.Minimum=int.MinValue;
        money.Maximum=int.MaxValue;
        money.ThousandsSeparator=true;
        money.BackColor=Field;
        money.ForeColor=TextColor;
        money.AccessibleName="Para";
        Put(profile,money,20,173);
        addMoney=ActionButton("+100.000 $", 130, () => money.Value=Math.Min(int.MaxValue, money.Value+100000));
        Put(profile,addMoney,20,216);
        repair=ActionButton("Checksum’ları onar", 188, () => {
            repairStaged=true; RefreshState();
        });
        Put(profile,repair,20,268);
        GiveIcon(repair,"reset",18);

        Put(garage, Caption("Seçili yuva", TextColor, subheading), 18, 16);
        SetupChoice(slots, 329);
        slots.AccessibleName="Garaj yuvası";
        slots.SelectedIndexChanged+=(s,e)=>{if(!loading) RefreshSlot();};
        Put(garage,slots,20,54);
        slotState.AutoSize=true;
        slotState.ForeColor=Muted;
        Put(garage,slotState,20,92);
        unlock=ActionButton("Yuva işlemleri…",172,OpenGarageSlots);
        Put(garage,unlock,20,123);
        tune=ActionButton("Performans…", 187, OpenPerformance);
        GiveIcon(tune,"performance",20);
        Put(garage,tune,204,123);
        unlockParts=ActionButton("Parça kilitleri…",172,OpenPartUnlocks);
        Put(garage,unlockParts,20,355);
        presets=ActionButton("Araç ayar dosyaları…",187,OpenPresetTools);
        Put(garage,presets,204,355);
        openAppearance=ActionButton("Görünümü düzenle",172,()=>OpenVehicleSection(2,visualTarget));
        openDyno=ActionButton("Dyno ayarlarına git",187,()=>OpenVehicleSection(3,dynoTarget));
        GiveIcon(openAppearance,"cat_visual",18);
        GiveIcon(openDyno,"nav_tuning",18);
        Put(garage,openAppearance,20,394);
        Put(garage,openDyno,204,394);
        Put(garage,Caption("Özel performans parçaları", TextColor, bold),20,174);
        // One click: every part at its highest level and all nine special parts.
        maxPerformance=ActionButton("Tam performans",167,()=>MaxPerformance(slots.SelectedIndex));
        GiveIcon(maxPerformance,"performance",18);
        maxPerformance.Height=30;
        Put(garage,maxPerformance,204+187-167,168); // right edge on the Performans button's
        workspaceTips.SetToolTip(maxPerformance,"Her parça grubunun en üst seviyesini ve dokuz özel performans parçasını takar. Kaydetmeden geri alınabilir.");
        string[] uniqueIcons={"weight","transmission","nitrous","engine","turbo","suspension","brakes","ecu","tires"};
        for(int i=0;i<unique.Length;i++)
        {
            int index=i;
            unique[i]=new DarkCheckBox{ Text=UndergroundSave.UniqueNames[i], AutoSize=true, ForeColor=TextColor };
            unique[i].CheckedChanged+=(s,e)=>{
                if(loading) return;
                Run(() => { working.SetUnique(slots.SelectedIndex,index,unique[index].Checked); RefreshState(); });
            };
            // One row per 28 px; the icon is centred on its checkbox row.
            int x=20+(i%2)*216,y=207+(i/2)*28;
            Put(garage,unique[i],x+24,y);
            Put(garage,IconPicture(uniqueIcons[i],18),x,y+(unique[i].Height-18)/2);
        }

        BuildProfileSummary(sections[0],profile);
        BuildVehicleLibrary(sections[1]);
        BuildVisualSection(sections[2]);
        BuildDynoSection(sections[3]);
        BuildCareerSection(sections[4]);
        BuildInboxSection(sections[5]);
        for(int i=1;i<sections.Length;i++)AddPageTitle(sections[i],i);
        BuildEmptyWorkspace(body);

        status.AutoEllipsis=true;
        status.TextAlign=ContentAlignment.MiddleLeft;
        footer.Controls.Add(status);
        saveButton=ActionButton("Yedekle ve kaydet",182,SaveOrExport,true);
        export=ActionButton("Dışa aktar…", 139, Export);
        review=ActionButton("Değişiklikleri gör", 177, Review);
        GiveIcon(saveButton,"save",20);
        GiveIcon(export,"nav_save",20);
        GiveIcon(review,"milestone_main",20);
        backups=ActionButton("Yedekler…",130,OpenBackups);
        resetPending=ActionButton("Hazırlığı sıfırla",131,()=>{
            if(Pending && CanDiscard())LoadProfile(activeProfile);
        });
        GiveIcon(backups,"reset",20);
        undoButton=ActionButton("Geri al",78,UndoDraft);
        workspaceTips.SetToolTip(undoButton,"Son değişikliği geri al (Ctrl+Z)  ·  Yinele: Ctrl+Y");
        Button[] actions={backups,undoButton,resetPending,review,export,saveButton};
        foreach(var action in actions)footer.Controls.Add(action);
        Action layoutFooter=()=>{
            const int gap=7;
            var visible=actions.Where(action=>action==export?!RequiresExport:true).ToArray();
            int total=visible.Sum(action=>action.Width)+gap*(visible.Length-1);
            // Measured on the outer frame, which sizes itself here (a height set from the
            // inner card's resize would be undone by the window's own layout pass).
            int cardWidth=footerHost.ClientSize.Width-footerHost.Padding.Horizontal;
            // 24 px inside the card; less when a narrow window leaves no room for it.
            int inset=Math.Min(24,Math.Max(8,(cardWidth-total)/2));
            bool single=cardWidth>=2*inset+total+300;
            footerHost.Height=(single?58:79)+footerHost.Padding.Bottom;
            int x=cardWidth-inset-total;
            status.SetBounds(inset,single?16:6,single?Math.Max(0,x-inset-14):cardWidth-2*inset,25);
            foreach(var action in visible)
            {
                action.SetBounds(x,single?11:34,action.Width,36);
                x+=action.Width+gap;
            }
        };
        footerHost.SizeChanged+=(s,e)=>{
            layoutFooter();
            // A height set while the window lays itself out does not move the footer up; lay out once more.
            if(footerHost.IsHandleCreated)footerHost.BeginInvoke(new Action(()=>editor.PerformLayout()));
        };
        export.VisibleChanged+=(s,e)=>layoutFooter();
        layoutFooter();
        driver.TextChanged+=(s,e)=>{if(!loading) RefreshDraftState();};
        money.ValueChanged+=(s,e)=>{if(!loading) RefreshDraftState();};
    }

    private static void SetupChoice(ComboBox combo, int width)
    {
        combo.Width=width;
        combo.DropDownStyle=ComboBoxStyle.DropDownList;
        combo.FlatStyle=FlatStyle.Flat;
        combo.BackColor=Field;
        combo.ForeColor=TextColor;
        combo.DrawMode=DrawMode.OwnerDrawFixed;
        combo.ItemHeight=25;
        combo.DrawItem+=(s,e)=>{
            bool selected=(e.State&DrawItemState.Selected)!=0 && (e.State&DrawItemState.ComboBoxEdit)==0;
            using(var fill=new SolidBrush(selected?Blue:Field)) e.Graphics.FillRectangle(fill,e.Bounds);
            if(e.Index>=0) TextRenderer.DrawText(e.Graphics,combo.GetItemText(combo.Items[e.Index]),combo.Font,
                Rectangle.Inflate(e.Bounds,-6,0),TextColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
    }

    // The window opens where it was closed (size, place, maximised), as long as that
    // spot is still on one of the screens; otherwise centred as before.
    private void RestoreWindowPlacement()
    {
        string[] parts=(PursuitSettings.Window??"").Split(',');
        int[] values=new int[5];
        if(parts.Length!=5)return;
        for(int i=0;i<5;i++)if(!int.TryParse(parts[i],NumberStyles.Integer,CultureInfo.InvariantCulture,out values[i]))return;
        var area=new Rectangle(values[0],values[1],Math.Max(MinimumSize.Width,values[2]),Math.Max(MinimumSize.Height,values[3]));
        bool visible=Screen.AllScreens.Any(screen=>{
            var overlap=Rectangle.Intersect(screen.WorkingArea,area);
            return overlap.Width>=200&&overlap.Height>=120;
        });
        if(!visible)return;
        StartPosition=FormStartPosition.Manual;
        Bounds=area;
        if(values[4]==1)WindowState=FormWindowState.Maximized;
    }

    private void StoreWindowPlacement()
    {
        var area=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
        if(area.Width<=0||area.Height<=0)return;
        PursuitSettings.Window=string.Join(",",new[]{area.X,area.Y,area.Width,area.Height,WindowState==FormWindowState.Maximized?1:0}
            .Select(value=>value.ToString(CultureInfo.InvariantCulture)));
        PursuitSettings.Save();
    }

    private void ShowHome() { ShowApplicationPage(home,"Oyun kütüphanesi"); }
    private void ShowEditor() { ShowApplicationPage(editor,"Underground 2"); TryLoadRememberedCatalog(); RefreshState(); }

    private void Run(Action work)
    {
        try { work(); }
        catch (Exception error)
        {
            if (!(error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                error is System.ComponentModel.Win32Exception)) throw;
            DarkMessage.Show(this,error.Message,"Pursuit Lab",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    private bool Pending
    {
        get
        {
            return working != null && (repairStaged || driver.Text!=working.Driver || (int)money.Value!=working.Money ||
                !working.Career.SequenceEqual(activeProfile.Career.Data) ||
                working.Garage!=null && !working.Garage.SequenceEqual(activeProfile.Garage.Data));
        }
    }
    private bool CanDiscard(IWin32Window owner=null)
    {
        return !Pending || DarkMessage.Show(owner??this,"Kaydedilmemiş değişiklikler silinsin mi?","Pursuit Lab",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;
    }

    private void ChooseFile()
    {
        using (var picker=new OpenFileDialog { Title="Underground 2 kariyer kaydı veya yedek ZIP", CheckFileExists=true,
            Filter="Tüm dosyalar|*.*" })
        {
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NFS Underground 2");
            if(Directory.Exists(folder)) picker.InitialDirectory=folder;
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            var incoming=new SavePackage(picker.FileName);
            if(CanDiscard())Open(incoming);
        }
    }

    internal void Open(string path) { Open(new SavePackage(path)); }

    private void Open(SavePackage incoming)
    {
        package=incoming;
        loading=true;
        profiles.Items.Clear();
        profiles.Items.AddRange(package.Profiles.ToArray());
        profiles.SelectedIndex=0;
        loading=false;
        LoadProfile(package.Profiles[0]);
        RememberRecent(package.PathName,false);
        ShowEditor();
    }

    private void ChangeSelection()
    {
        var next=profiles.SelectedItem as SavePackage.Profile;
        if(next==null) return;
        if(CanDiscard()) LoadProfile(next);
        else
        {
            loading=true;
            profiles.SelectedItem=activeProfile;
            loading=false;
        }
    }

    private void LoadProfile(SavePackage.Profile next)
    {
        activeProfile=next;
        working=next.Open();
        externalVisualSources.Clear();
        workspaceChecks=working.Checksums().Select(ok=>ok?1:2).ToArray();
        verified=workspaceChecks.All(check=>check==1);
        repairStaged=false;
        undoHistory.Clear();
        redoHistory.Clear();
        currentDraft=null;
        loading=true;
        driver.Text=working.Driver;
        money.Value=working.Money;
        loading=false;
        RefreshSlots();
        RefreshState();
    }

    private string SlotLabel(int i)
    {
        string name;
        uint key=working.Model(i);
        string state=working.Locked(i) ? "Kilitli" : !working.HasCar(i) ? "Boş" :
            models.TryGetValue(key,out name) ? name : "Araç " + key.ToString("X8");
        return (i+1) + "  ·  " + state;
    }

    private void RefreshSlots()
    {
        int i=slots.SelectedIndex;
        loading=true;
        slots.Items.Clear();
        if(working!=null)
        {
            slots.Items.AddRange(Enumerable.Range(0,working.SlotCount).Select(SlotLabel).Cast<object>().ToArray());
            slots.SelectedIndex=Math.Max(0,Math.Min(i,slots.Items.Count-1));
        }
        loading=false;
        RefreshSlot();
    }

    private bool Editable { get { return working!=null && activeProfile.Note==null; } }

    private void RefreshSlot()
    {
        int i=slots.SelectedIndex;
        loading=true;
        bool current=working!=null && i>=0;
        bool installed=current && working.HasCar(i) && !working.Locked(i);
        for(int part=0;part<unique.Length;part++)
        {
            uint value=installed?working.Unique(i,part):0;
            unique[part].Checked=value==1;
            unique[part].Enabled=Editable && installed && value<=1;
        }
        unlock.Enabled=Editable && current;
        tune.Enabled=Editable && installed;
        unlockParts.Enabled=Editable && installed;
        maxPerformance.Enabled=Editable && installed;
        presets.Enabled=Editable && installed;
        openAppearance.Enabled=openDyno.Enabled=Editable&&installed;
        slotState.Text=current?(i<5?"Ana kariyer kaydı":"GARAGE.DAT")+"  ·  "+SlotLabel(i):"Garajı görmek için kayıt aç.";
        loading=false;
        RefreshVehicleLibrary();
    }

    private void RefreshState()
    {
        if(sectionShots!=null)MarkSectionShotsStale();
        SyncWorkspaceShell();
        RefreshDraftState();
        RefreshSlot();
        RefreshSections();
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        if(sections==null||sections[activeSection]==null)return;
        MarkSectionShotsStale();
        LayoutWorkspaceDensity();
        sections[activeSection].PerformLayout();
    }

    private void RefreshDraftState()
    {
        bool changed=RecordDraft();
        undoButton.Enabled=undoHistory.Count>0;
        bool valid=working!=null && (verified || repairStaged);
        bool canWrite=Editable && valid;
        profiles.Enabled=working!=null;
        slots.Enabled=working!=null;
        driver.Enabled=money.Enabled=addMoney.Enabled=Editable;
        repair.Enabled=Editable && !valid;
        bool pending=Pending;
        review.Enabled=canWrite && pending;
        backups.Enabled=package!=null&&!package.IsPaired;
        resetPending.Enabled=pending;
        bool exportOnly=RequiresExport;
        saveButton.Text=exportOnly?(package.IsPaired?"ZIP olarak dışa aktar":"Yeni adla dışa aktar"):"Yedekle ve kaydet";
        saveButton.AccessibleName=saveButton.Text;
        saveButton.Enabled=canWrite&&(pending||package.IsPaired);
        export.Enabled=canWrite;
        export.Visible=!exportOnly;
        status.ForeColor=working==null?Muted:valid&&!pending?Good:Color.FromArgb(242,184,80);
        status.Text=working==null?"Bir kariyer kaydı veya tarayıcı yedeği aç.":
            activeProfile.Note??(!valid?"Checksum hatası var. Kaydetmeden önce onar.":
            pending?(package.IsPaired?"Kariyer ve garajı birlikte ZIP olarak dışa aktar.":!package.ExportsZip && driver.Text!=working.Driver?"Ad değişikliği için Dışa aktar’ı kullan.":"Değişiklikler kaydedilmeyi bekliyor."):"Kayıt bütünlüğü doğrulandı  ·  " + working.SlotCount + " garaj yuvası");
        if(working!=null)RefreshOverviewDraft();
        // A new prepared change: the save button catches the eye once.
        var save=saveButton as EditorButton;
        if(changed&&undoHistory.Count>0&&save!=null&&saveButton.Enabled)save.Pulse();
    }

    // True when the draft really changed (and was recorded for "Geri al").
    private bool RecordDraft()
    {
        if(working==null||loading)return false;
        if(currentDraft!=null && currentDraft.Driver==driver.Text && currentDraft.Money==money.Value &&
            currentDraft.Repair==repairStaged && working.Career.SequenceEqual(currentDraft.Career) &&
            (working.Garage==null||working.Garage.SequenceEqual(currentDraft.Garage)))return false;
        if(currentDraft!=null)
        {
            if(undoHistory.Count==32)undoHistory.RemoveAt(0);
            undoHistory.Add(currentDraft);
            // A fresh change ends the "Yinele" chain.
            redoHistory.Clear();
        }
        currentDraft=new UndoState {
            Career=(byte[])working.Career.Clone(), Garage=working.Garage==null?null:(byte[])working.Garage.Clone(),
            Driver=driver.Text, Money=money.Value, Repair=repairStaged
        };
        return true;
    }

    private readonly List<UndoState> redoHistory=new List<UndoState>();

    private void UndoDraft()
    {
        if(working==null||undoHistory.Count==0)return;
        if(currentDraft!=null)redoHistory.Add(currentDraft);
        int last=undoHistory.Count-1;
        ApplyDraft(undoHistory[last]);
        undoHistory.RemoveAt(last);
    }

    // Ctrl+Y: steps forward again after "Geri al".
    private void RedoDraft()
    {
        if(working==null||redoHistory.Count==0)return;
        if(currentDraft!=null)undoHistory.Add(currentDraft);
        int last=redoHistory.Count-1;
        var next=redoHistory[last];
        redoHistory.RemoveAt(last);
        ApplyDraft(next);
    }

    private void ApplyDraft(UndoState state)
    {
        currentDraft=state;
        Buffer.BlockCopy(currentDraft.Career,0,working.Career,0,currentDraft.Career.Length);
        if(currentDraft.Garage!=null)
            Buffer.BlockCopy(currentDraft.Garage,0,working.Garage,0,currentDraft.Garage.Length);
        repairStaged=currentDraft.Repair;
        loading=true;
        try
        {
            driver.Text=currentDraft.Driver;
            money.Value=currentDraft.Money;
        }
        finally { loading=false; }
        RefreshSlots();
        RefreshState();
    }

    private UndergroundSave Prepared()
    {
        if (!Editable || !(verified || repairStaged))
            throw new InvalidDataException("Önce kaydın bütünlüğünü kontrol et.");
        var copy=new UndergroundSave(working.Career);
        // A staged career change may invalidate the old companion fingerprint until export.
        if(working.Garage!=null)
        {
            byte[] garage=(byte[])working.Garage.Clone();
            Buffer.BlockCopy(BitConverter.GetBytes(UndergroundSave.Fingerprint(copy.Career)),0,garage,8,8);
            copy=new UndergroundSave(copy.Career,garage);
        }
        copy.ChangeProfile(driver.Text,(int)money.Value);
        return copy;
    }

    private void Review()
    {
        var lines=CompareProfiles(activeProfile.Open(),Prepared());
        if(repairStaged)lines.Insert(0,"Checksum onarımı");
        ShowReview(lines.ToArray());
    }

    private List<string> CompareProfiles(UndergroundSave old,UndergroundSave next)
    {
        var lines=new List<string>();
        if(next.Driver!=old.Driver) lines.Add("Sürücü adı  " + old.Driver + " → " + next.Driver);
        if(next.Money!=old.Money) lines.Add("Para  " + old.Money.ToString("N0") + " → " + next.Money.ToString("N0"));
        if(next.Stage!=old.Stage) lines.Add("Kariyer aşaması  " + StageName(old.Stage) + " → " + StageName(next.Stage));
        AddCareerReview(old,next,lines);
        AddInboxReview(old,next,lines);
        if(old.SlotCount!=next.SlotCount)lines.Add("Garaj kapasitesi  "+old.SlotCount+" → "+next.SlotCount);
        for(int i=0;i<Math.Min(old.SlotCount,next.SlotCount);i++)
        {
            if(old.HasCar(i) && next.HasCar(i) && old.Model(i)!=next.Model(i))
                lines.Add("Yuva " + (i+1) + "  ·  " + ModelName(old.Model(i))+" → "+ModelName(next.Model(i)));
            if(!old.HasCar(i) && next.HasCar(i))
                lines.Add("Yuva " + (i+1) + "  ·  " + ModelName(next.Model(i)) + " eklendi");
            if(old.HasCar(i)&&!next.HasCar(i))lines.Add("Yuva "+(i+1)+"  ·  "+ModelName(old.Model(i))+" çıkarıldı");
            if(old.Locked(i)!=next.Locked(i))lines.Add("Yuva "+(i+1)+(next.Locked(i)?"  ·  Kilitlendi":"  ·  Kilit açıldı"));
            if(!old.HasCar(i)||!next.HasCar(i))continue;
            var visuals=UndergroundSave.VisualGroups.Where((name,g)=>old.VisualDiffers(i,next,i,g)).ToArray();
            if(visuals.Length>0 && old.HasCar(i)) lines.Add("Yuva " + (i+1) + "  ·  " + string.Join(", ",visuals));
            var setups=UndergroundSave.DynoSetups.Where((name,d)=>
                !old.ReadCurve(i,d,false).SequenceEqual(next.ReadCurve(i,d,false)) ||
                !old.ReadCurve(i,d,true).SequenceEqual(next.ReadCurve(i,d,true)) ||
                !old.ReadDynoParameters(i,d).SequenceEqual(next.ReadDynoParameters(i,d))).ToArray();
            if(setups.Length>0 && old.HasCar(i)) lines.Add("Yuva " + (i+1) + "  ·  Dyno " + string.Join(", ",setups));
            var unlocked=UndergroundSave.UnlockNames.Where((name,c)=>old.UnlockCount(i,c)!=next.UnlockCount(i,c)).ToArray();
            if(unlocked.Length>0) lines.Add("Yuva "+(i+1)+"  ·  Parça kilitleri "+string.Join(", ",unlocked));
            var parts=UndergroundSave.UniqueNames.Where((name,p)=>old.Unique(i,p)!=next.Unique(i,p)).ToArray();
            if(parts.Length>0) lines.Add("Yuva "+(i+1)+"  ·  "+string.Join(", ",parts));
            var ordinary=performance.Where(part=>old.Installed(i,part.Id)!=next.Installed(i,part.Id))
                .Select(part=>part.Name+(next.Installed(i,part.Id)==1?" eklendi":" çıkarıldı")).ToArray();
            if(ordinary.Length>0) lines.Add("Yuva "+(i+1)+"  ·  "+string.Join(", ",ordinary));
        }
        return lines;
    }

    private bool RequiresExport
    {
        get { return working!=null&&(package.IsPaired||!package.IsZip&&driver.Text!=working.Driver); }
    }

    private void SaveOrExport()
    {
        if(PursuitSettings.ConfirmSave&&Pending&&
            DarkMessage.Show(this,"Hazırlanan değişiklikler dosyaya yazılsın mı?","Pursuit Lab",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        if(RequiresExport)Export();
        else Save();
    }

    private void Save()
    {
        if(!saveButton.Enabled) return;
        byte[] updated=package.Build(activeProfile,Prepared());
        int index=profiles.SelectedIndex;
        string path=package.PathName;
        string backup;
        try{backup=package.ReplaceWithBackup(updated);}
        catch(SaveChangedException){OpenSaveConflict();return;}
        Open(path);
        if(index>0 && index<profiles.Items.Count) profiles.SelectedIndex=index;
        status.Text="Kaydedildi  ·  Yedek: " + Path.GetFileName(backup);
        if(workspaceHealth!=null)workspaceHealth.Confirm();
    }

    private void Export()
    {
        if(!export.Enabled) return;
        var next=Prepared();
        if(!package.ExportsZip && next.Driver!=working.Driver &&
            (next.Driver.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || next.Driver.TrimEnd(' ','.')!=next.Driver))
            throw new InvalidDataException("Yeni profil adı Windows’ta dosya adı olarak kullanılamıyor.");
        using(var picker=new SaveFileDialog { FileName=package.ExportsZip ? Path.GetFileNameWithoutExtension(package.PathName)+"-pursuit.zip" :
            next.Driver, AddExtension=package.ExportsZip, DefaultExt=package.ExportsZip?"zip":"",
            Filter=package.ExportsZip?"ZIP arşivi|*.zip":"Tüm dosyalar|*.*", OverwritePrompt=true })
        {
            if(picker.ShowDialog(this)!=DialogResult.OK) return;
            if(!package.ExportsZip && next.Driver!=working.Driver &&
                !string.Equals(Path.GetFileName(picker.FileName),next.Driver,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Dosya adı yeni sürücü adıyla aynı olmalı.");
            package.EnsureExportDestination(picker.FileName);
            byte[] bytes=package.Build(activeProfile,next);
            WriteExport(picker.FileName,bytes);
            status.Text="Kopya dışa aktarıldı  ·  " + Path.GetFileName(picker.FileName);
        }
    }

}

