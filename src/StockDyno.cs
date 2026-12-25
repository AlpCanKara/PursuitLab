using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class CareerCatalog
{
    internal static ArraySegment<byte> FindCarTable(byte[] data)
    {
        return FindChunk(data,0,data.Length,0,0x34600);
    }
}

internal sealed class StockDyno
{
    internal readonly double[] Rpm,Torque,Power,GearSpeeds;
    internal readonly double ShiftRpm;

    private StockDyno(byte[] data,int physics)
    {
        double idle=Read(data,physics+0x1f0), red=Read(data,physics+0x1f8);
        ShiftRpm=Read(data,physics+0x1f4);
        double front=Read(data,physics+0x50), rear=Read(data,physics+0x80);
        double bias=Read(data,physics+0x1c0), final=Read(data,physics+0x1b8);
        if(idle<=0||red<=idle||red>25000||ShiftRpm<idle||ShiftRpm>red*1.2||
            front<=0||rear<=0||final<=0||bias<0||bias>1)
            throw new InvalidDataException("Bu modelin stok motor verileri doğrulanamadı.");
        var knots=Enumerable.Range(0,9).Select(i=>1000*Read(data,physics+0x200+4*i)).ToArray();
        if(knots.All(t=>t<=0)||knots.Any(t=>t<0||t>5000))
            throw new InvalidDataException("Bu modelin stok tork eğrisi doğrulanamadı.");
        Rpm=Enumerable.Range(0,81).Select(i=>idle+(red-idle)*i/80).ToArray();
        Torque=Enumerable.Range(0,81).Select(i=>i==80?knots[8]:
            knots[i/10]+(knots[i/10+1]-knots[i/10])*(i%10)/10).ToArray();
        Power=Torque.Select((t,i)=>t*Rpm[i]*0.00010471204).ToArray();
        double radius=bias<0.2?front:bias>0.8?rear:(1-bias)*front+bias*rear;
        GearSpeeds=Enumerable.Range(0,6).Select(i=>Read(data,physics+0x1d8+i*4))
            .TakeWhile(ratio=>ratio>0).Select(ratio=>3.6*radius*ShiftRpm*0.1047196686/(final*ratio)).ToArray();
    }

    private static double Read(byte[] bytes,int at)
    {
        float value=BitConverter.ToSingle(bytes,at);
        if(float.IsNaN(value)||float.IsInfinity(value))
            throw new InvalidDataException("Stok Dyno tablosunda geçersiz değer var.");
        return value;
    }

    internal static StockDyno Open(byte[] bytes,uint model)
    {
        var table=CareerCatalog.FindCarTable(bytes);
        if(table.Count<0x890)throw new InvalidDataException("Oyun kataloğunda Dyno araç tablosu bulunamadı.");
        int start=table.Offset;
        while(start<table.Offset+16&&bytes[start]==0x11)start++;
        for(int at=start;at<=table.Offset+table.Count-0x890;at+=0x890)
            if(BitConverter.ToUInt32(bytes,at+0xd0)==model)
                return new StockDyno(bytes,at+0x110);
        throw new InvalidDataException("Bu aracın stok Dyno verisi oyun kataloğunda bulunamadı.");
    }
}

internal sealed partial class Launcher
{
    private Button previewDyno;

    private void OpenDynoPreview()
    {
        int slot=dynoTarget.SelectedIndex;
        if(!ReadyCar(slot))return;
        string path=careerCatalogFile??visualCatalogFile;
        if(!File.Exists(path))
        {
            using(var picker=new OpenFileDialog{Title="Underground 2 oyun kataloğunu aç",
                Filter="Oyun kataloğu|GLOBALB.BUN|BUN dosyası|*.bun",CheckFileExists=true})
            {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                path=picker.FileName;
            }
        }
        var preview=StockDyno.Open(ReadBun(path),working.Model(slot));
        if(!File.Exists(careerCatalogFile)&&!File.Exists(visualCatalogFile))
        {
            visualCatalog=ReadCatalog(path);
            visualCatalogFile=RememberAsset(path,"GLOBALB.BUN");
            if(careerCatalogFile==path)careerCatalogFile=visualCatalogFile;
            RefreshSections();
        }
        using(var dialog=PanelDialog("Stok Dyno önizlemesi",755,557))
        {
            Put(dialog,Caption("Stok Dyno önizlemesi",TextColor,subheading),22,16);
            Put(dialog,Caption(ModelName(working.Model(slot)),AccentText,bold),24,54);
            Put(dialog,Caption("Oyun kataloğundaki stok motor ve şanzıman verileri.",Muted,regular),24,84);
            Put(dialog,Caption("Güç  "+preview.Power.Max().ToString("N1")+" kW",AccentText,bold),24,119);
            Put(dialog,Caption("Tork  "+preview.Torque.Max().ToString("N0")+" Nm",Good,bold),229,119);
            Put(dialog,new StockDynoPlot(preview){Size=new Size(705,257)},24,151);
            Put(dialog,Caption("Vites değiştirme devrindeki hızlar  ·  "+preview.ShiftRpm.ToString("N0")+" dev/dk",Muted,bold),24,424);
            string gears=string.Join("    ",preview.GearSpeeds.Select((speed,i)=>(i+1)+". vites "+speed.ToString("N0")));
            Put(dialog,Caption(gears.Length==0?"Vites verisi bulunamadı.":gears+"  km/sa",TextColor,regular),24,455);
            var close=ActionButton("Kapat",112,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,616,505);
            dialog.ShowDialog(this);
        }
    }

    private sealed class StockDynoPlot : Control
    {
        private readonly StockDyno data;
        internal StockDynoPlot(StockDyno preview){data=preview;DoubleBuffered=true;BackColor=Card;AccessibleName="Stok güç ve tork grafiği";}

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Card);
            var plot=new Rectangle(55,16,Width-112,Height-57);
            if(plot.Width<10||plot.Height<10)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            double maxPower=Math.Ceiling(data.Power.Max()/25)*25;
            double maxTorque=Math.Ceiling(data.Torque.Max()/50)*50;
            using(var grid=new Pen(Line))
                for(int i=0;i<=4;i++)
                {
                    int y=plot.Top+i*plot.Height/4;
                    g.DrawLine(grid,plot.Left,y,plot.Right,y);
                    TextRenderer.DrawText(g,(maxPower*(4-i)/4).ToString("0"),Font,new Point(7,y-8),AccentText);
                    TextRenderer.DrawText(g,(maxTorque*(4-i)/4).ToString("0"),Font,new Point(plot.Right+7,y-8),Good);
                }
            Draw(g,plot,data.Power,maxPower,AccentText);
            Draw(g,plot,data.Torque,maxTorque,Good);
            for(int i=0;i<=4;i++)
                TextRenderer.DrawText(g,data.Rpm[i*20].ToString("0"),Font,
                    new Rectangle(plot.Left+i*plot.Width/4-22,plot.Bottom+6,44,19),Muted,TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g,"dev/dk",Font,new Point(plot.Right-21,Height-20),Muted);
        }

        private static void Draw(Graphics g,Rectangle area,double[] values,double maximum,Color color)
        {
            using(var pen=new Pen(color,2))
                g.DrawLines(pen,values.Select((value,i)=>new PointF(area.Left+i*area.Width/80f,
                    area.Bottom-(float)(value*area.Height/maximum))).ToArray());
        }
    }
}
