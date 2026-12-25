using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

internal sealed partial class CareerCatalog
{
    internal sealed class AccessRow
    {
        internal string Name,Detail;
        internal bool Available;
    }

    private sealed class PartGate
    {
        internal int Item,Level,Type;
        internal uint Requirement;
    }

    private readonly List<PartGate> partGates=new List<PartGate>();
    private readonly Dictionary<uint,uint[]> dealerGates=new Dictionary<uint,uint[]>();
    private readonly List<uint> dealerModels=new List<uint>();

    private static string ReadFixedName(byte[] data,int start,int length)
    {
        int stop=Array.IndexOf(data,(byte)0,start,length);
        string name=Encoding.GetEncoding(1252).GetString(data,start,stop<0?length:stop-start);
        return name.EndsWith(".BIN",StringComparison.OrdinalIgnoreCase)?name.Substring(0,name.Length-4):name;
    }

    private void ReadAccessTables(byte[] data,Dictionary<uint,ArraySegment<byte>> chunks)
    {
        var cars=FindCarTable(data);
        if(cars.Count<0x890)throw Invalid("Oyun dosyasındaki araç listesi eksik.");
        int car=cars.Offset;
        while(car<cars.Offset+16&&data[car]==0x11)car++;
        for(;car<=cars.Offset+cars.Count-0x890;car+=0x890)dealerModels.Add(U32(data,car+0xd0));
        var dealers=Table(chunks,0x34a1f,12);
        for(int at=dealers.Offset;at<dealers.Offset+dealers.Count;at+=12)
            dealerGates[U32(data,at)]=new[]{U32(data,at+4),U32(data,at+8)};
        var parts=Table(chunks,0x34a1c,0x28);
        for(int i=0;i<parts.Count/0x28;i++)
        {
            int at=parts.Offset+i*0x28;
            if(U32(data,at)!=i+1)throw Invalid("Kariyer parça sırası doğrulanamadı.");
            for(int level=1;level<=3;level++)
            {
                int offset=at+4+(level-1)*12;
                int type=data[offset+4];
                if(type>6)throw Invalid("Kariyer parça koşulu doğrulanamadı.");
                partGates.Add(new PartGate{Item=i+1,Level=level,Type=type,Requirement=U32(data,offset+8)});
            }
        }
    }

    private string RaceGate(byte[] save,int stage,uint required,int kind)
    {
        if(stage<0||stage>=6)return "Bilinmeyen aşama koşulu";
        int actual=ResultSlots(stage,kind).Count(at=>U32(save,at)!=0);
        string type=kind==1?"URL":kind==2?"sponsor":"yarış";
        return actual>=required?null:"Aşama "+stage+" · "+actual+" / "+required+" "+type+" sonucu";
    }

    private string GoalGate(byte[] save,Dictionary<uint,int> events,uint hash)
    {
        if(hash==0||IsComplete(save,events,hash))return null;
        var goal=goals.FirstOrDefault(item=>item.Hash==hash);
        return goal==null?"Etkinlik "+hash.ToString("X8")+" gerekli":goal.Name.Replace('_',' ')+" tamamlanmalı";
    }

    private string ShopGate(byte[] save,Dictionary<uint,int> events,Shop shop,bool discovery)
    {
        if(U32(save,0xa175)<shop.Stage)return "Aşama "+shop.Stage+" gerekli";
        if(shop.Gate==1)
        {
            string goal=GoalGate(save,events,shop.Requirement);
            if(goal!=null)return goal;
        }
        if(shop.Gate>=2)
        {
            string results=RaceGate(save,shop.Stage,shop.Requirement,shop.Gate==2?2:shop.Gate==3?3:1);
            if(results!=null)return results;
        }
        int record;
        return discovery&&shop.NeedsDiscovery&&(!events.TryGetValue(shop.Hash,out record)||save[record+4]!=1)
            ?"Haritada keşfedilmeyi bekliyor":null;
    }

    private static AccessRow Row(string name,string reason)
    {
        return new AccessRow{Name=name,Detail=reason??"Koşullar karşılandı",Available=reason==null};
    }

    internal AccessRow[] ShopAccess(byte[] save)
    {
        var events=Saved(save);
        return shops.Select(shop=>Row(shop.Name,ShopGate(save,events,shop,true))).ToArray();
    }

    internal int EnableDealerCatalogue(byte[] save)
    {
        int count=DealerCount(save);
        var offsets=new List<int>();
        var models=new HashSet<uint>();
        for(int i=0;i<count;i++)
        {
            int at=0x24+i*0x18;
            uint index=U32(save,at+0x14);
            if(index>=dealerModels.Count||!models.Add(index)||U32(save,at+4)==0||U32(save,at+0x10)!=1)
                throw Invalid("Bayi stok kaydı doğrulanamadı.");
            if(U32(save,at+0x0c)==0)offsets.Add(at+0x0c);
        }
        foreach(int offset in offsets)Put(save,offset,1);
        return offsets.Count;
    }

    internal static int DealerCount(byte[] save)
    {
        if(!UndergroundSave.Recognizes(save)||U32(save,0x4a4)>48)
            throw Invalid("Bayi araç listesi doğrulanamadı.");
        return (int)U32(save,0x4a4);
    }

    internal AccessRow[] DealerAccess(byte[] save,Func<uint,string> modelName)
    {
        var events=Saved(save);
        int count=DealerCount(save);
        var rows=new List<AccessRow>();
        for(int i=0;i<count;i++)
        {
            uint index=U32(save,0x24+i*0x18+0x14);
            if(index>=dealerModels.Count)throw Invalid("Bayii aracı oyun kataloğunda bulunamadı.");
            uint model=dealerModels[(int)index];
            uint[] gates;
            string reason=null;
            if(dealerGates.TryGetValue(model,out gates))
            {
                string first=GoalGate(save,events,gates[0]),second=GoalGate(save,events,gates[1]);
                if(first==second)reason=first;
                else reason="Bölgeye göre · "+(first??"Koşul tamam")+" / "+(second??"Koşul tamam");
            }
            if(U32(save,0x24+i*0x18+0x0c)==0)reason="Stok listesinde devre dışı"+(reason==null?"":" · "+reason);
            rows.Add(Row(modelName(model),reason));
        }
        return rows.ToArray();
    }

    internal AccessRow[] PartAccess(byte[] save)
    {
        var events=Saved(save);
        return partGates.Select(part=>{
            string reason=null;
            if(part.Type==1)
            {
                var shop=shops.FirstOrDefault(item=>item.Hash==part.Requirement);
                reason=shop==null?"Özel dükkân koşulu":ShopGate(save,events,shop,true);
            }
            else if(part.Type>=2&&part.Type<=4)
                reason=RaceGate(save,(int)(part.Requirement>>16),part.Requirement&0xffff,part.Type==2?3:part.Type==3?2:1);
            return Row("Parça grubu "+part.Item+" · Seviye "+part.Level,reason);
        }).ToArray();
    }

    internal static AccessRow[] StageResults(byte[] save)
    {
        return Enumerable.Range(0,6).Select(stage=>{
            int race=ResultSlots(stage,3).Count(at=>U32(save,at)!=0);
            int url=ResultSlots(stage,1).Count(at=>U32(save,at)!=0);
            int sponsor=ResultSlots(stage,2).Count(at=>U32(save,at)!=0);
            return new AccessRow{Name=stage==0?"Giriş":"Aşama "+stage,
                Detail=race+" yarış  ·  "+url+" URL  ·  "+sponsor+" sponsor",
                Available=save[StageAt+stage*StageStride+0xfc]!=0};
        }).ToArray();
    }
}

internal sealed partial class Launcher
{
    private void OpenCareerAccess()
    {
        if(working==null)return;
        using(var dialog=PanelDialog("Kariyer koşulları",816,532))
        {
            Put(dialog,Caption("Kariyer koşulları",TextColor,subheading),20,15);
            Put(dialog,Caption("Aşama sonuçlarını ve Bayview’deki kilit koşullarını incele.",Muted,regular),23,53);
            var category=new ComboBox{AccessibleName="Kariyer koşulu türü"};
            SetupChoice(category,225);
            category.Items.AddRange(new object[]{"Aşama sonuçları","Dükkânlar","Bayii araçları","Parça koşulları"});
            Put(dialog,category,23,88);
            var hint=Caption("",Muted,regular);
            Put(dialog,hint,263,92);
            var list=new ListBox{Size=new Size(766,321),BackColor=Field,ForeColor=TextColor,
                IntegralHeight=false,ItemHeight=28,DrawMode=DrawMode.OwnerDrawFixed,AccessibleName="Kariyer koşulları"};
            list.DrawItem+=(s,e)=>{
                if(e.Index<0)return;
                var row=(CareerCatalog.AccessRow)list.Items[e.Index];
                using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?AccentDim:e.Index%2==0?Field:Card))
                    e.Graphics.FillRectangle(brush,e.Bounds);
                var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
                var bounds=e.Bounds;
                TextRenderer.DrawText(e.Graphics,row.Name,bold,new Rectangle(9,bounds.Top,300,bounds.Height),TextColor,flags);
                TextRenderer.DrawText(e.Graphics,row.Detail,regular,new Rectangle(321,bounds.Top,bounds.Width-330,bounds.Height),
                    row.Available?Good:Muted,flags);
            };
            Put(dialog,list,23,126);
            category.SelectedIndexChanged+=(s,e)=>Run(()=>{
                list.Items.Clear();
                int index=category.SelectedIndex;
                if(index<0)return;
                if(index>0&&careerCatalog==null){hint.Text="Kariyer sekmesinden GLOBALB.BUN dosyasını aç.";return;}
                var rows=index==0?CareerCatalog.StageResults(working.Career):index==1?careerCatalog.ShopAccess(working.Career):
                    index==2?careerCatalog.DealerAccess(working.Career,ModelName):careerCatalog.PartAccess(working.Career);
                list.Items.AddRange(rows.Cast<object>().ToArray());
                hint.Text=rows.Length+" kayıt";
            });
            category.SelectedIndex=0;
            var close=ActionButton("Kapat",115,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,674,470);
            dialog.ShowDialog(this);
        }
    }
}
