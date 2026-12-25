using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

internal sealed class TuningPreset
{
    private const uint Magic=0x32554c50;
    private const int Header=12, Payload=54+9+205, Size=Header+Payload+32;
    private const int AppearanceSize=12+680+12+32;
    internal readonly uint Model;
    internal readonly byte[] Regular, Unique, Dyno;
    internal readonly AppearancePreset Appearance;

    internal TuningPreset(uint model,byte[] regular,byte[] unique,byte[] dyno,AppearancePreset appearance=null)
    {
        if(model==0||appearance!=null&&appearance.Model!=model||regular.Length!=54||unique.Length!=9||dyno.Length!=205||
            regular.Any(value=>value>1)||unique.Any(value=>value>1)||dyno.Any(value=>value>200))
            throw new InvalidDataException("Ayar dosyasındaki değerler doğrulanamadı.");
        Model=model;
        Regular=(byte[])regular.Clone();
        Unique=(byte[])unique.Clone();
        Dyno=(byte[])dyno.Clone();
        Appearance=appearance;
    }

    internal static TuningPreset Open(string path)
    {
        long length=new FileInfo(path).Length;
        if(length!=Size&&length!=Size+AppearanceSize)throw new InvalidDataException("Bu dosya geçerli bir Pursuit Lab araç ayarı değil.");
        return Decode(File.ReadAllBytes(path));
    }

    internal byte[] Encode()
    {
        byte[] bytes=new byte[Appearance==null?Size:Size+AppearanceSize];
        Buffer.BlockCopy(BitConverter.GetBytes(Magic),0,bytes,0,4);
        bytes[4]=Appearance==null?(byte)1:(byte)2;
        Buffer.BlockCopy(BitConverter.GetBytes(Model),0,bytes,8,4);
        Buffer.BlockCopy(Regular,0,bytes,Header,Regular.Length);
        Buffer.BlockCopy(Unique,0,bytes,Header+Regular.Length,Unique.Length);
        Buffer.BlockCopy(Dyno,0,bytes,Header+Regular.Length+Unique.Length,Dyno.Length);
        if(Appearance!=null)Buffer.BlockCopy(Appearance.Encode(),0,bytes,Header+Payload,AppearanceSize);
        int digestOffset=bytes.Length-32;
        using(var sha=SHA256.Create())
            Buffer.BlockCopy(sha.ComputeHash(bytes,0,digestOffset),0,bytes,digestOffset,32);
        return bytes;
    }

    internal static TuningPreset Decode(byte[] bytes)
    {
        if(bytes==null||(bytes.Length!=Size&&bytes.Length!=Size+AppearanceSize)||BitConverter.ToUInt32(bytes,0)!=Magic||
            BitConverter.ToUInt32(bytes,4)!=(bytes.Length==Size?1u:2u))
            throw new InvalidDataException("Ayar dosyası biçimi desteklenmiyor.");
        int digestOffset=bytes.Length-32;
        using(var sha=SHA256.Create())
            if(!sha.ComputeHash(bytes,0,digestOffset).SequenceEqual(bytes.Skip(digestOffset)))
                throw new InvalidDataException("Ayar dosyasının bütünlük kontrolü başarısız.");
        return new TuningPreset(BitConverter.ToUInt32(bytes,8),bytes.Skip(Header).Take(54).ToArray(),
            bytes.Skip(Header+54).Take(9).ToArray(),bytes.Skip(Header+63).Take(205).ToArray(),
            bytes.Length==Size?null:AppearancePreset.Decode(bytes.Skip(Header+Payload).Take(AppearanceSize).ToArray()));
    }
}

internal sealed partial class Launcher
{
    private Button presets;

    private void OpenPresetTools()
    {
        int slot=slots.SelectedIndex;
        if(!ReadyCar(slot))return;
        using(var dialog=PanelDialog("Araç ayar dosyaları",650,338))
        {
            Put(dialog,Caption("Araç ayar dosyaları",TextColor,subheading),20,17);
            Put(dialog,Caption(ModelName(working.Model(slot))+"  ·  Yuva "+(slot+1),AccentText,bold),23,54);
            var box=new EditorCard { BackColor=Card, Corner=10,Size=new Size(600,139)};
            Put(dialog,box,23,92);
            Put(box,Caption("Görünüm, performans, Outrun ve Dyno ayarlarını bir dosyada sakla.",TextColor,regular),17,14);
            Put(box,Caption("Bir ayar dosyasını aynı model araca uygulayabilirsin.",Muted,regular),17,41);
            var write=ActionButton("Ayarları dışa aktar…",180,()=>ExportPreset(dialog,slot));
            var read=ActionButton("Ayar dosyasını aç…",185,()=>ImportPreset(dialog,slot),true);
            GiveIcon(write,"save",20);
            GiveIcon(read,"open",20);
            Put(box,write,17,80);
            Put(box,read,215,80);
            var close=ActionButton("Kapat",119,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,504,275);
            dialog.ShowDialog(this);
        }
    }

    private void ExportPreset(Form dialog,int slot)
    {
        var tuning=working.ExportTuning(slot);
        var data=new TuningPreset(tuning.Model,tuning.Regular,tuning.Unique,tuning.Dyno,working.ExportAppearance(slot)).Encode();
        string name=ModelName(working.Model(slot));
        foreach(char c in Path.GetInvalidFileNameChars())name=name.Replace(c,'-');
        using(var picker=new SaveFileDialog{Title="Araç ayar dosyasını kaydet",FileName=name,
            Filter="Pursuit Lab araç ayarı|*.plu2build",DefaultExt="plu2build",AddExtension=true,OverwritePrompt=true})
        {
            if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
            WriteExport(picker.FileName,data);
            status.Text="Araç ayarı dışa aktarıldı  ·  "+Path.GetFileName(picker.FileName);
        }
    }

    private void ImportPreset(Form owner,int slot)
    {
        TuningPreset preset;
        using(var picker=new OpenFileDialog{Title="Pursuit Lab araç ayarı aç",Filter="Pursuit Lab araç ayarı|*.plu2build",CheckFileExists=true})
        {
            if(picker.ShowDialog(owner)!=DialogResult.OK)return;
            preset=TuningPreset.Open(picker.FileName);
        }
        if(preset.Model!=working.Model(slot))throw new InvalidDataException("Bu ayar dosyası farklı bir araç modeline ait.");
        int extra=preset.Appearance==null?0:34;
        using(var dialog=PanelDialog("Araç ayarını hazırla",530,286+extra))
        {
            Put(dialog,Caption("Uygulanacak ayarları seç",TextColor,subheading),20,16);
            Put(dialog,Caption(ModelName(preset.Model),AccentText,bold),23,54);
            string[] names={"Normal performans parçaları","Outrun yükseltmeleri","Beş Dyno ayarı"};
            if(preset.Appearance!=null)names=names.Concat(new[]{"Araç görünümü"}).ToArray();
            var options=names.Select(name=>new DarkCheckBox{Text=name,AutoSize=true,Checked=true,ForeColor=TextColor}).ToArray();
            for(int i=0;i<options.Length;i++)Put(dialog,options[i],23,92+i*34);
            var ready=ActionButton("Seçilenleri hazırla",174,()=>{
                if(options[0].Checked)
                    for(int i=0;i<performance.Count;i++)
                    {
                        var part=performance[i];
                        if(preset.Regular[i]==1&&part.Conflicts.Any(id=>{
                            int index=performance.FindIndex(item=>item.Id==id);
                            return index>=0&&preset.Regular[index]==1;
                        }))throw new InvalidDataException("Ayar dosyasında birbiriyle çakışan performans parçaları var.");
                    }
                working.ImportTuning(slot,preset,options[0].Checked,options[1].Checked,options[2].Checked);
                if(options.Length>3&&options[3].Checked)
                    working.ImportAppearance(slot,preset.Appearance,Enumerable.Repeat(true,UndergroundSave.VisualGroups.Length).ToArray());
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            foreach(var option in options)option.CheckedChanged+=(s,e)=>ready.Enabled=options.Any(item=>item.Checked);
            Put(dialog,ready,23,222+extra);
            var cancel=ActionButton("Vazgeç",114,()=>dialog.Close());
            cancel.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=cancel;
            Put(dialog,cancel,392,222+extra);
            if(dialog.ShowDialog(owner)==DialogResult.OK)owner.Close();
        }
    }

    private static void WriteExport(string path,byte[] bytes) { SaveFileUpdate.WriteCopy(path,bytes); }
}
