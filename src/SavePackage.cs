using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

internal sealed class SavePackage
{
    private const int Limit = 64 * 1024 * 1024;
    internal readonly string PathName;
    private readonly string companionPath;
    internal readonly byte[] Original;
    private readonly List<Entry> entries = new List<Entry>();
    internal readonly List<Profile> Profiles = new List<Profile>();
    internal bool IsZip { get { return entries.Count > 0 && !IsPaired; } }
    internal bool ExportsZip { get { return entries.Count > 0; } }
    internal readonly bool IsPaired;

    internal sealed class Entry
    {
        internal string Name;
        internal byte[] Data;
        internal DateTimeOffset Modified;
        internal int Attributes;
    }

    internal sealed class Profile
    {
        internal string Name, Note;
        internal Entry Career, Garage;
        internal UndergroundSave Open()
        {
            return new UndergroundSave(Career.Data, Garage == null ? null : Garage.Data);
        }
        public override string ToString() { return Name; }
    }

    internal SavePackage(string path)
    {
        PathName = Path.GetFullPath(path);
        Original=ReadLimited(PathName);
        if (UndergroundSave.Recognizes(Original))
        {
            string folder = Path.GetDirectoryName(PathName);
            string name=Path.GetFileName(PathName);
            string companion=Directory.EnumerateFiles(folder).FirstOrDefault(file=>
                string.Equals(Path.GetFileName(file),"GARAGE.DAT",StringComparison.OrdinalIgnoreCase));
            companionPath=companion;
            if(companion==null)
                Profiles.Add(new Profile { Name=name,Career=new Entry{Data=Original} });
            else
            {
                IsPaired=true;
                string prefix="NFS Underground 2/"+name+"/";
                var career=new Entry{Name=prefix+name,Data=Original,Modified=File.GetLastWriteTime(PathName)};
                byte[] data=new FileInfo(companion).Length==UndergroundSave.GarageSize?File.ReadAllBytes(companion):null;
                bool valid=UndergroundSave.GarageMatches(Original,data);
                var garage=valid?new Entry{Name=prefix+"GARAGE.DAT",Data=data,Modified=File.GetLastWriteTime(companion)}:null;
                entries.Add(career);
                if(valid)entries.Add(garage);
                Profiles.Add(new Profile{Name=name,Career=career,Garage=garage,
                    Note=valid?null:"GARAGE.DAT bu kayıtla eşleşmiyor. Düzenlemek için eşleşen iki dosyayı aç."});
            }
            return;
        }

        if (Original.Length < 4 || BitConverter.ToUInt32(Original, 0) != 0x04034b50u)
            throw new InvalidDataException("Underground 2 kariyer kaydı veya yedek ZIP seç.");
        using (var stream = new MemoryStream(Original, false))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            long total = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in zip.Entries)
            {
                total += file.Length;
                if (entries.Count >= 2048 || file.Length > Limit || total > Limit || !names.Add(file.FullName))
                    throw new InvalidDataException("ZIP sınırı aşıldı veya arşivde çakışan dosya adları var.");
                byte[] bytes = new byte[(int)file.Length];
                using (var input = file.Open())
                {
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int count = input.Read(bytes, read, bytes.Length - read);
                        if (count == 0) throw new InvalidDataException("ZIP girdisi eksik.");
                        read += count;
                    }
                    if (input.ReadByte() != -1) throw new InvalidDataException("ZIP girdisi beklenen boyutu aşıyor.");
                }
                entries.Add(new Entry { Name = file.FullName, Data = bytes, Modified = file.LastWriteTime, Attributes = file.ExternalAttributes });
            }
        }

        foreach (var entry in entries.Where(item => UndergroundSave.Recognizes(item.Data)))
        {
            int slash = entry.Name.LastIndexOf('/');
            if (slash < 1) continue;
            string prefix = entry.Name.Substring(0, slash);
            string name = entry.Name.Substring(slash + 1);
            if (!string.Equals(prefix.Substring(prefix.LastIndexOf('/') + 1), name, StringComparison.OrdinalIgnoreCase)) continue;
            var garage = entries.FirstOrDefault(item => string.Equals(item.Name, prefix + "/GARAGE.DAT", StringComparison.OrdinalIgnoreCase));
            bool valid = garage != null && UndergroundSave.GarageMatches(entry.Data, garage.Data);
            Profiles.Add(new Profile { Name = prefix, Career = entry, Garage = valid ? garage : null,
                Note = garage != null && !valid ? "Eşleşmeyen GARAGE.DAT bulundu. Bu profilde düzenleme kapalı." : null });
        }
        if (Profiles.Count == 0) throw new InvalidDataException("ZIP içinde Underground 2 kariyer profili bulunamadı.");
    }

    internal byte[] Build(Profile profile, UndergroundSave save)
    {
        if(profile==null||!Profiles.Contains(profile)||save==null)
            throw new InvalidDataException("Dışa aktarmak için açık paketin bir profilini seç.");
        if (profile.Note != null) throw new InvalidDataException(profile.Note);
        if((profile.Garage!=null)!=(save.Garage!=null))
            throw new InvalidDataException("Düzenlenen kaydın garaj dosyası açık profille eşleşmiyor.");
        save.Finish();
        if (!ExportsZip) return (byte[])save.Career.Clone();

        string oldPrefix = profile.Career.Name.Substring(0, profile.Career.Name.LastIndexOf('/')) + "/";
        string newPrefix = oldPrefix;
        bool renamed = save.Driver != profile.Open().Driver;
        if (renamed)
        {
            if (IsPaired)
            {
                string name=save.Driver;
                string stem=name.Split('.')[0];
                string[] reserved={"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
                    "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"};
                if(string.IsNullOrWhiteSpace(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                    name.TrimEnd(' ','.')!=name||reserved.Contains(stem,StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("Yeni profil adı Windows’ta dosya adı olarak kullanılamıyor.");
            }
            else if (save.Driver.Length > 7 || !save.Driver.All(c => c >= 'A' && c <= 'Z' ||
                c >= 'a' && c <= 'z' || c >= '0' && c <= '9'))
                throw new InvalidDataException("Web profili adı 1–7 ASCII harf veya rakam olmalı.");
            string parent = oldPrefix.TrimEnd('/');
            newPrefix = parent.Substring(0, parent.LastIndexOf('/') + 1) + save.Driver + "/";
        }
        using (var output = new MemoryStream())
        {
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in entries)
                {
                    string name = entry.Name;
                    if (renamed && name.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
                        name = newPrefix + (entry == profile.Career ? save.Driver : name.Substring(oldPrefix.Length));
                    if (!names.Add(name)) throw new InvalidDataException("Bu profil adı ZIP içinde zaten kullanılıyor.");
                    var dest = zip.CreateEntry(name, CompressionLevel.Optimal);
                    dest.LastWriteTime = entry.Modified.Year<1980?new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero):
                        entry.Modified.Year>2107?new DateTimeOffset(2107,12,31,23,59,58,TimeSpan.Zero):entry.Modified;
                    dest.ExternalAttributes = entry.Attributes;
                    byte[] bytes = entry == profile.Career ? save.Career : entry == profile.Garage ? save.Garage : entry.Data;
                    using (var stream = dest.Open()) stream.Write(bytes, 0, bytes.Length);
                }
            }
            return output.ToArray();
        }
    }

    private static byte[] ReadLimited(string path)
    {
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        {
            long length=stream.Length;
            if(length>Limit)throw new InvalidDataException("Dosya 64 MB sınırını aşıyor.");
            var data=new byte[(int)length];
            int at=0;
            while(at<data.Length)
            {
                int read=stream.Read(data,at,data.Length-at);
                if(read==0)throw new SaveChangedException();
                at+=read;
            }
            if(stream.ReadByte()!=-1)throw new SaveChangedException();
            return data;
        }
    }

    private byte[] ReadUnchanged()
    {
        if(!File.Exists(PathName)||new FileInfo(PathName).Length!=Original.Length)throw new SaveChangedException();
        byte[] current=ReadLimited(PathName);
        if(!current.SequenceEqual(Original))throw new SaveChangedException();
        return current;
    }

    internal void EnsureExportDestination(string destination)
    {
        string full=Path.GetFullPath(destination);
        if(string.Equals(full,PathName,StringComparison.OrdinalIgnoreCase)||
            companionPath!=null&&string.Equals(full,companionPath,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Kopyayı açık kayıt ve GARAGE.DAT dışında bir dosyaya aktar.");
    }

    internal string CreateBackup()
    {
        if(IsPaired)throw new IOException("Kariyer ve garajı birlikte ZIP olarak dışa aktar.");
        var current=ReadUnchanged();
        string path=BackupPath();
        string temporary=path+".tmp";
        try
        {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                stream.Write(current,0,current.Length);
                stream.Flush(true);
            }
            File.Move(temporary,path);
            return path;
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }

    private string BackupPath()
    {
        return PathName+".pursuit-"+Guid.NewGuid().ToString("N").Substring(0,12)+".bak";
    }

    internal string ReplaceWithBackup(byte[] updated)
    {
        if(IsPaired) throw new IOException("Birlikte açılan kayıt ve garajı ZIP olarak dışa aktar.");
        string path = PathName;
        ReadUnchanged();
        string backup=BackupPath();
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(updated, 0, updated.Length);
                stream.Flush(true);
            }
            ReadUnchanged();
            File.Replace(temporary, path, backup);
            return backup;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
