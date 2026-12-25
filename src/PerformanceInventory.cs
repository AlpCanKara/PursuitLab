using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private static readonly int[] PerformanceGroupEnds={5,11,14,25,28,37,44,52,55};

    private void OpenPerformance()
    {
        int slot=slots.SelectedIndex;
        if(!ReadyCar(slot))return;
        using(var modal=PanelDialog("Performans envanteri",780,555))
        {
            Put(modal,Caption("Performans envanteri",TextColor,subheading),20,16);
            Put(modal,Caption(ModelName(working.Model(slot))+"   ·   Yuva "+(slot+1),AccentText,bold),23,52);
            var stats=Caption("",Muted,regular);
            Put(modal,stats,23,80);
            var search=new TextBox{Width=340,BackColor=Field,ForeColor=TextColor,AccessibleName="Parça adı ara"};
            Put(modal,Caption("Parça adı ara",Muted,regular),23,112);
            SetSearchCue(search,search.AccessibleName);
            Put(modal,search,23,134);
            var filter=new ComboBox{AccessibleName="Parça durumu"};
            SetupChoice(filter,169);
            filter.Items.AddRange(new object[]{"Tüm parçalar","Takılı","Satın alınmış","Satın alınmamış"});
            filter.SelectedIndex=0;
            Put(modal,filter,378,132);
            var category=new ComboBox{AccessibleName="Parça kategorisi"};
            SetupChoice(category,198);
            category.Items.AddRange(new object[]{"Tüm kategoriler","Ağırlık","Şanzıman","NOS","Motor","Turbo",
                "Süspansiyon","Fren","ECU ve yakıt","Lastik"});
            category.SelectedIndex=0;
            Put(modal,category,559,132);
            Put(modal,Caption("PARÇA",Muted,bold),33,175);
            Put(modal,Caption("TAKILI",Muted,bold),519,175);
            Put(modal,Caption("SATIN ALINMIŞ",Muted,bold),620,175);
            var list=new ListBox{Size=new Size(734,252),BackColor=Field,ForeColor=TextColor,
                IntegralHeight=false,BorderStyle=BorderStyle.None,ItemHeight=28,DrawMode=DrawMode.OwnerDrawFixed,AccessibleName="Performans parçaları"};
            string[] icons={"weight","transmission","nitrous","engine","turbo","suspension","brakes","ecu","tires"};
            var glyphs=ListIcons(list,19,int.MaxValue,icons);
            list.DrawItem+=(s,e)=>{
                if(e.Index<0)return;
                var part=(PerformancePart)list.Items[e.Index];
                var bounds=e.Bounds;
                using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?AccentDim:e.Index%2==0?Field:Card))
                    e.Graphics.FillRectangle(brush,bounds);
                var glyph=glyphs[icons[Array.FindIndex(PerformanceGroupEnds,end=>part.Id<=end)]];
                e.Graphics.DrawImageUnscaled(glyph,bounds.Left+9,bounds.Top+(bounds.Height-glyph.Height)/2);
                var format=TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(e.Graphics,part.Name,regular,
                    new Rectangle(bounds.Left+36,bounds.Top,444,bounds.Height),TextColor,format);
                byte state=working.Installed(slot,part.Id);
                TextRenderer.DrawText(e.Graphics,state==1?"Evet":state==0?"—":"Belirsiz",regular,
                    new Rectangle(bounds.Left+495,bounds.Top,94,bounds.Height),state==1?Good:Muted,format);
                bool owned=working.OwnsPerformancePart(slot,part.Id);
                TextRenderer.DrawText(e.Graphics,owned?"Evet":"—",regular,
                    new Rectangle(bounds.Left+596,bounds.Top,116,bounds.Height),owned?AccentText:Muted,format);
            };
            Put(modal,list,23,198);
            var empty=ListPlaceholder();
            empty.Text="Bu filtrelerle eşleşen parça yok.";
            empty.Bounds=list.Bounds;
            modal.Controls.Add(empty);
            empty.BringToFront();
            const string installHelp="Bu işlem aracın takılı parçalarını değiştirir.";
            var explanation=Caption(installHelp,Muted,regular);
            Put(modal,explanation,23,458);
            Action refresh=()=>{
                var selected=list.SelectedItem as PerformancePart;
                string query=search.Text.Trim();
                int mode=filter.SelectedIndex;
                var rows=performance.Where(part=>part.Name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0&&
                    (category.SelectedIndex==0||Array.FindIndex(PerformanceGroupEnds,end=>part.Id<=end)==category.SelectedIndex-1)&&
                    (mode==0||(mode==1?working.Installed(slot,part.Id)==1:
                        working.OwnsPerformancePart(slot,part.Id)==(mode==2)))).ToArray();
                list.BeginUpdate();
                list.Items.Clear();
                list.Items.AddRange(rows.Cast<object>().ToArray());
                list.SelectedIndex=rows.Length==0?-1:Math.Max(0,Array.IndexOf(rows,selected));
                list.EndUpdate();
                empty.Visible=rows.Length==0;
                stats.Text=performance.Count(part=>working.Installed(slot,part.Id)==1)+" takılı   ·   "+
                    performance.Count(part=>working.OwnsPerformancePart(slot,part.Id))+" satın alınmış   ·   "+
                    working.PerformanceSpending(slot).ToString("N0")+" $ kayıtlı parça harcaması";
            };
            var toggle=ActionButton("Parçayı tak",170,()=>{
                var part=list.SelectedItem as PerformancePart;
                if(part==null)return;
                working.SetInstalled(slot,part.Id,working.Installed(slot,part.Id)==0,part.Conflicts);
                refresh();
                RefreshState();
            },true);
            Put(modal,toggle,23,492);
            var close=ActionButton("Kapat",106,()=>modal.Close());
            close.DialogResult=DialogResult.Cancel;
            modal.CancelButton=close;
            Put(modal,close,651,492);
            list.SelectedIndexChanged+=(s,e)=>{
                var part=list.SelectedItem as PerformancePart;
                byte state=part==null?(byte)255:working.Installed(slot,part.Id);
                bool unknownConflict=state==0&&part.Conflicts.Any(id=>working.Installed(slot,id)>1);
                toggle.Enabled=state<=1&&!unknownConflict;
                toggle.Text=state==1?"Parçayı çıkar":"Parçayı tak";
                toggle.AccessibleName=toggle.Text;
                bool conflict=state==0&&part.Conflicts.Any(id=>working.Installed(slot,id)==1);
                explanation.Text=part==null?"İşlem yapmak için bir parça seç.":
                    state>1||unknownConflict?"Parça durumu bu kayıtta doğrulanamadı.":
                    conflict?"Bu parça takıldığında çakışan takılı parçalar çıkarılır.":installHelp;
            };
            search.TextChanged+=(s,e)=>refresh();
            filter.SelectedIndexChanged+=(s,e)=>refresh();
            category.SelectedIndexChanged+=(s,e)=>refresh();
            refresh();
            modal.ActiveControl=search;
            modal.ShowDialog(this);
        }
    }

    private Button maxPerformance;

    // "Tam performans": installs every part that has no rival, the highest level of each
    // group of parts that replace one another (turbo stage 3, direct-port nitrous,
    // extreme tires …) and the nine special performance parts. Only the existing,
    // checked setters write; a part whose state this save cannot confirm is skipped.
    // Nothing is written to disk until "Yedekle ve kaydet"; "Geri al" undoes it.
    private void MaxPerformance(int slot)
    {
        if(!ReadyCar(slot))return;
        int added=0,skipped=0;
        foreach(var part in performance)
        {
            bool best=part.Conflicts.All(id=>{
                var rival=performance.FirstOrDefault(other=>other.Id==id);
                return rival==null||rival.Level<part.Level;
            });
            if(!best)continue;
            byte state=working.Installed(slot,part.Id);
            if(state==1)continue;
            if(state>1||part.Conflicts.Any(id=>working.Installed(slot,id)>1)){skipped++;continue;}
            working.SetInstalled(slot,part.Id,true,part.Conflicts);
            added++;
        }
        for(int i=0;i<UndergroundSave.UniqueNames.Length;i++)
        {
            uint state=working.Unique(slot,i);
            if(state==1)continue;
            if(state>1){skipped++;continue;}
            working.SetUnique(slot,i,true);
            added++;
        }
        RefreshSlot();
        RefreshState();
        status.Text=added==0&&skipped==0?"Bu araçta zaten tam performans takılı.":
            "Tam performans hazırlandı  ·  "+added+" parça"+(skipped>0?"  ·  "+skipped+" parça doğrulanamadığı için atlandı":"");
    }
}