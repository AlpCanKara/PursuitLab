using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private Button backups,resetPending;

    private sealed class BackupChoice
    {
        internal string Path;
        internal DateTime Modified;
        public override string ToString(){return Modified.ToString("dd.MM.yyyy  HH:mm:ss")+"   ·   "+System.IO.Path.GetFileName(Path);}
    }

    private Form PanelDialog(string title,int width,int height)
    {
        var available=Screen.FromControl(this).WorkingArea;
        int shownWidth=Math.Min(width,Math.Max(200,available.Width-32));
        int shownHeight=Math.Min(height,Math.Max(160,available.Height-64));
        var dialog=new Form{Text="Pursuit Lab · "+title,ClientSize=new Size(shownWidth,shownHeight),
            AutoScroll=shownWidth<width||shownHeight<height,
            BackColor=Canvas,ForeColor=TextColor,Font=regular,Icon=Icon,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false,MinimizeBox=false};
        dialog.Load+=(s,e)=>{FieldFrame.WrapAll(dialog,true);BindWindowChrome(dialog);};
        return dialog;
    }

    private void ShowReview(string[] lines,string heading="Değişiklikleri gör",string explanation="Hazırlanan değişiklikler kayıt dosyasına kaydettiğinde uygulanır.",Form owner=null)
    {
        using(var dialog=PanelDialog(heading,715,413))
        {
            Put(dialog,Caption(heading,TextColor,subheading),21,16);
            Put(dialog,Caption(explanation,Muted,regular),23,53);
            var report=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Field,
                ForeColor=TextColor,Size=new Size(665,244),BorderStyle=BorderStyle.FixedSingle,
                Text=lines.Length==0?"Değişiklik yok.":string.Join(Environment.NewLine,lines.Select(line=>line.StartsWith("— ")?line:"•  "+line))};
            Put(dialog,report,23,86);
            // A read-only box gets focus with all its text selected; show it unselected.
            dialog.Shown+=(s,e)=>{report.SelectionStart=0;report.SelectionLength=0;};
            var close=ActionButton("Kapat",116,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,572,351);
            dialog.ShowDialog(owner??this);
        }
    }

    private void OpenSaveConflict()
    {
        using(var dialog=PanelDialog("Dosya diskte değişti",632,240))
        {
            Put(dialog,Caption("Dosya diskte değişti",Ink.Warn,subheading),22,18);
            Put(dialog,Caption("Bekleyen düzenlemelerin hâlâ açık. Diskteki dosyaya yazılmadı.",TextColor,regular),25,64);
            Put(dialog,Caption("Yeni bir kopya çıkarabilir veya diskteki sürümü yeniden açabilirsin.",Muted,regular),25,95);
            var exportCopy=ActionButton("Kopyayı dışa aktar…",180,()=>dialog.DialogResult=DialogResult.Retry,true);
            var reload=ActionButton("Diskteki sürümü aç…",177,()=>{
                var incoming=new SavePackage(package.PathName);
                if(!CanDiscard(dialog))return;
                string name=activeProfile.Name;
                Open(incoming);
                var match=incoming.Profiles.FirstOrDefault(profile=>string.Equals(profile.Name,name,StringComparison.OrdinalIgnoreCase));
                if(match!=null)profiles.SelectedItem=match;
                dialog.Close();
            });
            var close=ActionButton("Düzenlemeye dön",162,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,exportCopy,25,165);
            Put(dialog,reload,216,165);
            Put(dialog,close,405,165);
            if(dialog.ShowDialog(this)==DialogResult.Retry)Export();
        }
    }

    private void CompareBackup(string backupPath,Form owner)
    {
        var current=new SavePackage(package.PathName);
        var prior=new SavePackage(backupPath);
        if(prior.IsZip!=current.IsZip||prior.IsPaired!=current.IsPaired)
            throw new InvalidDataException("Yedek türü açık dosyayla eşleşmiyor.");
        var lines=new System.Collections.Generic.List<string>();
        foreach(var profile in current.Profiles)
        {
            var match=prior.Profiles.FirstOrDefault(item=>string.Equals(item.Name,profile.Name,StringComparison.OrdinalIgnoreCase));
            if(match==null&&current.Profiles.Count==1&&prior.Profiles.Count==1)match=prior.Profiles[0];
            if(match==null){lines.Add(profile.Name+"  ·  Yedekte yok");continue;}
            var before=profile.Open();
            var after=match.Open();
            var changes=CompareProfiles(before,after);
            if(!before.Checksums().SequenceEqual(after.Checksums()))
                changes.Add("Kayıt bütünlüğü  "+(before.Checksums().All(ok=>ok)?"Sağlam":"Sorunlu")+
                    " → "+(after.Checksums().All(ok=>ok)?"Sağlam":"Sorunlu"));
            if(changes.Count==0&&(!before.Career.SequenceEqual(after.Career)||
                before.Garage!=null&&after.Garage!=null&&!before.Garage.SequenceEqual(after.Garage)))
                changes.Add("Diğer kayıt alanlarında fark var.");
            if(changes.Count==0)continue;
            if(current.IsZip)lines.Add(profile.Name);
            lines.AddRange(changes);
        }
        if(current.IsZip&&current.Profiles.Count+prior.Profiles.Count>2)
            foreach(var profile in prior.Profiles.Where(item=>!current.Profiles.Any(open=>
                string.Equals(open.Name,item.Name,StringComparison.OrdinalIgnoreCase))))
                lines.Add(profile.Name+"  ·  Yedekten geri gelir");
        ShowReview(lines.ToArray(),"Yedeği karşılaştır","Diskteki kayıt → Seçili yedek. Kaydedilmiş değerler karşılaştırılır.",owner);
    }

    private void OpenBackups()
    {
        if(package==null)return;
        string path=package.PathName;
        string prefix=Path.GetFileName(path)+".pursuit-";
        Func<BackupChoice[]> choices=()=>Directory.EnumerateFiles(Path.GetDirectoryName(path))
            .Where(file=>{
                string name=Path.GetFileName(file);
                return name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&name.EndsWith(".bak",StringComparison.OrdinalIgnoreCase);
            })
            .Select(file=>new BackupChoice{Path=file,Modified=File.GetLastWriteTime(file)})
            .OrderByDescending(item=>item.Modified).ToArray();
        using(var dialog=PanelDialog("Yedekler",665,383))
        {
            Put(dialog,Caption("Yedek geçmişi",TextColor,subheading),21,16);
            var hint=Caption("",Muted,regular);
            Put(dialog,hint,23,55);
            var list=new ListBox{Size=new Size(615,208),IntegralHeight=false,BackColor=Field,ForeColor=TextColor,
                AccessibleName="Dosyanın önceki yedekleri"};
            Action reload=()=>{
                var rows=choices();
                list.Items.Clear();
                list.Items.AddRange(rows.Cast<object>().ToArray());
                hint.Text=rows.Length==0?"Bu dosya için henüz yedek alınmadı.":"Geri dönmeden önce mevcut dosyanın da yedeği alınır.";
            };
            reload();
            Put(dialog,list,23,85);
            var restore=ActionButton("Seçili yedeğe dön",193,()=>{
                var item=list.SelectedItem as BackupChoice;
                if(item==null)return;
                if(!CanDiscard(dialog))return;
                if(DarkMessage.Show(dialog,item.Modified.ToString("dd.MM.yyyy HH:mm:ss")+" tarihli yedek geri yüklensin mi?",
                    "Yedeğe dön",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                var prior=new SavePackage(item.Path);
                if(prior.IsZip!=package.IsZip)throw new InvalidDataException("Yedek türü açık dosyayla eşleşmiyor.");
                string backup=package.ReplaceWithBackup(prior.Original);
                Open(path);
                status.Text="Yedek geri yüklendi  ·  Önceki dosya: "+Path.GetFileName(backup);
                dialog.Close();
            },true);
            GiveIcon(restore,"reset",20);
            restore.Enabled=false;
            var compare=ActionButton("Karşılaştır…",119,()=>{
                var item=list.SelectedItem as BackupChoice;
                if(item!=null)CompareBackup(item.Path,dialog);
            });
            compare.Enabled=false;
            list.SelectedIndexChanged+=(s,e)=>compare.Enabled=restore.Enabled=list.SelectedIndex>=0;
            Put(dialog,compare,396,315);
            Put(dialog,restore,23,315);
            var backupNow=ActionButton("Şimdi yedek al",162,()=>{
                string backup=package.CreateBackup();
                reload();
                status.Text="Yedek oluşturuldu  ·  "+Path.GetFileName(backup);
            });
            GiveIcon(backupNow,"save",18);
            Put(dialog,backupNow,227,315);
            var close=ActionButton("Kapat",116,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,522,315);
            dialog.ShowDialog(this);
        }
    }
}
