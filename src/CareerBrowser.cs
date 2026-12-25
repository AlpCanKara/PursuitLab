using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private CareerCatalog careerCatalog;
    private string careerCatalogFile;
    private readonly ComboBox eventStage=new ComboBox(),eventKind=new ComboBox();
    private readonly ListBox careerGoals=new ListBox();
    private readonly TextBox eventSearch=new TextBox();
    private readonly Label careerStats=new Label(),careerHint=new Label(),careerFilterLabel=new Label();
    private Label noCareerRows;
    private Button completeGoal,discoverShops,completeCareer,loadCareerCatalog,accessReport;
    private bool syncingCareer;

    private sealed class CareerRow
    {
        internal CareerCatalog.Goal Goal;
        internal bool Done;
        public override string ToString(){return Goal.Name;}
    }

    private void BuildCareerBoard(Panel page,Panel stageCard)
    {
        // Place the stage switch above the event board so both work at the narrow width.
        stageCard.SetBounds(24,13,846,81);
        careerCurrent.AutoSize=false;
        careerCurrent.AutoEllipsis=true;
        careerCurrent.TextAlign=ContentAlignment.MiddleLeft;
        careerCurrent.SetBounds(16,6,330,32);
        FieldFrame.SetOuter(stagePicker,new Rectangle(360,8,250,32));
        stageCareer.Location=new Point(624,6);
        foreach(var label in stageCard.Controls.OfType<Label>())
            if(label!=careerCurrent) label.Location=new Point(17,46);

        var board=new EditorCard { BackColor=Card, Corner=10, Size=new Size(846,342) };
        Put(page,board,24,107);
        Put(board,Caption("Yarışlar ve fotoğraf hedefleri",TextColor,subheading),18,12);
        careerStats.AutoSize=true;
        careerStats.ForeColor=AccentText;
        Put(board,careerStats,20,50);
        loadCareerCatalog=ActionButton("Oyun kataloğu aç…",176,ChooseCareerCatalog);
        Put(board,loadCareerCatalog,647,12);

        SetupChoice(eventStage,167);
        eventStage.AccessibleName="Yarışların aşaması";
        eventStage.Items.Add("Tüm aşamalar");
        eventStage.Items.AddRange(stageNames.Take(6).Cast<object>().ToArray());
        eventStage.SelectedIndex=0;
        Put(board,eventStage,20,82);
        SetupChoice(eventKind,165);
        eventKind.AccessibleName="Etkinlik türü";
        eventKind.Items.AddRange(new object[]{"Tüm türler","Yarışlar","URL","Sponsor","Fotoğraf"});
        eventKind.SelectedIndex=0;
        Put(board,eventKind,199,82);
        careerFilterLabel.AutoSize=true;
        careerFilterLabel.ForeColor=Muted;
        eventSearch.Width=223;
        eventSearch.BackColor=Field;
        eventSearch.ForeColor=TextColor;
        eventSearch.AccessibleName="Etkinlik ara";
        SetSearchCue(eventSearch,eventSearch.AccessibleName);
        Put(board,eventSearch,381,84);
        Put(board,careerFilterLabel,621,87);

        careerGoals.Size=new Size(803,149);
        careerGoals.BackColor=Field;
        careerGoals.ForeColor=TextColor;
        careerGoals.IntegralHeight=false;
        careerGoals.BorderStyle=BorderStyle.None;
        careerGoals.DrawMode=DrawMode.OwnerDrawFixed;
        careerGoals.ItemHeight=28;
        careerGoals.AccessibleName="Kariyer etkinlikleri";
        var glyphs=ListIcons(careerGoals,30,20,"circuit","sprint","drag","drift","streetx","url","sponsor","speedtrap");
        careerGoals.DrawItem+=(s,e)=>{
            if(e.Index<0)return;
            var row=(CareerRow)careerGoals.Items[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using(var fill=new SolidBrush(selected?AccentDim:e.Index%2==0?Field:Card))e.Graphics.FillRectangle(fill,e.Bounds);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
            var bounds=e.Bounds;
            var glyph=glyphs[GoalIcon(row.Goal)];
            e.Graphics.DrawImageUnscaled(glyph,bounds.Left+10,bounds.Top+(bounds.Height-glyph.Height)/2);
            TextRenderer.DrawText(e.Graphics,GoalName(row.Goal),bold,new Rectangle(bounds.Left+45,bounds.Top,340,bounds.Height),TextColor,flags);
            TextRenderer.DrawText(e.Graphics,StageName((uint)row.Goal.Stage)+" · "+KindName(row.Goal.Kind),regular,
                new Rectangle(bounds.Left+394,bounds.Top,215,bounds.Height),Muted,flags);
            TextRenderer.DrawText(e.Graphics,row.Done?"✓ Tamamlandı":"Bekliyor",regular,
                new Rectangle(bounds.Right-145,bounds.Top,134,bounds.Height),row.Done?Good:Muted,flags|TextFormatFlags.Right);
            if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
        };
        Put(board,careerGoals,20,168);
        noCareerRows=ListPlaceholder();
        Put(board,noCareerRows,20,168);
        noCareerRows.BringToFront();
        completeGoal=ActionButton("Etkinliği tamamla",177,()=>{
            var row=careerGoals.SelectedItem as CareerRow;
            if(row==null)return;
            working.ApplyCareerData(careerCatalog.Complete(working.Career,row.Goal.Hash));
            RefreshAfterCareerEdit();
        },true);
        GiveIcon(completeGoal,"sprint",20);
        discoverShops=ActionButton("Dükkân işaretleri…",193,()=>{
            var menu=new ContextMenuStrip();
            menu.Items.Add("Koşulları karşılayan dükkânlar",null,(s,e)=>Run(()=>StageShopDiscovery(false)));
            menu.Items.Add("Tüm gizli dükkânların işaretleri…",null,(s,e)=>Run(()=>StageShopDiscovery(true)));
            menu.Items.Add("Bayi stok listesini etkinleştir…",null,(s,e)=>Run(StageDealerCatalogue));
            menu.Show(discoverShops,new Point(0,discoverShops.Height));
            menu.Closed+=(s,e)=>BeginInvoke((Action)(()=>menu.Dispose()));
        });
        completeCareer=ActionButton("Kariyeri %100 tamamla…",212,()=>{
            if(DarkMessage.Show(this,"Tüm kariyer yarışları ve fotoğraf hedefleri tamamlandı olarak hazırlanacak. Devam edilsin mi?",
                "Kariyeri tamamla",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            working.ApplyCareerData(careerCatalog.Complete(working.Career,null));
            RefreshState();
        });
        Put(board,completeGoal,20,120);
        GiveIcon(discoverShops,"shop",20);
        Put(board,discoverShops,210,120);
        Put(board,completeCareer,416,120);
        accessReport=ActionButton("Kilit koşulları…",174,OpenCareerAccess);
        Put(board,accessReport,640,120);
        careerHint.AutoSize=true;
        careerHint.ForeColor=Muted;
        Put(page,careerHint,26,541);
        Action layout=()=>{
            board.Width=stageCard.Width=Math.Max(846,page.ClientSize.Width-48);
            board.Height=Math.Max(331,Math.Min(475,page.ClientSize.Height-board.Top-32));
            careerGoals.Width=board.Width-42;
            careerGoals.Height=((board.Height-careerGoals.Top-15)/careerGoals.ItemHeight)*careerGoals.ItemHeight;
            noCareerRows.Bounds=careerGoals.Bounds;
            loadCareerCatalog.Left=board.Width-loadCareerCatalog.Width-23;
            careerHint.Top=board.Bottom+7;
        };
        page.SizeChanged+=(s,e)=>layout();
        layout();
        eventStage.SelectedIndexChanged+=(s,e)=>{if(!syncingCareer)RefreshCareerBoard(false);};
        eventKind.SelectedIndexChanged+=(s,e)=>{if(!syncingCareer)RefreshCareerBoard(false);};
        eventSearch.TextChanged+=(s,e)=>{if(!syncingCareer)RefreshCareerBoard(false);};
        careerGoals.SelectedIndexChanged+=(s,e)=>{if(!syncingCareer)SyncGoalButton();};
    }

    private static string GoalIcon(CareerCatalog.Goal goal)
    {
        if(goal.Kind==4)return "speedtrap";
        if(goal.Kind==2)return "sponsor";
        if(goal.Kind==1)return "url";
        foreach(string key in new[]{"circuit","sprint","drag","drift","streetx"})
            if(goal.Name.IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0)return key;
        return "circuit";
    }

    private static string GoalName(CareerCatalog.Goal goal)
    {
        if(goal.Kind==4)return goal.Name;
        string name=goal.Name;
        if(name.StartsWith("DDAY_EVENT_",StringComparison.OrdinalIgnoreCase))
            return "Giriş etkinliği "+name.Substring(11);
        string[] keys={"CIRCUIT","SPRINT","DRAG","DRIFT","STREETX","URL","SPONSOR"};
        string[] labels={"Tur yarışı","Sprint","Drag","Drift","Street X","URL","Sponsor"};
        for(int i=0;i<keys.Length;i++)
            if(name.IndexOf(keys[i],StringComparison.OrdinalIgnoreCase)>=0)
            {
                string last=name.Split('_').Last();
                int number;
                return labels[i]+(int.TryParse(last,out number)?" "+(number+1):" · "+last);
            }
        return name.Replace('_',' ');
    }

    private static string KindName(int kind)
    {
        switch(kind)
        {
            case 0:return "Giriş";
            case 1:return "URL";
            case 2:return "Sponsor";
            case 4:return "Fotoğraf";
            default:return "Yarış";
        }
    }

    private void ChooseCareerCatalog()
    {
        using(var picker=new OpenFileDialog{Title="Underground 2 kariyer kataloğu",Filter="Oyun kataloğu|GLOBALB.BUN|BUN dosyaları|*.bun",CheckFileExists=true})
        {
            if(!string.IsNullOrEmpty(careerCatalogFile))picker.InitialDirectory=Path.GetDirectoryName(careerCatalogFile);
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            byte[] bytes=ReadBun(picker.FileName);
            careerCatalog=new CareerCatalog(bytes);
            careerCatalogFile=picker.FileName;
            try
            {
                visualCatalog=new VisualCatalog(bytes,Resource("visual-slots.tsv"));
                visualCatalogFile=picker.FileName;
            }
            catch(InvalidDataException){}
            careerCatalogFile=RememberAsset(picker.FileName,"GLOBALB.BUN");
            if(visualCatalogFile==picker.FileName)visualCatalogFile=careerCatalogFile;
            RefreshSections();
        }
    }

    private void SyncGoalButton()
    {
        var row=careerGoals.SelectedItem as CareerRow;
        completeGoal.Enabled=Editable&&row!=null&&!row.Done&&row.Goal.Stage<=working.Stage;
    }

    private void StageDealerCatalogue()
    {
        if(!Editable||careerCatalog==null)return;
        var next=(byte[])working.Career.Clone();
        int count=careerCatalog.EnableDealerCatalogue(next);
        if(count==0){status.Text="Bayi stok listesindeki tüm mevcut araçlar etkin.";return;}
        if(DarkMessage.Show(this,count+" stok kaydı etkinleştirilecek. Satın alma koşulları geçerli kalır.",
            "Bayi stok listesi",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
        working.ApplyCareerData(next);
        RefreshAfterCareerEdit();
    }

    private void StageShopDiscovery(bool all)
    {
        if(!Editable||careerCatalog==null)return;
        if(all&&DarkMessage.Show(this,"Tüm gizli dükkânlar keşfedilmiş olarak işaretlenecek. Yarış ve satın alma koşulları geçerli kalır.",
            "Gizli dükkânlar",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
        working.ApplyCareerData(careerCatalog.Discover(working.Career,all));
        RefreshAfterCareerEdit();
    }

    private void RefreshAfterCareerEdit()
    {
        RefreshDraftState();
        RefreshOverviewProgress();
        stagePicker.SelectedIndex=working.Stage<stageNames.Length?(int)working.Stage:-1;
        RefreshCareer();
        RefreshCareerBoard();
    }

    private void RefreshCareerBoard(bool preserveScroll=true)
    {
        if(completeGoal==null)return;
        var former=preserveScroll?careerGoals.SelectedItem as CareerRow:null;
        int top=preserveScroll?careerGoals.TopIndex:0;
        syncingCareer=true;
        careerGoals.BeginUpdate();
        try
        {
            careerGoals.Items.Clear();
            bool loaded=working!=null&&careerCatalog!=null;
            eventStage.Enabled=eventKind.Enabled=eventSearch.Enabled=loaded;
            completeCareer.Enabled=discoverShops.Enabled=false;
            accessReport.Enabled=working!=null;
            careerStats.Text=careerCatalog==null?"Oyun kataloğunu aç":working==null?"Kariyer kaydını aç":"";
            careerFilterLabel.Text="";
            careerHint.Text=careerCatalog==null?"Kariyer etkinliklerini görmek için oyunun GLOBALB.BUN dosyasını seç.":"";
            if(loaded)
            {
                try
                {
                    var saved=CareerCatalog.Saved(working.Career);
                    var rows=careerCatalog.Goals.Select(goal=>new CareerRow {Goal=goal,
                        Done=CareerCatalog.IsComplete(working.Career,saved,goal.Hash)}).ToArray();
                    int stageFilter=eventStage.SelectedIndex-1, kind=eventKind.SelectedIndex;
                    var visible=rows.Where(row=>(stageFilter<0||row.Goal.Stage==stageFilter)&&
                        (kind<=0||kind==1&&(row.Goal.Kind==0||row.Goal.Kind==3)||kind>=2&&row.Goal.Kind==(kind==4?4:kind-1)))
                        .Where(row=>GoalName(row.Goal).IndexOf(eventSearch.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0 ||
                            row.Goal.Name.IndexOf(eventSearch.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)
                        .OrderBy(row=>row.Goal.Stage).ThenBy(row=>row.Goal.Name).ToArray();
                    careerGoals.Items.AddRange(visible.Cast<object>().ToArray());
                    if(former!=null)careerGoals.SelectedItem=visible.FirstOrDefault(row=>row.Goal.Hash==former.Goal.Hash);
                    if(careerGoals.SelectedIndex<0&&visible.Length>0)careerGoals.SelectedIndex=Math.Min(top,visible.Length-1);
                    if(visible.Length>0)careerGoals.TopIndex=Math.Min(top,visible.Length-1);
                    int races=rows.Count(row=>row.Goal.Kind!=4&&row.Done), photos=rows.Count(row=>row.Goal.Kind==4&&row.Done);
                    int eligible=careerCatalog.EligibleShops(working.Career);
                    careerStats.Text=races+" / "+rows.Count(row=>row.Goal.Kind!=4)+" etkinlik   ·   "+
                        photos+" / "+rows.Count(row=>row.Goal.Kind==4)+" fotoğraf   ·   "+eligible+" uygun dükkân";
                    careerFilterLabel.Text=visible.Length+" sonuç";
                    discoverShops.Enabled=Editable;
                    completeCareer.Enabled=Editable&&(working.Stage<6||rows.Any(row=>!row.Done)||eligible>0);
                    careerHint.Text="Tek etkinliği tamamlamak için aşamasına ulaşılmış olmalı.";
                }
                catch(InvalidDataException error){careerHint.Text=error.Message;}
            }
        }
        finally
        {
            syncingCareer=false;
            careerGoals.EndUpdate();
            noCareerRows.Text=careerCatalog==null?"Etkinlikleri görmek için oyun kataloğunu aç.":
                working==null?"Kariyer kaydını aç.":"Bu filtrelerle eşleşen etkinlik yok.";
            noCareerRows.Visible=careerGoals.Items.Count==0;
            SyncGoalButton();
        }
    }

    private void AddCareerReview(UndergroundSave before,UndergroundSave after,List<string> lines)
    {
        try
        {
            int count=Math.Min(CareerCatalog.DealerCount(before.Career),CareerCatalog.DealerCount(after.Career));
            int changed=Enumerable.Range(0,count).Count(i=>BitConverter.ToUInt32(before.Career,0x30+i*24)!=
                BitConverter.ToUInt32(after.Career,0x30+i*24));
            if(changed>0)lines.Add(changed+" bayi stok kaydının etkinlik durumu değişti");
        }
        catch(InvalidDataException){}
        if(careerCatalog==null)return;
        try
        {
            var a=CareerCatalog.Saved(before.Career);
            var b=CareerCatalog.Saved(after.Career);
            var changed=careerCatalog.Goals.Where(goal=>!CareerCatalog.IsComplete(before.Career,a,goal.Hash)&&
                CareerCatalog.IsComplete(after.Career,b,goal.Hash)).ToArray();
            if(changed.Length==1)lines.Add("Tamamlanan etkinlik  "+GoalName(changed[0]));
            else if(changed.Length>1)lines.Add(changed.Count(goal=>goal.Kind!=4)+" etkinlik ve "+
                changed.Count(goal=>goal.Kind==4)+" fotoğraf hedefi tamamlandı");
            var reverted=careerCatalog.Goals.Where(goal=>CareerCatalog.IsComplete(before.Career,a,goal.Hash)&&
                !CareerCatalog.IsComplete(after.Career,b,goal.Hash)).ToArray();
            if(reverted.Length>0)lines.Add(reverted.Count(goal=>goal.Kind!=4)+" etkinlik ve "+
                reverted.Count(goal=>goal.Kind==4)+" fotoğraf hedefi tamamlanmamış duruma döner");
            int hidden=careerCatalog.NewlyDiscovered(after.Career,before.Career);
            if(hidden>0)lines.Add(hidden+" dükkân keşfedilmemiş duruma döner");
            int discovered=careerCatalog.NewlyDiscovered(before.Career,after.Career);
            if(discovered>0)lines.Add(discovered+" dükkân keşfedildi");
        }
        catch(InvalidDataException){}
    }
}
