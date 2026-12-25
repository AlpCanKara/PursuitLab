using System;
using System.IO;
using System.Linq;
using System.Text;

// Profile name and per-car pursuit counters. Layout facts come from the reference
// project's documentation (sprintstate/nfs-mw-save-editor, docs/PROFILE_REVERSE_NOTES.md)
// and were checked against nine real saves; the code here is written independently.
//
//   0x5A31..0x5A54  profile alias: 36-byte buffer, single-byte ASCII, null-terminated,
//                   zero-padded. The next structure starts at 0x5A55 (03 CD CD CD).
//   pursuit slot +0x14 / +0x16  u16 escapes / u16 busts for that career car
//                   (the in-game totals are sums over the slots).
//
// Every edit validates the source first and rewrites the checksums afterwards, the
// same contract as SaveMoney.Edit.
internal static class SaveProfile
{
    internal const int AliasOffset = 0x5A31;
    internal const int AliasSize = 36;
    internal const int AliasMaxLength = AliasSize - 1;   // keep room for the terminator

    internal static string ReadAlias(byte[] save)
    {
        int end = Array.IndexOf(save, (byte)0, AliasOffset, AliasSize);
        int length = end < 0 ? AliasSize : end - AliasOffset;
        return Encoding.ASCII.GetString(save, AliasOffset, length);
    }

    // Null when the name can be stored; otherwise the reason, ready to show.
    internal static string AliasProblem(string alias)
    {
        if (string.IsNullOrEmpty(alias)) return "Profil adı boş olamaz.";
        if (alias.Length > AliasMaxLength) return "Profil adı en fazla " + AliasMaxLength + " karakter olabilir.";
        if (alias.Any(c => c < 0x20 || c > 0x7E))
            return "Oyun yalnızca İngilizce harf, rakam ve işaretleri saklar (ş, ğ, ı, ö, ü, ç olmaz).";
        return null;
    }

    internal static byte[] SetAlias(byte[] original, string alias)
    {
        string problem = AliasProblem(alias);
        if (problem != null) throw new InvalidDataException(problem);
        SaveMoney.Read(original);
        var bytes = (byte[])original.Clone();
        Array.Clear(bytes, AliasOffset, AliasSize);
        var text = Encoding.ASCII.GetBytes(alias);
        Buffer.BlockCopy(text, 0, bytes, AliasOffset, text.Length);
        SaveMoney.RefreshIntegrity(bytes);
        return bytes;
    }

    internal static byte[] SetPursuitCounts(byte[] original, int slot, int escapes, int busts)
    {
        if (escapes < 0 || escapes > ushort.MaxValue || busts < 0 || busts > ushort.MaxValue)
            throw new InvalidDataException("Kaçış ve yakalanma 0 ile " + ushort.MaxValue.ToString("N0") + " arasında olmalı.");
        SaveMoney.Read(original);
        var bytes = (byte[])original.Clone();
        var targets = SaveMoney.GarageSlots(bytes).Where(at => bytes[at] == slot).ToArray();
        if (targets.Length != 1) throw new InvalidDataException("Düzenlenecek kariyer aracı bulunamadı.");
        Buffer.BlockCopy(BitConverter.GetBytes((ushort)escapes), 0, bytes, targets[0] + 0x14, 2);
        Buffer.BlockCopy(BitConverter.GetBytes((ushort)busts), 0, bytes, targets[0] + 0x16, 2);
        SaveMoney.RefreshIntegrity(bytes);
        return bytes;
    }
}
