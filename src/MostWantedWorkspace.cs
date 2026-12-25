using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private const string Version="1.0.0";
    private readonly Panel workspace=new Panel(), sharedHeader=new Panel(), mwSources=new Panel();
    private readonly SaveSourceSession mwBrowser=new SaveSourceSession(), mwWindows=new SaveSourceSession();
    private SaveWindow mostWanted;
    private Label sharedContext;
    private Button libraryButton,gameDataButton;
    private Action layoutSharedHeader;

    private void BuildApplicationShell()
    {
        workspace.Dock=DockStyle.Fill;
        workspace.BackColor=Canvas;
        sharedHeader.Dock=DockStyle.Top;
        sharedHeader.Height=57;
        sharedHeader.BackColor=Canvas;
        Controls.Add(workspace);
        Controls.Add(sharedHeader);
        Put(sharedHeader,new HeaderWordmark(),16,4);
        Put(sharedHeader,new Panel{BackColor=Line,Size=new Size(1,24)},246,16);
        sharedContext=Caption("",TextColor,Ink.Face(11,true));
        Put(sharedHeader,sharedContext,261,17);
        libraryButton=ActionButton("‹ Oyunlar",111,ShowHome);
        libraryButton.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        libraryButton.SetBounds(ClientSize.Width-127,11,111,32);
        sharedHeader.Controls.Add(libraryButton);
        var appearance=ActionButton("Ayarlar",113,OpenApplicationSettings);
        appearance.Image=GameIcons.Gear(17);
        appearance.Disposed+=(s,e)=>appearance.Image.Dispose();
        Put(sharedHeader,appearance,0,11);
        appearance.Height=32;
        gameDataButton=ActionButton("Oyun verileri…",124,OpenGameData);
        gameDataButton.Visible=false;
        Put(sharedHeader,gameDataButton,0,11);
        gameDataButton.Height=32;
        Action layoutHeader=()=>{
            libraryButton.Left=sharedHeader.ClientSize.Width-libraryButton.Width-16;
            appearance.Left=(libraryButton.Visible?libraryButton.Left-8:sharedHeader.ClientSize.Width-16)-appearance.Width;
            gameDataButton.Left=appearance.Left-gameDataButton.Width-8;
        };
        layoutSharedHeader=layoutHeader;
        sharedHeader.SizeChanged+=(s,e)=>layoutHeader();
        libraryButton.VisibleChanged+=(s,e)=>layoutHeader();
        layoutHeader();
        var border=new Panel{Dock=DockStyle.Bottom,Height=1,BackColor=Line};
        sharedHeader.Controls.Add(border);

        workspace.Controls.Add(editor);
        workspace.Controls.Add(home);
        BuildMostWantedSources();
    }

    // Name, author and licence, GitHub repository, what it was used for. The web version has the same list in ui.js.
    private static readonly string[][] Credits={
        new[]{"NFSU2 Savegame Editor","Christopher Hack  ·  MIT","hackch/NFSU2-Savegame-Editor","Underground 2 kayıt biçimi, performans kataloğu, araç adları ve Dyno motoru."},
        new[]{"nfsu2profilemaster","GabriLex  ·  MIT","GabriLex/nfsu2profilemaster","Underground 2 araç kataloğunun kaynak verileri."},
        new[]{"nfsu2-web","th0mk  ·  MIT","th0mk/nfsu2-web","GARAGE.DAT ve profil ZIP biçimi."},
        new[]{"nfs-mw-save-editor","sprintstate  ·  GPL-3.0","sprintstate/nfs-mw-save-editor","Most Wanted kayıt düzeni, Blacklist tabloları, kariyer aşaması ve araç şablonları."},
        new[]{"NFSU2 Save Editor","Starladdey  ·  MIT","Starladdey/nfsu2-save-editor","Geliştirme sırasında kullanılan test kayıtları."},
        new[]{"NFSU2SaveEditorV2","matheusdmm","matheusdmm/NFSU2SaveEditorV2","Checksum onarımını denemek için kullanılan test kaydı."}
    };

    private void OpenApplicationSettings()
    {
        using(var dialog=PanelDialog("Ayarlar",760,700))
        {
            var body=new Panel{AutoScroll=true,BackColor=Ink.Surface,Bounds=new Rectangle(0,0,760,636)};
            dialog.Controls.Add(body);
            Put(body,Caption("Ayarlar",TextColor,Ink.Display(26)),28,18);
            Put(body,Caption("Değişiklikler hemen uygulanır ve bir sonraki açılış için saklanır.",Muted,regular),30,60);
            int top=98;
            Func<string,string,EditorCard> section=(title,note)=>{
                var card=new EditorCard{BackColor=Card,Corner=10,Width=700};
                Put(body,card,28,top);
                Put(card,new SlashMark{Size=new Size(12,20)},20,19);
                Put(card,Caption(title.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")),TextColor,Ink.Face(11,true)),40,18);
                if(note!=null)Put(card,Caption(note,Muted,Ink.Face(9,false)),22,46);
                return card;
            };
            Action<EditorCard> close=card=>{
                card.Height=card.Controls.Cast<Control>().Max(control=>control.Bottom)+18;
                top=card.Bottom+14;
            };
            Func<EditorCard,int,string,string,bool,Action<bool>,CheckBox> check=(card,y,text,help,value,changed)=>{
                var box=new DarkCheckBox{Text=text,Checked=value,AutoSize=true,ForeColor=TextColor,Cursor=Cursors.Hand};
                Put(card,box,22,y);
                if(help!=null)Put(card,Caption(help,Muted,Ink.Face(8,false)),41,y+24);
                box.CheckedChanged+=(s,e)=>{changed(box.Checked);PursuitSettings.Save();};
                return box;
            };

            var language=section("Dil",null);
            var languagePicker=new ComboBox{AccessibleName="Arayüz dili"};
            SetupChoice(languagePicker,155);
            languagePicker.Items.AddRange(UiText.Names.Cast<object>().ToArray());
            languagePicker.SelectedIndex=Math.Max(0,Array.IndexOf(UiText.Codes,PursuitSettings.Language));
            Put(language,languagePicker,22,52);
            var applyLanguage=ActionButton("Dili uygula",156,()=>{
                string code=UiText.Codes[languagePicker.SelectedIndex];
                if(code==PursuitSettings.Language)return;
                if(mostWanted!=null&&!mostWanted.AllowHostExit())return;
                PursuitSettings.Language=code;
                PursuitSettings.Save();
                dialog.Tag=code;
                dialog.DialogResult=DialogResult.Retry;
            });
            applyLanguage.Enabled=false;
            languagePicker.SelectedIndexChanged+=(s,e)=>applyLanguage.Enabled=
                languagePicker.SelectedIndex>=0&&UiText.Codes[languagePicker.SelectedIndex]!=PursuitSettings.Language;
            Put(language,applyLanguage,190,50);
            close(language);

            int selectedAccent=PursuitSettings.AccentIndex;
            var look=section("Görünüm",null);
            Put(look,Caption("Vurgu rengi",Muted,Ink.Face(9,true)),22,53);
            var swatches=new List<AccentSwatch>();
            var accentName=Caption(PursuitSettings.Accents[selectedAccent].Name,TextColor,bold);
            Put(look,accentName,292,83);
            for(int i=0;i<PursuitSettings.Accents.Length;i++)
            {
                var swatch=new AccentSwatch(i){Chosen=i==selectedAccent};
                Put(look,swatch,20+i*49,75);
                swatches.Add(swatch);
                swatch.Click+=(s,e)=>{
                    selectedAccent=swatch.Index;
                    ApplyApplicationAccent(selectedAccent);
                    accentName.Text=PursuitSettings.Accents[selectedAccent].Name;
                    foreach(var choice in swatches){choice.Chosen=choice.Index==selectedAccent;choice.Invalidate();}
                };
            }
            check(look,130,"Hafif animasyonlar","Sayfa geçişleri, sayaçlar ve yumuşak kaydırma.",StudioMotion.Enabled,on=>{
                StudioMotion.Enabled=PursuitSettings.Motion=on;
            });
            check(look,180,"Açılış animasyonu","Uygulama açılırken logo gösterisi. Animasyonlar kapalıyken gösterilmez.",PursuitSettings.Intro,
                on=>PursuitSettings.Intro=on);
            check(look,230,"Üstte kayıt sağlığı göstergesini göster","Açık kaydın bütünlük durumunu üst çubukta gösterir.",PursuitSettings.HealthChips,on=>{
                PursuitSettings.HealthChips=on;ApplyApplicationDisplaySettings();
            });
            close(look);

            var safety=section("Kayıt güvenliği",null);
            Put(safety,Caption("Saklanacak otomatik yedek",TextColor,regular),22,57);
            var keep=new NumericUpDown{Minimum=5,Maximum=500,Value=PursuitSettings.BackupKeep,
                Width=92,BackColor=Field,ForeColor=TextColor,AccessibleName="Saklanacak yedek sayısı"};
            Put(safety,keep,232,52);
            keep.ValueChanged+=(s,e)=>{PursuitSettings.BackupKeep=(int)keep.Value;PursuitSettings.Save();};
            Put(safety,Caption("Her kayıttan önce yedek alınır. Sınır dolunca en eski yedek temizlenir.",Muted,Ink.Face(8,false)),22,86);
            check(safety,112,"Kaydetmeden önce onay sor","Yazılacak değişiklikleri onaylamadan dosyaya dokunmaz.",PursuitSettings.ConfirmSave,
                on=>PursuitSettings.ConfirmSave=on);
            check(safety,162,"Most Wanted kaydı değişince otomatik yenile","Bekleyen düzenleme yoksa oyun kaydı yeniden okunur.",PursuitSettings.AutoRefresh,on=>{
                PursuitSettings.AutoRefresh=on;ApplyApplicationDisplaySettings();
            });
            close(safety);

            var diagnostics=section("Teşhis","Ham kayıt bilgileri sorun ararken gösterilebilir.");
            check(diagnostics,74,"Most Wanted garaj kartlarında Teşhis düğmesini göster",null,PursuitSettings.GarageDiagnostics,on=>{
                PursuitSettings.GarageDiagnostics=on;ApplyApplicationDisplaySettings();
            });
            check(diagnostics,108,"Most Wanted araç atölyesinde parça bloğunu göster",null,PursuitSettings.PartDiagnostics,on=>{
                PursuitSettings.PartDiagnostics=on;ApplyApplicationDisplaySettings();
            });
            close(diagnostics);

            var underground=section("Underground 2","Katalog, SMS metinleri ve yerel kayıt kaynakları.");
            var dataStatus=Caption(File.Exists(careerCatalogFile??visualCatalogFile)?"Oyun verileri hazır":"Oyun verileri seçilmedi",Muted,regular);
            Put(underground,dataStatus,22,78);
            var manageData=ActionButton("Oyun verileri",156,()=>{dialog.Close();EnterUnderground();OpenGameData();});
            Put(underground,manageData,357,68);
            var localSaves=ActionButton("Yerel kayıtlar",156,()=>{dialog.Close();OpenLocalSaves();});
            Put(underground,localSaves,521,68);
            close(underground);

            var folders=section("Klasörler",null);
            Action<int,string,string> folderRow=(y,title,path)=>{
                Put(folders,Caption(title,TextColor,bold),22,y);
                var where=Caption(path,Muted,Ink.Face(8,false));
                where.AutoSize=false;where.AutoEllipsis=true;where.SetBounds(22,y+22,510,18);
                folders.Controls.Add(where);
                var openFolder=ActionButton("Klasörü aç",120,()=>{
                    string target=Directory.Exists(path)?path:Path.GetDirectoryName(path);
                    if(string.IsNullOrEmpty(target))return;
                    Directory.CreateDirectory(target);
                    Process.Start("explorer.exe","\""+target+"\"");
                });
                openFolder.Height=30;
                Put(folders,openFolder,556,y+3);
            };
            folderRow(53,"Ayar dosyası",PursuitSettings.FilePath);
            folderRow(105,"Underground 2 veri önbelleği",catalogCache);
            close(folders);

            var about=section("Hakkında",null);
            Put(about,Caption("Pursuit Lab  ·  sürüm "+Version,TextColor,bold),22,54);
            var aboutText=Caption("Need for Speed Underground 2 ve Most Wanted kayıtlarını tek uygulamada düzenler.",Muted,regular);
            Put(about,aboutText,22,82);
            close(about);

            var credits=section("Kaynaklar","Pursuit Lab bu açık projelerden yararlandı. Hazırlayanlara teşekkürler.");
            int creditTop=78;
            foreach(var source in Credits)
            {
                string address="https://github.com/"+source[2];
                var link=new LinkLabel{Text=source[0],AutoSize=true,Font=bold,BackColor=Color.Transparent,LinkColor=TextColor,
                    ActiveLinkColor=TextColor,LinkBehavior=LinkBehavior.AlwaysUnderline,UseMnemonic=false};
                link.LinkClicked+=(s,e)=>{
                    try{Process.Start(address);}
                    catch(Exception error){DarkMessage.Show(dialog,"Bağlantı açılamadı: "+address+"\n\n"+error.Message,"Kaynaklar",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                };
                Put(credits,link,22,creditTop);
                Put(credits,Caption(source[1],Muted,Ink.Face(9,false)),22+link.PreferredWidth+6,creditTop+3);
                Put(credits,Caption(source[3],Muted,Ink.Face(9,false)),22,creditTop+22);
                creditTop+=52;
            }
            Put(credits,Caption("Need for Speed, Electronic Arts Inc.'in ticari markasıdır. Pursuit Lab, Electronic Arts ile bağlantılı değildir.",Muted,Ink.Face(8,false)),22,creditTop+2);
            close(credits);

            body.AutoScrollMargin=new Size(0,20);
            var reset=ActionButton("Varsayılanlara dön",170,()=>{
                if(DarkMessage.Show(dialog,"Bütün ayarlar ilk hâline dönsün mü?","Ayarlar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                PursuitSettings.Reset();
                StudioMotion.Enabled=PursuitSettings.Motion;
                ApplyApplicationAccent(PursuitSettings.AccentIndex);
                ApplyApplicationDisplaySettings();
                dialog.Close();
            });
            Put(dialog,reset,28,650);
            var done=ActionButton("Kapat",120,()=>dialog.Close(),true);
            done.DialogResult=DialogResult.OK;
            dialog.CancelButton=done;
            Put(dialog,done,612,650);
            var result=dialog.ShowDialog(this);
            if(result==DialogResult.Retry&&mostWanted!=null)
                OpenMostWantedSource(mostWanted.CurrentSource,true);
        }
    }

    private void ApplyApplicationAccent(int index)
    {
        if(index<0||index>=PursuitSettings.Accents.Length)return;
        if(mostWanted!=null)mostWanted.ApplyHostedAccent(index);
        else
        {
            var choice=PursuitSettings.Accents[index];
            var swap=new Dictionary<int,Color>();
            swap[Ink.Accent.ToArgb()]=choice.Fill;
            swap[Ink.AccentLit.ToArgb()]=choice.Lit;
            swap[Ink.AccentDim.ToArgb()]=choice.Dim;
            Ink.UseAccent(choice);
            RecolorApplication(this,swap);
            PursuitSettings.AccentIndex=index;
            PursuitSettings.Save();
        }
        RefreshPrimaryButtons(this);
        Invalidate(true);
    }

    private static void RecolorApplication(Control control,Dictionary<int,Color> swap)
    {
        Color color;
        if(control.BackColor!=Color.Empty&&control.BackColor.A==255&&swap.TryGetValue(control.BackColor.ToArgb(),out color))control.BackColor=color;
        if(swap.TryGetValue(control.ForeColor.ToArgb(),out color))control.ForeColor=color;
        var button=control as ButtonBase;
        if(button!=null)
        {
            if(!button.FlatAppearance.MouseOverBackColor.IsEmpty&&swap.TryGetValue(button.FlatAppearance.MouseOverBackColor.ToArgb(),out color))button.FlatAppearance.MouseOverBackColor=color;
            if(!button.FlatAppearance.MouseDownBackColor.IsEmpty&&swap.TryGetValue(button.FlatAppearance.MouseDownBackColor.ToArgb(),out color))button.FlatAppearance.MouseDownBackColor=color;
        }
        var card=control as EditorCard;
        if(card!=null&&!card.Edge.IsEmpty&&swap.TryGetValue(card.Edge.ToArgb(),out color))card.Edge=color;
        foreach(Control child in control.Controls)RecolorApplication(child,swap);
    }

    private void ApplyApplicationDisplaySettings()
    {
        if(workspaceHealth!=null)workspaceHealth.Visible=PursuitSettings.HealthChips;
        if(mostWanted!=null)mostWanted.ApplyHostedDisplaySettings();
        Invalidate(true);
    }

    private void BuildMostWantedSources()
    {
        mwSources.Dock=DockStyle.Fill;
        mwSources.BackColor=Canvas;
        mwSources.Visible=false;
        workspace.Controls.Add(mwSources);
        var card=new EditorCard{Size=new Size(654,276),BackColor=Card,Corner=10};
        mwSources.Controls.Add(card);
        var picture=new PictureBox{Size=new Size(42,42),BackColor=Color.Transparent};
        picture.Disposed+=(s,e)=>{if(picture.Image!=null)picture.Image.Dispose();};
        Put(card,picture,27,23);
        Put(card,Caption("Rockport’taki kaydını aç",TextColor,subheading),26,81);
        Put(card,Caption("Most Wanted’ı nerede oynadığını seç.",Muted,regular),27,126);
        var local=ActionButton("Windows kaydı",184,()=>OpenMostWantedSource(SaveSource.Windows),true);
        var browser=ActionButton("Tarayıcı kaydı",184,()=>OpenMostWantedSource(SaveSource.Browser));
        Put(card,local,27,184);
        Put(card,browser,223,184);
        var resume=ActionButton("Açık kayda dön",174,()=>{
            if(mostWanted!=null)ShowApplicationPage(mostWanted,"Most Wanted");
        });
        Put(card,resume,419,184);
        mwSources.VisibleChanged+=(s,e)=>{
            resume.Visible=mostWanted!=null;
            if(picture.Image==null)picture.Image=GameIcons.Sized("nav_save",42);
        };
        CenterEntryCard(mwSources,card);
    }

    private static void CenterEntryCard(Panel page,Control card)
    {
        Action layout=()=>{
            card.Left=Math.Max(24,(page.ClientSize.Width-card.Width)/2);
            card.Top=Math.Max(18,(page.ClientSize.Height-card.Height)/3);
        };
        page.SizeChanged+=(s,e)=>layout();
        layout();
    }

    private void ShowApplicationPage(Control page,string context)
    {
        if(wheelScroll!=null)wheelScroll.Cancel();
        // Library <-> game: the old screen dissolves over the new one.
        bool switching=!page.Visible||workspace.Controls.Cast<Control>().Any(view=>view!=page&&view.Visible);
        var cover=switching?DissolveCover.Snapshot(this):null;
        try
        {
            workspace.SuspendLayout();
            try
            {
                foreach(Control view in workspace.Controls)if(view!=page)view.Hide();
                page.Show();
                page.BringToFront();
            }
            finally{workspace.ResumeLayout(true);}
            sharedContext.Text=context;
            libraryButton.Visible=page!=home;
            gameDataButton.Visible=page==editor;
            layoutSharedHeader();
            if(page==home)RefreshLibraryCards();
            if(page!=mostWanted)RefreshPrimaryButtons(page);
        }
        finally{if(cover!=null)cover.Play();}
    }

    private void OpenMostWanted()
    {
        if(mostWanted==null)ShowMostWantedSources();
        else ShowApplicationPage(mostWanted,"Most Wanted");
    }

    private void ShowMostWantedSources()
    {
        BrowserArt.Wait();
        ShowApplicationPage(mwSources,"Most Wanted");
    }

    private void OpenMostWantedSource(SaveSource source,bool force=false)
    {
        if(mostWanted!=null&&mostWanted.CurrentSource==source&&!force)
        {
            ShowApplicationPage(mostWanted,"Most Wanted");
            return;
        }
        if(mostWanted!=null&&!force&&!mostWanted.AllowHostExit())return;
        DisposeMostWanted();
        BrowserArt.Wait();

        var culture=Thread.CurrentThread.CurrentCulture;
        var uiCulture=Thread.CurrentThread.CurrentUICulture;
        try
        {
            UiText.ApplyCulture();
            var session=source==SaveSource.Windows?mwWindows:mwBrowser;
            var window=new SaveWindow(source,true,session,this){Dock=DockStyle.Fill,MinimumSize=Size.Empty};
            window.ConfigureHost(ShowMostWantedSources,next=>BeginInvoke((Action)(()=>OpenMostWantedSource(next,true))),
                path=>RememberRecent(path,true));
            mostWanted=window;
            workspace.Controls.Add(window);
            ShowApplicationPage(window,"Most Wanted");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture=culture;
            Thread.CurrentThread.CurrentUICulture=uiCulture;
        }
    }

    private void DisposeMostWanted()
    {
        if(mostWanted==null)return;
        var previous=mostWanted;
        mostWanted=null;
        previous.Hide();
        workspace.Controls.Remove(previous);
        previous.DisposeHosted();
    }
}
