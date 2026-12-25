using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

internal static class SaveMoney
{
    // NFS Most Wanted 2005 PC v1.3 binary layout.
    internal const int Size = 0xF86C;
    private const int BalanceOffset = 0x4039;
    private const int DigestOffset = Size - 16;
    private const uint Marker20CM = 0x4D433032u;
    private const uint MarkerMC02 = 0x3230434Du;
    internal const int GarageCapacity = 25;
    private const int GarageStart = 0xE2ED;
    private const int GarageStride = 0x38;
    internal const int JunkmanCapacity = 63;
    private const int JunkmanStart = 0x5739;
    private const int JunkmanStride = 12;

    internal static uint Read(byte[] bytes)
    {
        if (bytes.Length != Size || BitConverter.ToInt32(bytes, 4) != Size)
            throw new InvalidDataException("Kayıt, desteklenen NFS MW 2005 PC v1.3 biçimiyle eşleşmiyor.");
        uint header = BitConverter.ToUInt32(bytes, 0);
        if (!RecognizesHeader(header))
            throw new InvalidDataException("Kayıt başlığı tanınmadı.");
        bool insertLowByte = header == Marker20CM;
        if (!Digest(bytes).SequenceEqual(bytes.Skip(DigestOffset)) ||
            BitConverter.ToUInt32(bytes, 0x10) != Crc(bytes, 0x1C, 0x24, insertLowByte) ||
            BitConverter.ToUInt32(bytes, 0x14) != Crc(bytes, 0x24, Size, insertLowByte) ||
            BitConverter.ToUInt32(bytes, 0x18) != Crc(bytes, 0, 0x18, insertLowByte))
            throw new InvalidDataException("Kayıt bütünlük kontrolünü geçemedi.");
        return BitConverter.ToUInt32(bytes, BalanceOffset);
    }

    internal static bool[] InspectIntegrity(byte[] bytes)
    {
        if (bytes.Length != Size || BitConverter.ToInt32(bytes, 4) != Size ||
            !RecognizesHeader(BitConverter.ToUInt32(bytes, 0)))
            throw new InvalidDataException("Dosya boyutu veya başlığı desteklenmiyor. Otomatik checksum onarımı yapılamaz.");
        bool insertLowByte = BitConverter.ToUInt32(bytes, 0) == Marker20CM;
        return new[] { Digest(bytes).SequenceEqual(bytes.Skip(DigestOffset)),
            BitConverter.ToUInt32(bytes, 0x10) == Crc(bytes, 0x1C, 0x24, insertLowByte),
            BitConverter.ToUInt32(bytes, 0x14) == Crc(bytes, 0x24, Size, insertLowByte),
            BitConverter.ToUInt32(bytes, 0x18) == Crc(bytes, 0, 0x18, insertLowByte) };
    }

    internal static bool RecognizesHeader(uint header) { return header == Marker20CM || header == MarkerMC02; }

    internal static byte[] Edit(byte[] original, uint value, int junkmanPerType = 0, bool resetHeat = false,
        int? heatLevel = null, bool clearStrikes = false, int? garageSlot = null,
        uint? bounty = null, int markerType = 0, int markerCount = 0)
    {
        Read(original);
        byte[] bytes = (byte[])original.Clone();
        Write(bytes, BalanceOffset, value);
        if (junkmanPerType != 0 || markerCount != 0)
            AddMarkers(bytes, junkmanPerType, markerType, markerCount);
        if (resetHeat || heatLevel.HasValue || clearStrikes || bounty.HasValue)
        {
            if (heatLevel.HasValue && (heatLevel.Value < 1 || heatLevel.Value > MaxHeat(bytes[0x4038])))
                throw new InvalidDataException("Bu kariyer sırası seçilen Heat seviyesini desteklemiyor.");
            var targets = GarageSlots(bytes).Where(offset => !garageSlot.HasValue || bytes[offset] == garageSlot.Value).ToArray();
            if (targets.Length == 0) throw new InvalidDataException("Düzenlenecek kariyer aracı bulunamadı.");
            if (bounty.HasValue && targets.Length != 1) throw new InvalidDataException("Aranma puanı için tek bir araç seç.");
            foreach (int offset in targets)
            {
                if (resetHeat) Array.Clear(bytes, offset + 0x0C, 4);
                if (heatLevel.HasValue)
                    Buffer.BlockCopy(BitConverter.GetBytes((float)heatLevel.Value), 0, bytes, offset + 0x0C, 4);
                if (clearStrikes && bytes[offset + 4] == 0) bytes[offset + 3] = 0;
                if (bounty.HasValue) Write(bytes, offset + 0x10, bounty.Value);
            }
        }
        RefreshIntegrity(bytes);
        return bytes;
    }

    internal static void RefreshIntegrity(byte[] bytes)
    {
        bool insertLowByte = BitConverter.ToUInt32(bytes, 0) == Marker20CM;
        Buffer.BlockCopy(Digest(bytes), 0, bytes, DigestOffset, 16);
        Write(bytes, 0x10, Crc(bytes, 0x1C, 0x24, insertLowByte));
        Write(bytes, 0x14, Crc(bytes, 0x24, Size, insertLowByte));
        Write(bytes, 0x18, Crc(bytes, 0, 0x18, insertLowByte));
        Read(bytes);
    }

    private static void AddMarkers(byte[] bytes, int perType, int markerType, int markerCount)
    {
        const int types = 7;
        if (perType < 0 || perType > 9) throw new ArgumentOutOfRangeException("perType");
        if (markerCount < 0 || markerCount > JunkmanCapacity ||
            (markerCount != 0 && !((markerType >= 1 && markerType <= 17) || markerType == 20 || markerType == 21)))
            throw new InvalidDataException("Seçilen ödül veya hak adedi geçersiz.");
        var free = FreeMarkers(bytes).ToArray();
        if (free.Length < types * perType + markerCount)
            throw new InvalidDataException("Junkman envanterinde " + free.Length + " boş yuva var. Daha az hak ekle.");

        int next = 0;
        for (int type = 1; type <= types; type++)
        {
            for (int item = 0; item < perType; item++, next++)
            {
                int offset = free[next];
                bytes[offset] = (byte)type;
                bytes[offset + 8] = 1;
            }
        }
        for (int item = 0; item < markerCount; item++, next++)
        {
            bytes[free[next]] = (byte)markerType;
            bytes[free[next] + 8] = 1;
        }
    }

    internal static int MarkerCount(byte[] bytes, int type)
    {
        int owned = 0;
        for (int slot = 0; slot < JunkmanCapacity; slot++)
        {
            int offset = JunkmanStart + slot * JunkmanStride;
            if (bytes[offset] == type && bytes[offset + 8] == 1) owned++;
        }
        return owned;
    }

    internal static IEnumerable<int> FreeMarkers(byte[] bytes)
    {
        for (int slot = 0; slot < JunkmanCapacity; slot++)
        {
            int offset = JunkmanStart + slot * JunkmanStride;
            if (Enumerable.Range(offset, JunkmanStride).All(i => bytes[i] == 0)) yield return offset;
        }
    }

    internal static IEnumerable<int> GarageSlots(byte[] bytes)
    {
        for (int slot = 0; slot < GarageCapacity; slot++)
        {
            int offset = GarageStart + slot * GarageStride;
            if (bytes[offset] == 0xFF) continue;
            if (bytes[offset] != slot || bytes[offset + 1] != 0xCD ||
                bytes[offset + 7] != 0 || bytes[offset + 8] != 0 || bytes[offset + 9] != 0 ||
                bytes[offset + 10] != 0xCD || bytes[offset + 11] != 0xCD)
                throw new InvalidDataException("Garaj kaydı doğrulanamadı.");
            yield return offset;
        }
    }

    internal static int? ActiveGarageSlot(byte[] bytes, int[] occupied)
    {
        int row = bytes[0x4034] - 81;
        if (row < 0 || row >= 119) return null;
        int offset = 0x6219 + row * 0x14;
        int flags = BitConverter.ToUInt16(bytes, offset + 0x0C);
        int slot = bytes[offset + 0x11];
        if (BitConverter.ToUInt32(bytes, offset) != bytes[0x4034] ||
            bytes[offset + 0x12] != 0xCD || bytes[offset + 0x13] != 0xCD ||
            (flags != 0x02 && flags != 0x42) || !occupied.Any(at => bytes[at] == slot)) return null;
        return slot;
    }

    internal static int MaxHeat(int rank)
    {
        if (rank < 1 || rank > 15) return 1;
        if (rank <= 4) return 5;
        if (rank <= 8) return 4;
        return rank <= 12 ? 3 : 2;
    }

    private static byte[] Digest(byte[] bytes)
    {
        using (var md5 = MD5.Create()) return md5.ComputeHash(bytes, 0x34, DigestOffset - 0x34);
    }

    private static void Write(byte[] bytes, int offset, uint value)
    {
        Buffer.BlockCopy(BitConverter.GetBytes(value), 0, bytes, offset, 4);
    }

    private static uint Crc(byte[] bytes, int start, int end, bool insertLowByte)
    {
        uint seed = (uint)bytes[start] << 24 | (uint)bytes[start + 1] << 16 |
                    (uint)bytes[start + 2] << 8 | bytes[start + 3];
        uint crc = ~seed;
        for (int i = start + 4; i < end; i++)
        {
            if (!insertLowByte) crc ^= (uint)bytes[i] << 24;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 0x80000000u) == 0 ? crc << 1 : (crc << 1) ^ 0x04C11DB7u;
            if (insertLowByte) crc ^= bytes[i];
        }
        return ~crc;
    }
}
