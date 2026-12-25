using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private bool checkedCatalogPreference;
    private readonly string catalogCache,installedGame;
    private static string DefaultCatalogCache
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Pursuit Lab Launcher","Underground 2"); }
    }

    private string ActiveGameCache()
    {
        string marker=Path.Combine(catalogCache,"active-data.txt");
        if(File.Exists(marker)&&new FileInfo(marker).Length==32)
        {
            Guid id;
            if(Guid.TryParseExact(File.ReadAllText(marker),"N",out id))
            {
                string folder=Path.Combine(catalogCache,id.ToString("N"));
                if(File.Exists(Path.Combine(folder,"GLOBALB.BUN"))&&File.Exists(Path.Combine(folder,"English.bin")))return folder;
            }
        }
        return catalogCache;
    }

    private string RememberAsset(string path,string name)
    {
        string folder=ActiveGameCache();
        string target=Path.Combine(folder,name);
        if(string.Equals(Path.GetFullPath(path),target,StringComparison.OrdinalIgnoreCase))return target;
        Directory.CreateDirectory(folder);
        WriteExport(target,File.ReadAllBytes(path));
        return target;
    }

    private void TryLoadRememberedCatalog()
    {
        if(checkedCatalogPreference)return;
        checkedCatalogPreference=true;
        string folder=catalogCache;
        try{folder=ActiveGameCache();}catch(IOException){}catch(UnauthorizedAccessException){}
        string catalog=Path.Combine(folder,"GLOBALB.BUN");
        string language=Path.Combine(folder,"English.bin");
        try
        {
            if(!File.Exists(catalog))
            {
                string preference=Path.Combine(Path.GetDirectoryName(catalogCache),"catalog-path.txt");
                if(File.Exists(preference))
                {
                    string old=File.ReadAllText(preference).Trim();
                    if(File.Exists(old))
                    {
                        ReadCatalog(old);
                        catalog=RememberAsset(old,"GLOBALB.BUN");
                    }
                }
            }
            string installed=Path.Combine(installedGame,"GLOBAL","GLOBALB.BUN");
            if(!File.Exists(catalog)&&File.Exists(installed))
            {
                ReadCatalog(installed);
                catalog=RememberAsset(installed,"GLOBALB.BUN");
            }
            if(File.Exists(catalog))
            {
                visualCatalog=ReadCatalog(catalog);
                visualCatalogFile=catalog;
            }
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(InvalidDataException){}
        catch(ArgumentException){}
        try
        {
            string installed=Path.Combine(installedGame,"LANGUAGES","English.bin");
            if(!File.Exists(language)&&File.Exists(installed))
            {
                new SmsLanguage(installed);
                language=RememberAsset(installed,"English.bin");
            }
            if(File.Exists(language))
            {
                smsLanguage=new SmsLanguage(language);
                smsLanguageFile=language;
            }
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(InvalidDataException){}
    }

    private void ImportGameDirectory(string folder)
    {
        string catalog=Path.Combine(folder,"GLOBAL","GLOBALB.BUN");
        string language=Path.Combine(folder,"LANGUAGES","English.bin");
        if(!File.Exists(catalog)||!File.Exists(language))
            throw new InvalidDataException("GLOBAL ve LANGUAGES klasörlerinin bulunduğu Underground 2 ana klasörünü seç.");
        byte[] bytes=ReadBun(catalog);
        var nextVisual=new VisualCatalog(bytes,Resource("visual-slots.tsv"));
        var nextCareer=new CareerCatalog(bytes);
        string id=Guid.NewGuid().ToString("N");
        string destination=Path.Combine(catalogCache,id);
        Directory.CreateDirectory(destination);
        string catalogCopy=Path.Combine(destination,"GLOBALB.BUN");
        string languageCopy=Path.Combine(destination,"English.bin");
        SmsLanguage nextLanguage;
        try
        {
            using(var input=File.OpenRead(language))
            {
                if(input.Length<28||input.Length>4*1024*1024)
                    throw new InvalidDataException("Underground 2 dil tablosu okunamadı.");
                using(var output=File.Create(languageCopy))input.CopyTo(output);
            }
            nextLanguage=new SmsLanguage(languageCopy);
            WriteExport(catalogCopy,bytes);
            WriteExport(Path.Combine(catalogCache,"active-data.txt"),Encoding.ASCII.GetBytes(id));
        }
        catch
        {
            File.Delete(catalogCopy);
            File.Delete(languageCopy);
            Directory.Delete(destination);
            throw;
        }
        visualCatalog=nextVisual;
        careerCatalog=nextCareer;
        smsLanguage=nextLanguage;
        visualCatalogFile=careerCatalogFile=catalogCopy;
        smsLanguageFile=languageCopy;
        checkedCatalogPreference=true;
        gameDataReady.Text="Oyun verileri hazır";
        if(!HasResource("icon.open.png"))GameArt.Import(catalogCache,folder);
        RefreshSections();
    }

    private const string GamePackManifest="pursuit-u2-v1.sha256";

    private void ExportGamePack(string path)
    {
        byte[] catalog=ReadBun(careerCatalogFile??visualCatalogFile);
        new SmsLanguage(smsLanguageFile);
        byte[] language=File.ReadAllBytes(smsLanguageFile);
        string full=Path.GetFullPath(path);
        string root=Path.GetFullPath(catalogCache).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(full.StartsWith(root,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Paketi önbellek klasörü dışında kaydet.");
        using(var output=new MemoryStream())
        {
            using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
            {
                WritePackEntry(zip,"GLOBALB.BUN",catalog);
                WritePackEntry(zip,"English.bin",language);
                using(var sha=SHA256.Create())
                    WritePackEntry(zip,GamePackManifest,sha.ComputeHash(catalog).Concat(sha.ComputeHash(language)).ToArray());
            }
            WriteExport(full,output.ToArray());
        }
    }

    private static void WritePackEntry(ZipArchive zip,string name,byte[] data)
    {
        using(var stream=zip.CreateEntry(name).Open())stream.Write(data,0,data.Length);
    }

    private static void CopyPackEntry(ZipArchive zip,string name,string destination,int limit)
    {
        var entry=zip.GetEntry(name);
        if(entry==null||entry.Length<1||entry.Length>limit)
            throw new InvalidDataException("Oyun verisi paketinde "+name+" eksik veya geçersiz.");
        using(var input=entry.Open())
        using(var output=File.Create(destination))
        {
            var buffer=new byte[65536];
            long remaining=entry.Length;
            while(remaining>0)
            {
                int count=input.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));
                if(count==0)throw new InvalidDataException("Oyun verisi paketi eksik.");
                output.Write(buffer,0,count);
                remaining-=count;
            }
            if(input.ReadByte()!=-1)throw new InvalidDataException("Oyun verisi paketi boyutu geçersiz.");
        }
    }

    private void ImportGamePack(string path)
    {
        string folder=Path.Combine(catalogCache,"import-"+Guid.NewGuid().ToString("N"));
        string global=Path.Combine(folder,"GLOBAL");
        string languages=Path.Combine(folder,"LANGUAGES");
        Directory.CreateDirectory(global);
        try
        {
            Directory.CreateDirectory(languages);
            using(var file=File.OpenRead(path))
            {
                if(file.Length>69L*1024*1024)throw new InvalidDataException("Oyun verisi paketi çok büyük.");
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read))
                {
                    var manifest=zip.GetEntry(GamePackManifest);
                    if(zip.Entries.Count!=(manifest==null?2:3))
                        throw new InvalidDataException("Geçerli bir Pursuit Lab oyun verisi paketi seç.");
                    string catalog=Path.Combine(global,"GLOBALB.BUN");
                    string language=Path.Combine(languages,"English.bin");
                    CopyPackEntry(zip,"GLOBALB.BUN",catalog,64*1024*1024);
                    CopyPackEntry(zip,"English.bin",language,4*1024*1024);
                    if(manifest!=null)VerifyGamePack(manifest,catalog,language);
                }
            }
            ImportGameDirectory(folder);
        }
        finally
        {
            File.Delete(Path.Combine(global,"GLOBALB.BUN"));
            File.Delete(Path.Combine(languages,"English.bin"));
            Directory.Delete(global);
            if(Directory.Exists(languages))Directory.Delete(languages);
            Directory.Delete(folder);
        }
    }

    private static void VerifyGamePack(ZipArchiveEntry manifest,string catalog,string language)
    {
        if(manifest.Length!=64)throw new InvalidDataException("Oyun verisi paketinin kontrol kaydı geçersiz.");
        byte[] expected;
        using(var reader=new BinaryReader(manifest.Open()))
        {
            expected=reader.ReadBytes(64);
            if(reader.BaseStream.ReadByte()!=-1)throw new InvalidDataException("Oyun verisi paketinin kontrol kaydı geçersiz.");
        }
        byte[] actual;
        using(var sha=SHA256.Create())
        using(var a=File.OpenRead(catalog))
        using(var b=File.OpenRead(language))
            actual=sha.ComputeHash(a).Concat(sha.ComputeHash(b)).ToArray();
        if(!expected.SequenceEqual(actual))
            throw new InvalidDataException("Oyun verisi paketinin bütünlük kontrolü başarısız. Yeni bir kopya kullan.");
    }

    private void OpenGameData()
    {
        TryLoadRememberedCatalog();
        using(var dialog=PanelDialog("Underground 2 oyun verileri",620,330))
        {
            Put(dialog,Caption("Yerel oyun verileri",TextColor,subheading),22,17);
            Put(dialog,Caption("İçe aktarılan dosyalar bilgisayarında saklanır ve çevrimdışı çalışır.",Muted,regular),24,54);
            var catalog=Caption("",TextColor,bold);
            var language=Caption("",TextColor,bold);
            Put(dialog,catalog,24,103);
            Put(dialog,language,24,147);
            Button exportPack=null;
            Action sync=()=>{
                if(exportPack!=null)exportPack.Enabled=File.Exists(careerCatalogFile??visualCatalogFile)&&File.Exists(smsLanguageFile);
                catalog.Text="Araç, parça, kariyer ve Dyno   ·   "+(visualCatalog!=null&&careerCatalog!=null?"Hazır":"Katalog gerekli");
                language.Text="İngilizce SMS metinleri   ·   "+(smsLanguage!=null?"Hazır":"Dil dosyası gerekli");
                catalog.ForeColor=visualCatalog!=null&&careerCatalog!=null?Good:Ink.Warn;
                language.ForeColor=smsLanguage!=null?Good:Ink.Warn;
            };
            sync();
            var import=ActionButton("Oyun klasörünü seç…",194,()=>{
                using(var picker=new FolderBrowserDialog{Description="Underground 2 ana klasörü",
                    ShowNewFolderButton=false,SelectedPath=Directory.Exists(installedGame)?installedGame:""})
                {
                    if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
                    ImportGameDirectory(picker.SelectedPath);
                    sync();
                }
            },true);
            Put(dialog,import,24,202);
            var importPack=ActionButton("Paketi içe aktar…",164,()=>{
                using(var picker=new OpenFileDialog{Filter="Pursuit Lab oyun verileri|*.plu2data",CheckFileExists=true})
                    if(picker.ShowDialog(dialog)==DialogResult.OK){ImportGamePack(picker.FileName);sync();}
            });
            Put(dialog,importPack,230,202);
            exportPack=ActionButton("Paketi dışa aktar…",169,()=>{
                using(var picker=new SaveFileDialog{Filter="Pursuit Lab oyun verileri|*.plu2data",
                    DefaultExt="plu2data",AddExtension=true,FileName="Underground-2"})
                    if(picker.ShowDialog(dialog)==DialogResult.OK)ExportGamePack(picker.FileName);
            });
            Put(dialog,exportPack,406,202);
            sync();
            var close=ActionButton("Kapat",105,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,489,268);
            dialog.ShowDialog(this);
        }
    }

    internal sealed class LocalSave
    {
        internal string Path,Driver;
        internal DateTime Modified;
        internal bool Valid;
        public override string ToString()
        {
            return Driver+"   ·   "+Modified.ToString("dd.MM.yyyy  HH:mm")+"   ·   "+(Valid?"Kayıt sağlam":"Checksum kontrolü gerekli");
        }
    }

    internal static LocalSave[] FindLocalSaves(IEnumerable<string> roots)
    {
        var found=new List<LocalSave>();
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string root in roots.Where(Directory.Exists))
        {
            try
            {
                foreach(string folder in Directory.EnumerateDirectories(root))
                {
                    string name=Path.GetFileName(folder);
                    string path=Path.Combine(folder,name);
                    if(!visited.Add(Path.GetFullPath(path))||!File.Exists(path))continue;
                    try
                    {
                        if(new FileInfo(path).Length!=UndergroundSave.Size)continue;
                        byte[] bytes=File.ReadAllBytes(path);
                        if(!UndergroundSave.Recognizes(bytes))continue;
                        var save=new UndergroundSave(bytes);
                        found.Add(new LocalSave{Path=path,Driver=string.IsNullOrEmpty(save.Driver)?name:save.Driver,
                            Modified=File.GetLastWriteTime(path),Valid=save.Checksums().All(ok=>ok)});
                    }
                    catch(IOException){}
                    catch(UnauthorizedAccessException){}
                }
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        return found.OrderByDescending(item=>item.Modified).ToArray();
    }

    private void OpenLocalSaves()
    {
        var roots=new[]{Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.CommonApplicationData}
            .Select(folder=>Path.Combine(Environment.GetFolderPath(folder),"NFS Underground 2"));
        var records=FindLocalSaves(roots);
        using(var dialog=PanelDialog("Yerel kayıtlar",665,386))
        {
            Put(dialog,Caption("Yerel Underground 2 kayıtları",TextColor,subheading),21,16);
            var info=Caption(records.Length==0?"Standart klasörlerde kayıt bulunamadı.":"Düzenlemek istediğin profili seç.",Muted,regular);
            Put(dialog,info,23,55);
            var list=new ListBox{Size=new Size(615,218),BackColor=Field,ForeColor=TextColor,IntegralHeight=false,
                AccessibleName="Bulunan Windows kayıtları"};
            list.Items.AddRange(records.Cast<object>().ToArray());
            Put(dialog,list,23,87);
            var open=ActionButton("Seçili kaydı aç",168,()=>{
                var record=list.SelectedItem as LocalSave;
                if(record==null||!CanDiscard())return;
                Open(record.Path);
                dialog.DialogResult=DialogResult.OK;
            },true);
            GiveIcon(open,"open",20);
            open.Enabled=false;
            list.SelectedIndexChanged+=(s,e)=>open.Enabled=list.SelectedIndex>=0;
            list.DoubleClick+=(s,e)=>{if(open.Enabled)open.PerformClick();};
            Put(dialog,open,23,323);
            var choose=ActionButton("Dosya seç…",130,()=>{
                dialog.DialogResult=DialogResult.Retry;
            });
            Put(dialog,choose,204,323);
            var close=ActionButton("Kapat",116,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,522,323);
            if(dialog.ShowDialog(this)==DialogResult.Retry)ChooseFile();
        }
    }
}
