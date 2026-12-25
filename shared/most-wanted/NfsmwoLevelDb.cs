using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Read Chromium's LevelDB files without opening or modifying the database.
internal static class LevelData
{
    private sealed class Reader
    {
        public readonly byte[] Data;
        public int At;
        public readonly int End;
        public Reader(byte[] data, int at, int end) { Data = data; At = at; End = end; }
        public byte Byte() { if (At >= End) throw new InvalidDataException(); return Data[At++]; }
        public ulong Number()
        {
            ulong value = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                byte b = Byte();
                value |= (ulong)(b & 127) << shift;
                if ((b & 128) == 0) return value;
            }
            throw new InvalidDataException();
        }
        public int Length() { return checked((int)Number()); }
        public byte[] Take(int length)
        {
            if (length < 0 || length > End - At) throw new InvalidDataException();
            byte[] result = new byte[length];
            Buffer.BlockCopy(Data, At, result, 0, length);
            At += length;
            return result;
        }
        public byte[] Slice() { return Take(Length()); }
    }

    private sealed class Item { public ulong Sequence; public byte[] Value; }

    internal static Dictionary<string, byte[]> Read(string path)
    {
        var records = new Dictionary<string, Item>(StringComparer.Ordinal);
        string manifest = Encoding.ASCII.GetString(ReadShared(Path.Combine(path, "CURRENT"))).Trim();
        if (!manifest.StartsWith("MANIFEST-", StringComparison.Ordinal) || manifest != Path.GetFileName(manifest))
            throw new InvalidDataException();

        var tables = new HashSet<ulong>();
        ulong logNumber = 0, previousLog = 0;
        foreach (byte[] edit in LogRecords(ReadShared(Path.Combine(path, manifest))))
        {
            var reader = new Reader(edit, 0, edit.Length);
            while (reader.At < reader.End)
            {
                switch (reader.Number())
                {
                    case 1: reader.Slice(); break;
                    case 2: logNumber = reader.Number(); break;
                    case 3:
                    case 4: reader.Number(); break;
                    case 5: reader.Number(); reader.Slice(); break;
                    case 6: reader.Number(); tables.Remove(reader.Number()); break;
                    case 7:
                        reader.Number(); tables.Add(reader.Number()); reader.Number();
                        reader.Slice(); reader.Slice(); break;
                    case 9: previousLog = reader.Number(); break;
                    default: throw new InvalidDataException("Tanınmayan tarayıcı veritabanı biçimi.");
                }
            }
        }

        foreach (ulong table in tables)
        {
            string file = Path.Combine(path, table.ToString("D6") + ".ldb");
            if (!File.Exists(file)) file = Path.ChangeExtension(file, ".sst");
            byte[] bytes = ReadShared(file);
            if (bytes.Length < 48 || BitConverter.ToUInt64(bytes, bytes.Length - 8) != 0xdb4775248b80fb57UL)
                throw new InvalidDataException();
            var footer = new Reader(bytes, bytes.Length - 48, bytes.Length - 8);
            footer.Number(); footer.Number(); // Metaindex handle.
            byte[] index = ReadBlock(bytes, footer);
            foreach (var pointer in Entries(index))
            {
                byte[] block = ReadBlock(bytes, new Reader(pointer.Value, 0, pointer.Value.Length));
                foreach (var pair in Entries(block))
                {
                    if (pair.Key.Length < 8) throw new InvalidDataException();
                    int keySize = pair.Key.Length - 8;
                    ulong tag = BitConverter.ToUInt64(pair.Key, keySize);
                    Put(records, Encoding.UTF8.GetString(pair.Key, 0, keySize), tag >> 8,
                        (tag & 255) == 1 ? pair.Value : null);
                }
            }
        }

        foreach (string log in Directory.GetFiles(path, "*.log"))
        {
            ulong number;
            if (!ulong.TryParse(Path.GetFileNameWithoutExtension(log), out number)) continue;
            if (number < logNumber && number != previousLog) continue;
            foreach (byte[] batch in LogRecords(ReadShared(log)))
            {
                if (batch.Length < 12) throw new InvalidDataException();
                ulong sequence = BitConverter.ToUInt64(batch, 0);
                uint count = BitConverter.ToUInt32(batch, 8);
                var reader = new Reader(batch, 12, batch.Length);
                for (uint i = 0; i < count; i++)
                {
                    byte type = reader.Byte();
                    if (type > 1) throw new InvalidDataException();
                    string key = Encoding.UTF8.GetString(reader.Slice());
                    Put(records, key, sequence + i, type == 1 ? reader.Slice() : null);
                }
            }
        }

        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var record in records)
            if (record.Value.Value != null) result.Add(record.Key, record.Value.Value);
        return result;
    }

    private static void Put(Dictionary<string, Item> records, string key, ulong sequence, byte[] value)
    {
        Item old;
        if (!records.TryGetValue(key, out old) || sequence > old.Sequence)
            records[key] = new Item { Sequence = sequence, Value = value };
    }

    internal static byte[] ReadShared(string path)
    {
        using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var bytes = new MemoryStream())
        {
            source.CopyTo(bytes);
            return bytes.ToArray();
        }
    }

    private static IEnumerable<byte[]> LogRecords(byte[] data)
    {
        const int block = 32768;
        using (var fragments = new MemoryStream())
        {
            for (int at = 0; at + 7 <= data.Length;)
            {
                int left = block - at % block;
                if (left < 7) { at += left; continue; }
                int length = BitConverter.ToUInt16(data, at + 4);
                byte type = data[at + 6];
                if (type == 0 && length == 0) { at += left; continue; }
                if (length > left - 7 || length > data.Length - at - 7) yield break;
                if (type == 1) yield return new Reader(data, at + 7, at + 7 + length).Take(length);
                if (type == 2) fragments.SetLength(0);
                if (type >= 2 && type <= 4) fragments.Write(data, at + 7, length);
                if (type == 4) { yield return fragments.ToArray(); fragments.SetLength(0); }
                at += 7 + length;
            }
        }
    }

    private static byte[] ReadBlock(byte[] table, Reader handle)
    {
        int offset = handle.Length(), size = handle.Length();
        if (size > table.Length - offset - 5) throw new InvalidDataException();
        var reader = new Reader(table, offset, offset + size);
        byte compression = table[offset + size];
        if (compression == 0) return reader.Take(size);
        if (compression != 1) throw new InvalidDataException("Tanınmayan tarayıcı sıkıştırması.");
        return Snappy(reader);
    }

    private static byte[] Snappy(Reader source)
    {
        int length = source.Length();
        if (length > 64 * 1024 * 1024) throw new InvalidDataException();
        byte[] output = new byte[length];
        int at = 0;
        while (source.At < source.End)
        {
            byte tag = source.Byte();
            int kind = tag & 3, count = tag >> 2;
            if (kind == 0)
            {
                if (count >= 60) count = ReadLittle(source, count - 59);
                count = checked(count + 1);
                if (count > output.Length - at) throw new InvalidDataException();
                byte[] literal = source.Take(count);
                Buffer.BlockCopy(literal, 0, output, at, count);
                at += count;
                continue;
            }
            int distance;
            if (kind == 1)
            {
                count = 4 + (count & 7);
                distance = ((tag & 224) << 3) | source.Byte();
            }
            else
            {
                count++;
                distance = ReadLittle(source, kind == 2 ? 2 : 4);
            }
            if (distance <= 0 || distance > at || count > output.Length - at) throw new InvalidDataException();
            for (int i = 0; i < count; i++, at++) output[at] = output[at - distance];
        }
        if (at != output.Length) throw new InvalidDataException();
        return output;
    }

    private static int ReadLittle(Reader source, int count)
    {
        uint value = 0;
        for (int i = 0; i < count; i++) value |= (uint)source.Byte() << (8 * i);
        return checked((int)value);
    }

    private static IEnumerable<KeyValuePair<byte[], byte[]>> Entries(byte[] block)
    {
        if (block.Length < 4) throw new InvalidDataException();
        int restarts = BitConverter.ToInt32(block, block.Length - 4);
        if (restarts < 0 || restarts > (block.Length - 4) / 4) throw new InvalidDataException();
        var reader = new Reader(block, 0, block.Length - 4 - 4 * restarts);
        byte[] previous = new byte[0];
        while (reader.At < reader.End)
        {
            int shared = reader.Length(), suffix = reader.Length(), valueLength = reader.Length();
            if (shared > previous.Length || suffix > reader.End - reader.At) throw new InvalidDataException();
            byte[] key = new byte[checked(shared + suffix)];
            Buffer.BlockCopy(previous, 0, key, 0, shared);
            Buffer.BlockCopy(reader.Take(suffix), 0, key, shared, suffix);
            yield return new KeyValuePair<byte[], byte[]>(key, reader.Take(valueLength));
            previous = key;
        }
    }
}
