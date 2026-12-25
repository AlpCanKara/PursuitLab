using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private async System.Threading.Tasks.Task<bool> ShowDynoSimulation(Form dialog,Label report,ListView rows,Label detail,Button apply,int slot,int setup,bool optimize,bool gearing)
    {
        try
        {
            string catalog=careerCatalogFile??visualCatalogFile;
            if(!File.Exists(catalog))throw new InvalidDataException("Önce Oyun verileri bölümünden kataloğu içe aktar.");
            var serializer=new JavaScriptSerializer{MaxJsonLength=100*1024*1024};
            string input=serializer.Serialize(new{
                catalog=Convert.ToBase64String(ReadBun(catalog)),model=working.Model(slot),
                installed=working.DynoInstalled(slot),uniques=Enumerable.Range(0,9).Select(i=>working.Unique(slot,i)).ToArray(),
                setup=DynoValues(working,slot,setup),@event=setup,optimize,gearing});
            string engine;
            using(var reader=new StreamReader(Resource("dyno-engine.js")))engine=reader.ReadToEnd();
            string raw=await System.Threading.Tasks.Task.Run(()=>DynoRuntime.Evaluate(engine,input));
            if(dialog.IsDisposed)return false;
            var result=serializer.Deserialize<Dictionary<string,object>>(raw);
            if(result==null)throw new InvalidDataException("Dyno hesaplaması sonuç döndürmedi.");
            if(result.ContainsKey("error"))throw new InvalidDataException((string)result["error"]);
            var after=(Dictionary<string,object>)result["after"];
            Func<string,string,string> metric=(key,unit)=>after[key]==null?"—":Convert.ToDouble(after[key]).ToString("N2")+" "+unit;
            var points=((System.Collections.IEnumerable)result["curve"]).Cast<Dictionary<string,object>>().ToArray();
            report.Text="Güç  "+metric("peakPower","kW")+"   ·   Tork  "+metric("peakTorque","Nm")+
                "\n0–60 mph  "+metric("t60","sn")+"   ·   ¼ mil  "+metric("quarterMile","sn")+
                "   ·   Son hız  "+(after["topSpeed"]==null?"—":(Convert.ToDouble(after["topSpeed"])*1.609344).ToString("N1")+" km/sa");
            rows.BeginUpdate();
            try
            {
                rows.Items.Clear();
                foreach(var point in points)
                    rows.Items.Add(new ListViewItem(new[]{
                        Convert.ToDouble(point["rpm"]).ToString("N0"),
                        Convert.ToDouble(point["power"]).ToString("N1"),
                        Convert.ToDouble(point["torque"]).ToString("N1")}));
            }
            finally{rows.EndUpdate();}
            var gears=((System.Collections.IEnumerable)result["gears"]).Cast<Dictionary<string,object>>().ToArray();
            detail.Text=gears.Length==0?"": "Vites hızları (km/sa)  ·  "+string.Join("   ",gears.Select((g,i)=>
                (i+1)+": "+Convert.ToDouble(g["speed"]).ToString("N0")));
            if(optimize)
            {
                var before=(Dictionary<string,object>)result["before"];
                detail.Text+=(detail.Text.Length==0?"":Environment.NewLine)+"Önceki güç: "+Convert.ToDouble(before["peakPower"]).ToString("N2")+" kW"+
                    "   ·   Önceki tork: "+Convert.ToDouble(before["peakTorque"]).ToString("N2")+" Nm";
                var values=((System.Collections.IEnumerable)result["setup"]).Cast<object>().Select(Convert.ToByte).ToArray();
                if(values.Length!=41||values.Any(x=>x>200))throw new InvalidDataException("Dyno önerisi doğrulanamadı.");
                apply.Tag=values;
                apply.Enabled=!values.Select(x=>(int)x).SequenceEqual(DynoValues(working,slot,setup));
            }
            return true;
        }
        catch(Exception error){if(!dialog.IsDisposed)report.Text=error.Message;return false;}
    }

    private void OpenDynoSimulation()
    {
        int slot=dynoTarget.SelectedIndex,setup=dynoSetup.SelectedIndex;
        if(!ReadyCar(slot)||setup<0)return;
        using(var dialog=PanelDialog("Dyno simülasyonu",730,595))
        {
            Put(dialog,Caption("Dyno simülasyonu",TextColor,subheading),24,17);
            Put(dialog,Caption(ModelName(working.Model(slot))+" · "+UndergroundSave.DynoSetups[setup],AccentText,bold),24,54);
            var report=Caption("Hesaplanıyor…",TextColor,regular);
            report.AutoSize=false;
            report.Size=new Size(679,59);
            Put(dialog,report,24,96);
            var rows=new ListView{Size=new Size(680,240),View=View.Details,FullRowSelect=true,
                BackColor=Field,ForeColor=TextColor,BorderStyle=BorderStyle.None,HeaderStyle=ColumnHeaderStyle.Nonclickable};
            rows.Columns.Add("Devir (dev/dk)",220);
            rows.Columns.Add("Güç (kW)",220);
            rows.Columns.Add("Tork (Nm)",220);
            StyleDetailsTable(rows);
            Put(dialog,rows,24,161);
            var detail=Caption("",Muted,regular);
            detail.AutoSize=false;
            detail.Size=new Size(679,55);
            Put(dialog,detail,24,407);
            var gearing=new DarkCheckBox{Text="Vites oranlarını da optimize et",AutoSize=true};
            Put(dialog,gearing,24,466);
            Button apply=null;
            apply=ActionButton("Öneriyi hazırla",150,()=>{
                var values=apply.Tag as byte[];
                if(values==null)return;
                working.SetDynoParameters(slot,setup,values.Take(23).ToArray());
                working.SetCurve(slot,setup,false,values.Skip(23).Take(9).Select(x=>(int)x).ToArray());
                working.SetCurve(slot,setup,true,values.Skip(32).Select(x=>(int)x).ToArray());
                RefreshState();
                dialog.Close();
            },true);
            apply.Enabled=false;
            var optimize=ActionButton("Otomatik optimize et",181,()=>{});
            optimize.Enabled=false;
            optimize.Click+=async(s,e)=>{
                optimize.Enabled=apply.Enabled=false;
                apply.Tag=null;
                report.Text="Yarış türüne göre ayar aranıyor…";
                rows.Items.Clear();
                detail.Text="";
                await ShowDynoSimulation(dialog,report,rows,detail,apply,slot,setup,true,gearing.Checked);
                if(!dialog.IsDisposed)optimize.Enabled=true;
            };
            Put(dialog,optimize,24,523);
            Put(dialog,apply,217,523);
            var close=ActionButton("Kapat",110,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,594,523);
            dialog.Shown+=async(s,e)=>{
                bool ready=await ShowDynoSimulation(dialog,report,rows,detail,apply,slot,setup,false,false);
                if(!dialog.IsDisposed)optimize.Enabled=ready;
            };
            dialog.ShowDialog(this);
        }
    }
}
