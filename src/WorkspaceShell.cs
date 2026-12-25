using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private Panel emptyWorkspace, editorFooter, workspaceHeader;
    private Label gameDataReady;
    private Button workspaceOpen,workspaceLocal;
    private Label workspaceState;
    private HealthBadge workspaceHealth;
    private Action workspaceLayout;
    private readonly ToolTip workspaceTips=new ToolTip();
    private int[] workspaceChecks=new int[3];
    private Control workspaceNavigation;
    private readonly Button[] libraryOpen=new Button[3];
    private readonly Label[] libraryStatus=new Label[3];
    private const string LibraryHint="Bir oyun seç veya kayıt ya da veri paketi bırak.";
    private readonly Font homeHeading=Ink.Display(42);
    private readonly Font homeSubtitle=Ink.Face(12,false);
    private static readonly Color Surface=Ink.Surface;

    private void BuildHome()
    {
        home.Dock=DockStyle.Fill;
        home.BackColor=Canvas;
        var hero=new EditorCard{Height=178,BackColor=Ink.Surface,GradientEnd=Ink.Field,
            Lane=Ink.Alpha(Blue,0.20f),Edge=Blue,Corner=10};
        Put(home,hero,28,73);
        var heading=Caption("OYUN KÜTÜPHANESİ",TextColor,homeHeading);
        heading.BackColor=Color.Transparent;
        Put(hero,heading,20,30);
        var help=Caption(LibraryHint,Muted,homeSubtitle);
        help.BackColor=Color.Transparent;
        Put(hero,help,26,114);
        var browse=ActionButton("Kayıt dosyası aç…",181,ChooseLibraryFile);
        GiveIcon(browse,"open",18);
        Put(hero,browse,0,109);
        recentButton=ActionButton("Son açılanlar ▾",153,ShowRecentSaves);
        recentButton.Enabled=recentSaves.Count>0;
        Put(hero,recentButton,0,109);

        var games=new TableLayoutPanel{ColumnCount=3,RowCount=1,Height=248,Margin=Padding.Empty};
        games.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        games.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        home.AutoScroll=true;
        games.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        Put(home,games,28,268);
        AddGame(games,0,"UNDERGROUND 2","BAYVIEW  /  2004",
            "Garaj, araç tasarımı, Dyno ve kariyer.","library-underground2-cover.jpg",
            ActionButton("Underground 2’yi aç",209,EnterUnderground,true),
            ActionButton("Yerel kayıtlar…",147,OpenLocalSaves));
        AddGame(games,1,"MOST WANTED","ROCKPORT  /  2005",
            "Blacklist, polis takibi, garaj ve performans.","library-mostwanted-cover.jpg",
            ActionButton("Most Wanted’ı aç",209,OpenMostWanted,true),null);
#if CARBON
        AddGame(games,2,"CARBON","PALMONT  /  2006","Garaj, polis kayıtları, ekip ve yedekler. Yazma deneysel.",null,
            ActionButton("Carbon’u aç",209,OpenCarbon,true),null);
#else
        // Carbon is not part of the release yet: the card announces it and cannot be opened.
        var carbonSoon=ActionButton("Yakında",209,()=>{});
        carbonSoon.Enabled=false;
        AddGame(games,2,"CARBON","PALMONT  /  2006","Carbon kayıt düzenleyicisi geliştiriliyor.",null,carbonSoon,null);
#endif

        Action layout=()=>{
            hero.Width=games.Width=Math.Max(1,home.ClientSize.Width-56);
            browse.Left=hero.Width-browse.Width-24;
            recentButton.Left=browse.Left-recentButton.Width-8;
            int top=Math.Min(97,Math.Max(28,(home.ClientSize.Height-460)/2));
            hero.Top=top;
            games.Top=hero.Bottom+17;
            int columns=games.Width>=1230?3:games.Width>=820?2:1;
            games.ColumnCount=columns; games.RowCount=(3+columns-1)/columns;
            games.ColumnStyles.Clear(); games.RowStyles.Clear();
            for(int i=0;i<columns;i++)games.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));
            for(int i=0;i<games.RowCount;i++)games.RowStyles.Add(new RowStyle(SizeType.Absolute,256));
            for(int i=0;i<3;i++)games.SetCellPosition(libraryOpen[i].Parent,new TableLayoutPanelCellPosition(i%columns,i/columns));
            games.Height=games.RowCount*256;
        };
        BindLibraryDrop(home,help);
        home.SizeChanged+=(s,e)=>layout();
        layout();
    }

    private void AddGame(TableLayoutPanel games,int column,string name,string city,string summary,string artwork,
        Button open,Button alternate)
    {
        var card=new EditorCard { BackColor=Card, Corner=10,Dock=DockStyle.Fill,Margin=new Padding(4,0,4,8)};
        games.Controls.Add(card,column,0);
        // Without the cover files (they are EA's and not in the public source) the card draws its own pattern.
        if(artwork!=null&&!HasResource(artwork))artwork=null;
        if(artwork!=null)
        {
            Bitmap image;
            using(var stream=Resource(artwork))
            using(var source=new Bitmap(stream))image=new Bitmap(source);
            bool underground=artwork.IndexOf("underground2",StringComparison.OrdinalIgnoreCase)>=0;
            float cropTop=underground?0.42f:0.36f;
            int shadeAlpha=underground?72:48;
            card.PaintLayer=(graphics,bounds,shape)=>PaintLibraryArtwork(graphics,bounds,shape,image,cropTop,shadeAlpha);
            card.Disposed+=(s,e)=>image.Dispose();
        }
        if(artwork==null)card.PaintLayer=(graphics,bounds,shape)=>{
            var state=graphics.Save(); graphics.SetClip(shape);
            using(var pen=new Pen(Ink.Alpha(Ink.Accent,0.20f),3))
                for(int x=bounds.Width/2;x<bounds.Width+bounds.Height;x+=22)graphics.DrawLine(pen,x,0,x-bounds.Height,bounds.Height);
            graphics.Restore(state);
        };
        var cityLabel=Caption(city,AccentText,bold);cityLabel.BackColor=Color.Transparent;
        var nameLabel=Caption(name,TextColor,title);nameLabel.BackColor=Color.Transparent;
        var summaryLabel=Caption(summary,Muted,regular);summaryLabel.BackColor=Color.Transparent;
        Put(card,cityLabel,22,23);
        Put(card,nameLabel,18,54);
        Put(card,summaryLabel,23,117);
        libraryOpen[column]=open;
        libraryStatus[column]=Caption("",Muted,regular);
        libraryStatus[column].AutoSize=false;
        libraryStatus[column].AutoEllipsis=true;
        libraryStatus[column].BackColor=Color.Transparent;
        libraryStatus[column].SetBounds(23,147,365,22);
        card.Controls.Add(libraryStatus[column]);
        if(alternate==null)open.Width=365;
        Put(card,open,23,188);
        if(alternate!=null)Put(card,alternate,244,188);
    }

    private static void PaintLibraryArtwork(Graphics graphics,Rectangle bounds,GraphicsPath shape,
        Bitmap artwork,float cropTop,int shadeAlpha)
    {
        if(bounds.Width<2||bounds.Height<2)return;
        var state=graphics.Save();
        try
        {
            graphics.SetClip(shape);
            graphics.SmoothingMode=SmoothingMode.HighQuality;
            graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
            int artLeft=(int)(bounds.Width*0.35f);
            var area=new Rectangle(artLeft,0,bounds.Width-artLeft,bounds.Height);
            int sourceY=(int)(artwork.Height*cropTop);
            int sourceHeight=Math.Min(artwork.Height-sourceY,(int)(artwork.Width*(float)area.Height/area.Width));
            var source=new Rectangle(0,sourceY,artwork.Width,sourceHeight);
            graphics.DrawImage(artwork,area,source,GraphicsUnit.Pixel);
            using(var shade=new SolidBrush(Color.FromArgb(shadeAlpha,0,0,0)))graphics.FillRectangle(shade,area);
            using(var fade=new LinearGradientBrush(bounds,Card,Color.FromArgb(35,Card),0f))
            {
                fade.InterpolationColors=new ColorBlend{
                    Positions=new[]{0f,0.34f,0.62f,1f},
                    Colors=new[]{Card,Card,Color.FromArgb(210,Card),Color.FromArgb(40,Card)}};
                graphics.FillRectangle(fade,bounds);
            }
        }
        finally{graphics.Restore(state);}
    }

    protected override bool ProcessCmdKey(ref Message message,Keys keys)
    {
        if(editor.Visible&&working!=null&&!PursuitOpening.IsPlaying(this))
        {
            if(keys==(Keys.Control|Keys.Z)){UndoDraft();return true;}
            // Ctrl+Y (or Ctrl+Shift+Z): step forward again after "Geri al".
            if(keys==(Keys.Control|Keys.Y)||keys==(Keys.Control|Keys.Shift|Keys.Z)){RedoDraft();return true;}
            // Ctrl+S: the footer's main action, when it is available.
            if(keys==(Keys.Control|Keys.S)){if(saveButton.Enabled)saveButton.PerformClick();return true;}
            // Ctrl+1 … Ctrl+6: tabs in screen order.
            int tab=(int)(keys&Keys.KeyCode)-(int)Keys.D1;
            if((keys&Keys.Modifiers)==Keys.Control&&tab>=0&&tab<NavigationOrder.Length){SelectSection(NavigationOrder[tab]);return true;}
            // Ctrl+F: the search box on the open page.
            if(keys==(Keys.Control|Keys.F)){GameIcons.FocusSearch(sections[activeSection]);return true;}
        }
        if(keys==(Keys.Control|Keys.O)&&!PursuitOpening.IsPlaying(this))
        {
            Run(ChooseLibraryFile);
            return true;
        }
        return base.ProcessCmdKey(ref message,keys);
    }

    private void BindLibraryDrop(Control target,Label hint)
    {
        target.AllowDrop=true;
        target.DragEnter+=(s,e)=>{
            string path=DroppedFile(e.Data);
            bool accepted=(e.AllowedEffect&DragDropEffects.Copy)!=0&&path!=null;
            e.Effect=accepted?DragDropEffects.Copy:DragDropEffects.None;
            hint.Text=accepted?(IsGamePack(path)?"Oyun verilerini içe aktarmak için bırak.":"Kaydı açmak için bırak."):LibraryHint;
        };
        target.DragLeave+=(s,e)=>hint.Text=LibraryHint;
        target.DragDrop+=(s,e)=>{
            hint.Text=LibraryHint;
            string path=DroppedFile(e.Data);
            if((e.AllowedEffect&DragDropEffects.Copy)!=0&&path!=null)Run(()=>OpenFromLibrary(path));
        };
        foreach(Control child in target.Controls)BindLibraryDrop(child,hint);
    }

    private static string DroppedFile(IDataObject data)
    {
        if(data==null)return null;
        var files=data.GetData(DataFormats.FileDrop,false) as string[];
        return files!=null&&files.Length==1&&File.Exists(files[0])?files[0]:null;
    }

    private void ChooseLibraryFile()
    {
        using(var picker=new OpenFileDialog{Title="Pursuit Lab · Kayıt veya veri paketi aç",CheckFileExists=true,
            Filter="Tüm dosyalar|*.*|Pursuit Lab oyun verileri|*.plu2data"})
            if(picker.ShowDialog(this)==DialogResult.OK)OpenFromLibrary(picker.FileName);
    }

    private static bool IsGamePack(string path)
    {
        return string.Equals(Path.GetExtension(path),".plu2data",StringComparison.OrdinalIgnoreCase);
    }

    internal void OpenFromLibrary(string path)
    {
        if(IsGamePack(path))
        {
            ImportGamePack(path);
            EnterUnderground();
            gameDataReady.Text="Oyun verileri hazır";
            return;
        }
        byte[] candidate=File.ReadAllBytes(path);
#if CARBON
        if(CarbonSave.Recognizes(candidate)){OpenCarbonFile(path,candidate);return;}
#else
        if(IsCarbonSave(candidate))
        {
            DarkMessage.Show(this,"Bu bir Need for Speed Carbon kaydı. Carbon desteği henüz hazır değil, sonraki bir sürümde eklenecek.\n\nDosyada hiçbir değişiklik yapılmadı.",
                "Carbon yakında",MessageBoxButtons.OK,MessageBoxIcon.Information);
            return;
        }
#endif
        if(WindowsSaveProfiles.ReadRecord(path)!=null)
        {
            if(mostWanted!=null&&mostWanted.HostedBusy)throw new IOException("Most Wanted kayıt taraması sürüyor. Tamamlanınca tekrar aç.");
            if(mostWanted==null)OpenMostWantedSource(SaveSource.Windows);
            mostWanted.OpenHostedFile(path);
            ShowApplicationPage(mostWanted,"Most Wanted");
            return;
        }

        SavePackage incoming;
        try{incoming=new SavePackage(path);}
        catch(InvalidDataException error)
        {
            throw new InvalidDataException("Desteklenen bir Most Wanted veya Underground 2 kaydı açılamadı.\n"+error.Message,error);
        }
        if(CanDiscard())Open(incoming);
    }

    private void RefreshLibraryCards()
    {
        var u2=activeProfile==null?null:driver.Text;
        var mw=mostWanted==null?null:mostWanted.HostedProfileName;
        SetLibraryStatus(0,u2,working!=null&&Pending,"Underground 2’yi aç");
        SetLibraryStatus(1,mw,mostWanted!=null&&mostWanted.HostedHasPending,"Most Wanted’ı aç");
#if CARBON
        SetLibraryStatus(2,carbonAlias,false,"Carbon’u aç");
#endif
    }

#if !CARBON
    // Enough to tell a Carbon PC save apart: "20CM" and its fixed size, 0x4602C bytes.
    private static bool IsCarbonSave(byte[] d)
    {
        return d.Length==0x4602C&&BitConverter.ToUInt32(d,0)==0x4D433032&&BitConverter.ToUInt32(d,4)==0x4602C;
    }
#endif

    private void SetLibraryStatus(int index,string profile,bool pending,string defaultAction)
    {
        libraryOpen[index].Text=profile==null?defaultAction:"Oturuma dön";
        libraryOpen[index].AccessibleName=libraryOpen[index].Text;
        libraryStatus[index].Text=profile==null?"":(profile.Length==0?"İsimsiz profil":profile)+
            (pending?"  ·  Değişiklikler bekliyor":"  ·  Kayıt açık");
        libraryStatus[index].ForeColor=pending?Ink.Warn:Good;
    }

    private void EnterUnderground()
    {
        SelectSection(activeSection);
        ShowEditor();
    }

    private void BuildEmptyWorkspace(Panel body)
    {
        emptyWorkspace=new Panel{Dock=DockStyle.Fill,BackColor=Canvas};
        body.Controls.Add(emptyWorkspace);
        var card=new EditorCard { BackColor=Card, Corner=10,Size=new Size(654,278)};
        emptyWorkspace.Controls.Add(card);
        Put(card,IconPicture("nav_save",48),27,23);
        Put(card,Caption("Bayview’deki kaydını aç",TextColor,subheading),26,81);
        Put(card,Caption("Windows’ta bulunan profillerden birini seç veya elindeki kayıt dosyasını aç.",Muted,regular),27,126);
        Put(card,Caption("Kariyer dosyası ve profil ZIP’i desteklenir.",Muted,regular),27,154);
        var local=ActionButton("Yerel kayıtları bul",184,OpenLocalSaves,true);
        GiveIcon(local,"nav_profile",20);
        Put(card,local,27,208);
        var browse=ActionButton("Dosya veya ZIP aç…",191,ChooseFile);
        GiveIcon(browse,"open",20);
        Put(card,browse,222,208);
        gameDataReady=Caption("",Good,bold);
        Put(card,gameDataReady,430,217);
        CenterEntryCard(emptyWorkspace,card);
    }

    private static Panel WorkspaceCard(Panel page,int minimumWidth,int height)
    {
        var card=new EditorCard { BackColor=Card, Corner=10,Height=height};
        Put(page,card,24,13);
        Action layout=()=>card.Width=Math.Max(minimumWidth,page.ClientSize.Width-48);
        page.SizeChanged+=(s,e)=>layout();
        layout();
        return card;
    }

    private void OpenWorkspaceIntegrity()
    {
        if(working==null)return;
        using(var dialog=PanelDialog("Kayıt bütünlüğü",500,210))
        {
            Put(dialog,Caption("Kayıt bütünlüğü",TextColor,subheading),20,16);
            Put(dialog,Caption(workspaceHealth.Details,Muted,regular),23,67);
            var close=ActionButton("Kapat",110,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,365,145);
            var repairNow=ActionButton("Checksum’ları onar",185,()=>{
                repairStaged=true;
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            repairNow.Enabled=repair.Enabled;
            Put(dialog,repairNow,23,145);
            dialog.ShowDialog(this);
        }
    }

    private void LayoutWorkspaceDensity()
    {
        if(workspaceHeader==null||workspaceNavigation==null)return;
        bool compact=ClientSize.Height<710;
        workspaceHeader.Height=compact?123:133;
        workspaceNavigation.Top=compact?73:78;
    }

    private void SyncWorkspaceShell()
    {
        bool active=working!=null;
        editorFooter.Visible=active;
        workspaceHeader.Visible=active;
        workspaceHealth.Visible=active;
        workspaceHealth.SetStates(workspaceChecks);
        workspaceLayout();
        workspaceOpen.Visible=workspaceLocal.Visible=profiles.Visible=active;
        if(profiles.Parent is FieldFrame)profiles.Parent.Visible=active;
        workspaceNavigation.Visible=active;
        workspaceState.Text=active?(package.IsPaired?"Windows kaydı + GARAGE.DAT":package.IsZip?"Profil ZIP’i":"Windows kaydı")+
            "   ·   "+Path.GetFileName(package.PathName):"";
        workspaceTips.SetToolTip(workspaceState,active?package.PathName:null);
        for(int i=0;i<sections.Length;i++)sections[i].Visible=active&&i==activeSection;
        emptyWorkspace.Visible=!active;
        if(!active)emptyWorkspace.BringToFront();
    }

}
