using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private static readonly string[] DynoFields={
        "Ön yaylar","Ön amortisörler","Ön denge çubuğu","Ön yükseklik",
        "Arka yaylar","Arka amortisörler","Arka denge çubuğu","Arka yükseklik","Direksiyon oranı",
        "Son dişli","1. vites","2. vites","3. vites","4. vites","5. vites","6. vites",
        "NOS süresi","NOS akışı","Fren dengesi","Ön lastik tutuşu","Arka lastik tutuşu",
        "Ön yere basma","Arka yere basma"
    };

    private void OpenDynoTransfer()
    {
        int slot=dynoTarget.SelectedIndex,setup=dynoSetup.SelectedIndex;
        if(!ReadyCar(slot)||setup<0)return;
        using(var dialog=PanelDialog("Dyno ayarını kopyala",555,395))
        {
            Put(dialog,Caption("Dyno ayarını kopyala",TextColor,subheading),22,17);
            Put(dialog,Caption("Kaynak  ·  "+UndergroundSave.DynoSetups[setup],AccentText,bold),24,56);
            Put(dialog,Caption("Aynı araçta hangi yarış ayarları güncellensin?",Muted,regular),24,86);
            var targets=Enumerable.Range(0,UndergroundSave.DynoSetups.Length).Where(i=>i!=setup).ToArray();
            var choices=targets.Select(i=>new DarkCheckBox{Text=UndergroundSave.DynoSetups[i],AutoSize=true}).ToArray();
            for(int i=0;i<choices.Length;i++)Put(dialog,choices[i],24+(i%2)*230,128+(i/2)*34);
            var parameters=new DarkCheckBox{Text="Gelişmiş ayarlar",AutoSize=true,Checked=true};
            var curves=new DarkCheckBox{Text="ECU ve turbo eğrileri",AutoSize=true,Checked=true};
            Put(dialog,parameters,24,217);
            Put(dialog,curves,254,217);
            Put(dialog,Caption("Seçili hedeflerde işaretlenen ayar grupları değişir.",Muted,regular),24,267);
            var apply=ActionButton("Kopyalamayı hazırla",184,()=>{
                var selected=targets.Where((target,i)=>choices[i].Checked).ToArray();
                working.CopyDynoSetup(slot,setup,selected,parameters.Checked,curves.Checked);
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            apply.Enabled=false;
            foreach(var option in choices.Concat(new[]{parameters,curves}))
                option.CheckedChanged+=(s,e)=>apply.Enabled=choices.Any(box=>box.Checked)&&(parameters.Checked||curves.Checked);
            Put(dialog,apply,24,332);
            var cancel=ActionButton("Vazgeç",111,()=>dialog.Close());
            cancel.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=cancel;
            Put(dialog,cancel,418,332);
            dialog.ShowDialog(this);
        }
    }

    private void CompareDynoSetup()
    {
        int slot=dynoTarget.SelectedIndex,setup=dynoSetup.SelectedIndex;
        if(!ReadyCar(slot)||setup<0)return;
        var saved=activeProfile.Open();
        bool same=slot<saved.SlotCount&&saved.HasCar(slot)&&saved.Model(slot)==working.Model(slot);
        using(var dialog=PanelDialog("Dyno karşılaştırması",697,468))
        {
            Put(dialog,Caption("Dyno karşılaştırması",TextColor,subheading),22,17);
            Put(dialog,Caption(ModelName(working.Model(slot))+"   ·   "+UndergroundSave.DynoSetups[setup],AccentText,bold),24,54);
            var baseline=new ComboBox{AccessibleName="Karşılaştırma tabanı"};
            SetupChoice(baseline,248);
            if(same)baseline.Items.Add("Diskteki ayar");
            baseline.Items.Add("Nötr ayar (100)");
            Put(dialog,baseline,24,86);
            var rows=new ListView{Size=new Size(649,274),View=View.Details,FullRowSelect=true,
                BackColor=Field,ForeColor=TextColor,BorderStyle=BorderStyle.None,HeaderStyle=ColumnHeaderStyle.Nonclickable};
            rows.Columns.Add("Ayar",335);
            rows.Columns.Add("Başlangıç",93);
            rows.Columns.Add("Açık ayar",93);
            rows.Columns.Add("Fark",100);
            StyleDetailsTable(rows);
            Put(dialog,rows,24,127);
            var count=Caption("",Muted,regular);
            Put(dialog,count,24,424);
            Action refresh=()=>{
                var current=DynoValues(working,slot,setup);
                var before=same&&baseline.SelectedIndex==0?DynoValues(saved,slot,setup):Enumerable.Repeat(100,current.Length).ToArray();
                rows.BeginUpdate();
                try
                {
                    rows.Items.Clear();
                    for(int i=0;i<current.Length;i++)
                    {
                        if(current[i]==before[i])continue;
                        string name=i<DynoFields.Length?DynoFields[i]:
                            (i<DynoFields.Length+9?"ECU":"Turbo")+" · Nokta "+((i-DynoFields.Length)%9+1);
                        rows.Items.Add(new ListViewItem(new[]{name,before[i].ToString(),current[i].ToString(),
                            (current[i]-before[i]).ToString("+0;-0;0")}));
                    }
                }
                finally{rows.EndUpdate();}
                count.Text=rows.Items.Count==0?"Ayar farkı yok.":rows.Items.Count+" ayar farklı";
            };
            baseline.SelectedIndexChanged+=(s,e)=>refresh();
            baseline.SelectedIndex=0;
            var close=ActionButton("Kapat",111,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,562,414);
            var transfer=ActionButton("Diğer yarışlara kopyala…",200,()=>dialog.DialogResult=DialogResult.Retry);
            Put(dialog,transfer,350,414);
            var simulate=ActionButton("Simülasyonu aç…",145,()=>dialog.DialogResult=DialogResult.Yes);
            Put(dialog,simulate,193,414);
            var result=dialog.ShowDialog(this);
            if(result==DialogResult.Retry)OpenDynoTransfer();
            if(result==DialogResult.Yes)OpenDynoSimulation();
        }
    }

    private static int[] DynoValues(UndergroundSave save,int slot,int setup)
    {
        return save.ReadDynoParameters(slot,setup).Select(value=>(int)value)
            .Concat(save.ReadCurve(slot,setup,false)).Concat(save.ReadCurve(slot,setup,true)).ToArray();
    }

    private void OpenDynoParameters()
    {
        int slot=dynoTarget.SelectedIndex,setup=dynoSetup.SelectedIndex;
        if(!ReadyCar(slot)||setup<0)return;
        byte[] original=working.ReadDynoParameters(slot,setup);
        using(var dialog=PanelDialog("Dyno ayarları",760,560))
        {
            Put(dialog,Caption("Gelişmiş Dyno ayarları",TextColor,subheading),20,15);
            Put(dialog,Caption(ModelName(working.Model(slot))+"  ·  "+UndergroundSave.DynoSetups[setup],AccentText,bold),22,51);
            Put(dialog,Caption("Ayar ölçeği 0–200. 100, aracın nötr ayarıdır.",Muted,regular),22,80);
            string[] categories={"Süspansiyon ve direksiyon","Şanzıman","NOS, fren ve yol tutuşu"};
            int[] starts={0,9,16,23};
            var cards=new Panel[categories.Length];
            var tabs=new Button[categories.Length];
            var inputs=new NumericUpDown[DynoFields.Length];
            Action<int> select=category=>{
                for(int i=0;i<cards.Length;i++)
                {
                    cards[i].Visible=i==category;
                    tabs[i].BackColor=i==category?AccentDim:Field;
                }
                cards[category].BringToFront();
            };
            for(int category=0;category<categories.Length;category++)
            {
                int group=category;
                var tab=tabs[group]=ActionButton(categories[group],225,()=>select(group));
                Put(dialog,tab,22+group*238,110);
                var card=cards[group]=new EditorCard{BackColor=Card,Corner=10,Size=new Size(702,327)};
                Put(dialog,card,22,157);
                for(int i=starts[group];i<starts[group+1];i++)
                {
                    int y=12+(i-starts[group])*34;
                    Put(card,Caption(DynoFields[i],original[i]<=200?TextColor:Muted,regular),19,y+4);
                    inputs[i]=new NumericUpDown{Minimum=0,Maximum=Math.Max(200,(int)original[i]),Value=original[i],
                        Width=165,BackColor=Field,ForeColor=TextColor,Enabled=original[i]<=200,AccessibleName=DynoFields[i]};
                    Put(card,inputs[i],516,y);
                }
            }
            select(0);
            var ready=ActionButton("Ayarları hazırla",166,()=>{
                working.SetDynoParameters(slot,setup,inputs.Select(input=>(byte)input.Value).ToArray());
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            ready.Enabled=false;
            var count=Caption("",Muted,regular);
            Put(dialog,count,403,510);
            Action update=()=>{
                int changed=inputs.Select((field,i)=>(byte)field.Value!=original[i]).Count(value=>value);
                ready.Enabled=changed>0;
                count.Text=changed==0?"":changed+" ayar değişti";
            };
            foreach(var input in inputs)input.ValueChanged+=(s,e)=>update();
            Put(dialog,ready,22,502);
            var neutral=ActionButton("Tümünü nötrle",172,()=>{
                foreach(var field in inputs)if(field.Enabled)field.Value=100;
            });
            Put(dialog,neutral,202,502);
            var close=ActionButton("Vazgeç",112,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,612,502);
            dialog.ShowDialog(this);
        }
    }
}
