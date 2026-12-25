using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class SaveRecord
{
    public string Name, Mode, Account, Browser, FilePath, BackupIdentity;
    public DateTime Modified;
}

internal sealed class SaveChangedException : IOException
{
    internal SaveChangedException() : base("Açık dosya diskte değişti.") {}
}

internal static class SaveFileUpdate
{
    internal static void WriteCopy(string path,byte[] bytes)
    {
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                stream.Write(bytes,0,bytes.Length);
                stream.Flush(true);
            }
            if(File.Exists(path))File.Replace(temporary,path,null);
            else File.Move(temporary,path);
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }

    public static void Apply(string path, byte[] original, byte[] edited)
    {
        if (original.Length != edited.Length)
            throw new IOException("Düzenlenen kayıt orijinalle aynı boyutta olmalı.");

        string temporary = Path.Combine(Path.GetDirectoryName(path), ".nfsmwo-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(edited, 0, edited.Length);
                stream.Flush(true);
            }

            // Check that the browser has released its handle before replacing the file.
            byte[] current;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                using (var snapshot = new MemoryStream())
                {
                    stream.CopyTo(snapshot);
                    current = snapshot.ToArray();
                }
            }
            catch (IOException error)
            {
                throw new IOException("Kayıt açılamadı. Oyunda ana menüye dönüp tekrar dene.", error);
            }
            if (!current.SequenceEqual(original))
                throw new SaveChangedException();

            try { File.Replace(temporary, path, null); }
            catch (IOException error)
            {
                throw new IOException("Kayıt değiştirilemedi. Oyunda ana menüye dönüp tekrar dene.", error);
            }
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

internal sealed class SaveScan
{
    public readonly List<SaveRecord> Records = new List<SaveRecord>();
    // The game's own files the browser version keeps next to the saves.
    public readonly List<string> GameFiles = new List<string>();
    public int Unreadable;

    public static SaveScan Run(string selectedProfile)
    {
        var result = new SaveScan();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (selectedProfile != null)
            result.ReadProfile(selectedProfile, "Seçilen profil");
        else
        {
            result.ReadBrowser(Path.Combine(local, @"Google\Chrome\User Data"), "Chrome");
            result.ReadBrowser(Path.Combine(local, @"Microsoft\Edge\User Data"), "Edge");
        }
        return result;
    }

    private void ReadBrowser(string userData, string name)
    {
        if (!Directory.Exists(userData)) return;
        try
        {
            foreach (string profile in Directory.GetDirectories(userData))
                ReadProfile(profile, name);
        }
        catch (IOException) { Unreadable++; }
        catch (UnauthorizedAccessException) { Unreadable++; }
    }

    private void ReadProfile(string profile, string browser)
    {
        foreach (string name in new[] { "File System", "WebStorage" })
            FindDatabases(Path.Combine(profile, name), 4, browser + " / " + Path.GetFileName(profile), profile);
    }

    private void FindDatabases(string directory, int depth, string profile, string profilePath)
    {
        if (!Directory.Exists(directory)) return;
        try
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return;
            string index = Path.Combine(directory, "Paths");
            if (File.Exists(Path.Combine(index, "CURRENT")))
            {
                ReadIndex(directory, index, profile, profilePath);
                return;
            }
            if (depth == 0) return;
            foreach (string child in Directory.GetDirectories(directory))
                FindDatabases(child, depth - 1, profile, profilePath);
        }
        catch (IOException) { Unreadable++; }
        catch (UnauthorizedAccessException) { Unreadable++; }
        catch (InvalidDataException) { Unreadable++; }
        catch (OverflowException) { Unreadable++; }
    }

    private sealed class FileEntry
    {
        public long Parent;
        public string Name, DataPath;
    }

    private static readonly Regex SavePath = new Regex(
        @"^mw/dosdevices/c:/users/[^/]+/Documents/(?:(?:Most Wanted Online/Saves/(?<account>[^/]+)/(?<mode>offline|online)/)?NFS Most Wanted)/(?:(?<folder>[^/]+)/)?(?<name>[^/]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BackingPath = new Regex(@"^[0-9]+[\\/][0-9]+$");

    private void ReadIndex(string directory, string index, string profile, string profilePath)
    {
        var entries = new Dictionary<long, FileEntry>();
        foreach (var pair in LevelData.Read(index))
        {
            long id;
            if (!long.TryParse(pair.Key, out id) || id == 0) continue;
            byte[] bytes = pair.Value;
            if (bytes.Length < 28 || BitConverter.ToInt32(bytes, 0) != bytes.Length - 4)
                throw new InvalidDataException();
            int offset = 12;
            var item = new FileEntry { Parent = BitConverter.ToInt64(bytes, 4) };
            item.DataPath = PickleString(bytes, ref offset);
            item.Name = PickleString(bytes, ref offset);
            entries.Add(id, item);
        }

        foreach (var item in entries.Values)
        {
            if (item.DataPath.Length == 0 || !BackingPath.IsMatch(item.DataPath)) continue;
            if (item.Name.StartsWith(".") || item.Name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) continue;
            var parts = new List<string> { item.Name };
            var parentId = item.Parent;
            while (parentId != 0 && parts.Count <= 24)
            {
                FileEntry parent;
                if (!entries.TryGetValue(parentId, out parent) || parent.DataPath.Length != 0) break;
                parts.Add(parent.Name);
                parentId = parent.Parent;
            }
            if (parentId != 0) continue;
            parts.Reverse();
            if (parts.Count > 1 && parts[parts.Count - 2] == "ServerResourceCache")
            {
                GameFiles.Add(Path.Combine(directory, item.DataPath));
                continue;
            }
            var match = SavePath.Match(string.Join("/", parts));
            if (!match.Success) continue;
            var folder = match.Groups["folder"].Value;
            var name = match.Groups["name"].Value;
            if (folder.Length != 0 && !string.Equals(folder, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (folder.Length == 0 && Path.HasExtension(name)) continue;

            var info = new FileInfo(Path.Combine(directory, item.DataPath));
            if (!info.Exists || info.Length == 0) continue;
            var mode = match.Groups["mode"].Value.ToLowerInvariant();
            Records.Add(new SaveRecord {
                Name = name, Account = match.Groups["account"].Value, Browser = profile,
                Mode = mode == "online" ? "Çevrimiçi" : mode == "offline" ? "Tek oyunculu" : "Yerel",
                Modified = info.LastWriteTime, FilePath = info.FullName,
                BackupIdentity = Path.GetFullPath(profilePath).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant() + "\n" + string.Join("/", parts)
            });
        }
    }

    private static string PickleString(byte[] bytes, ref int offset)
    {
        if (offset > bytes.Length - 4) throw new InvalidDataException();
        int length = BitConverter.ToInt32(bytes, offset);
        offset += 4;
        if (length < 0 || length > bytes.Length - offset) throw new InvalidDataException();
        string text = Encoding.UTF8.GetString(bytes, offset, length);
        offset += (length + 3) & ~3;
        return text;
    }
}

