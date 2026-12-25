using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

internal sealed class AppearancePreset
{
    private const uint Magic=0x32534c50;
    private const int Header=12, ValuesSize=680, BodyFlags=12, Payload=Header+ValuesSize+BodyFlags;
    internal readonly uint Model;
    internal readonly uint[] Parts;
    internal readonly byte[] Flags;

    internal AppearancePreset(uint model,uint[] parts,byte[] flags)
    {
        if(model==0||parts.Length!=170||flags.Length!=BodyFlags||flags.Any(flag=>flag>1))
            throw new InvalidDataException("Görünüm dosyasındaki değerler doğrulanamadı.");
        Model=model;
        Parts=(uint[])parts.Clone();
        Flags=(byte[])flags.Clone();
    }

    internal byte[] Encode()
    {
        var bytes=new byte[Payload+32];
        Buffer.BlockCopy(BitConverter.GetBytes(Magic),0,bytes,0,4);
        bytes[4]=1;
        Buffer.BlockCopy(BitConverter.GetBytes(Model),0,bytes,8,4);
        Buffer.BlockCopy(Parts,0,bytes,Header,ValuesSize);
        Buffer.BlockCopy(Flags,0,bytes,Header+ValuesSize,BodyFlags);
        using(var sha=SHA256.Create())
            Buffer.BlockCopy(sha.ComputeHash(bytes,0,Payload),0,bytes,Payload,32);
        return bytes;
    }

    internal static AppearancePreset Open(string path)
    {
        if(new FileInfo(path).Length!=Payload+32)
            throw new InvalidDataException("Görünüm dosyası boyutu geçersiz.");
        return Decode(File.ReadAllBytes(path));
    }

    internal static AppearancePreset Decode(byte[] bytes)
    {
        if(bytes.Length!=Payload+32||BitConverter.ToUInt32(bytes,0)!=Magic||BitConverter.ToUInt32(bytes,4)!=1)
            throw new InvalidDataException("Görünüm dosyası biçimi desteklenmiyor.");
        using(var sha=SHA256.Create())
            if(!sha.ComputeHash(bytes,0,Payload).SequenceEqual(bytes.Skip(Payload)))
                throw new InvalidDataException("Görünüm dosyasının bütünlük kontrolü başarısız.");
        var values=new uint[170];
        Buffer.BlockCopy(bytes,Header,values,0,ValuesSize);
        return new AppearancePreset(BitConverter.ToUInt32(bytes,8),values,
            bytes.Skip(Header+ValuesSize).Take(BodyFlags).ToArray());
    }
}

internal sealed partial class Launcher
{
    private Button appearanceFiles;

    private void OpenAppearanceFiles()
    {
        int slot=visualTarget.SelectedIndex;
        if(!ReadyCar(slot))return;
        using(var dialog=PanelDialog("Görünüm dosyaları",580,235))
        {
            Put(dialog,Caption("Görünüm dosyaları",TextColor,subheading),20,16);
            Put(dialog,Caption(ModelName(working.Model(slot))+"  ·  Yuva "+(slot+1),AccentText,bold),23,54);
            Put(dialog,Caption("Tasarımı sakla veya aynı model araç için dosyadan hazırla.",Muted,regular),23,86);
            var export=ActionButton("Görünümü dışa aktar…",220,()=>ExportAppearance(dialog,slot));
            var import=ActionButton("Görünüm dosyası aç…",220,()=>ImportAppearance(dialog,slot),true);
            GiveIcon(export,"save",20);
            GiveIcon(import,"open",20);
            Put(dialog,export,23,122);
            Put(dialog,import,253,122);
            var close=ActionButton("Kapat",110,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,443,176);
            dialog.ShowDialog(this);
        }
    }

    private void ExportAppearance(Form owner,int slot)
    {
        string name=ModelName(working.Model(slot));
        foreach(char c in Path.GetInvalidFileNameChars())name=name.Replace(c,'-');
        using(var picker=new SaveFileDialog{Title="Görünümü dışa aktar",FileName=name,
            Filter="Pursuit Lab görünümü|*.plu2style",DefaultExt="plu2style",AddExtension=true})
        {
            if(picker.ShowDialog(owner)!=DialogResult.OK)return;
            WriteExport(picker.FileName,working.ExportAppearance(slot).Encode());
            status.Text="Görünüm dışa aktarıldı  ·  "+Path.GetFileName(picker.FileName);
        }
    }

    private void ImportAppearance(Form owner,int slot)
    {
        AppearancePreset preset;
        using(var picker=new OpenFileDialog{Title="Görünüm dosyasını aç",
            Filter="Pursuit Lab görünümü|*.plu2style",CheckFileExists=true})
        {
            if(picker.ShowDialog(owner)!=DialogResult.OK)return;
            preset=AppearancePreset.Open(picker.FileName);
        }
        if(preset.Model!=working.Model(slot))throw new InvalidDataException("Bu görünüm farklı bir araç modeline ait.");
        using(var dialog=PanelDialog("Görünümü hazırla",520,430))
        {
            Put(dialog,Caption("Aktarılacak grupları seç",TextColor,subheading),20,16);
            var options=UndergroundSave.VisualGroups.Select(name=>
                new DarkCheckBox{Text=name,AutoSize=true,Checked=true,ForeColor=TextColor}).ToArray();
            for(int i=0;i<options.Length;i++)Put(dialog,options[i],23,62+i*30);
            var apply=ActionButton("Seçilenleri hazırla",180,()=>{
                working.ImportAppearance(slot,preset,options.Select(option=>option.Checked).ToArray());
                RefreshState();
                dialog.DialogResult=DialogResult.OK;
            },true);
            foreach(var option in options)option.CheckedChanged+=(s,e)=>apply.Enabled=options.Any(item=>item.Checked);
            Put(dialog,apply,23,362);
            var cancel=ActionButton("Vazgeç",108,()=>dialog.Close());
            cancel.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=cancel;
            Put(dialog,cancel,386,362);
            if(dialog.ShowDialog(owner)==DialogResult.OK)owner.Close();
        }
    }
}
