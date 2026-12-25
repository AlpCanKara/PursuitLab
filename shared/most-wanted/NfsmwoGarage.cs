using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal static class GarageData
{
    internal const int RegistryStart = 0x6219, RegistrySize = 0x14, RegistryCount = 119;
    internal const int PartsStart = 0x9CCD, PartsSize = 0x198, FirstPartsSlot = 31;
    internal const int CareerStart = 0xE2ED, CareerSize = 0x38;
    internal const int UpgradeStart = 0x118, MaskOffset = 0x134, PartsMarker = 0x194;
    internal static readonly string[] PartNames = {
        "Lastik", "Fren", "Süspansiyon", "Şanzıman", "Motor", "Turbo", "NOS"
    };

    private sealed class Model
    {
        internal string Name, Caps;
        internal byte[] Signature;
    }

    // PC v1.3 model signatures and upgrade ladders. Unknown models remain read-only.
    private static readonly Model[] Models = {
        Car("6A1CB6A46A1CB6A4", "Aston Martin DB9", "2323323"),
        Car("7BC1727BE514C4D5", "Audi A3 Quattro", "3434433"),
        Car("7B4BF6F8BF427E9B", "Audi A4 Quattro", "3434433"),
        Car("C88B3A19C88B3A19", "Audi TT Quattro", "3434433"),
        Car("4E4ACC23B35F084E", "BMW M3 GTR", "0000003"),
        Car("4E4ACC23F8E0DA39", "BMW M3 GTR (prolog)", "0000003"),
        Car("A6FEC2813F0888CD", "BMW M3 Street Version", "0000003"),
        Car("206518DF206518DF", "Cadillac CTS", "3434433"),
        Car("1945949019459490", "Chevrolet Camaro SS", "0000003"),
        Car("9540785A9540785A", "Chevrolet Cobalt SS", "3434433"),
        Car("CF82E522E48C1146", "Corvette C6", "2212213"),
        Car("9E5765019E576501", "Corvette C6.R", "0000003"),
        Car("08D4BE6E08D4BE6E", "Dodge Viper SRT10", "2212213"),
        Car("117AEEA6117AEEA6", "Fiat Punto", "3434433"),
        Car("EAA5C042EAA5C042", "Ford GT", "1111113"),
        Car("4DFD939B4DFD939B", "Ford Mustang GT", "2323323"),
        Car("0BC42C7B0BC42C7B", "Lamborghini Gallardo", "2212213"),
        Car("EB77CDC1EB77CDC1", "Lamborghini Murcielago", "1111113"),
        Car("B02FFF5BB02FFF5B", "Lexus IS300", "3434433"),
        Car("36493D3136493D31", "Lotus Elise", "2323323"),
        Car("33C8098E33C8098E", "Mazda RX-7", "2323323"),
        Car("374433D6374433D6", "Mazda RX-8", "3434433"),
        Car("2FAF77822FAF7782", "Mercedes CLK 500", "2323323"),
        Car("BBB500A8BBB500A8", "Mercedes SL 500", "3434433"),
        Car("A1F94771A1F94771", "Mercedes SL65 AMG", "0000003"),
        Car("BBD92AE3BBD92AE3", "Mercedes SLR McLaren", "1111113"),
        Car("BD0BD7A2BD0BD7A2", "Mitsubishi Eclipse", "3434433"),
        Car("B6FBEECCB6FBEECC", "Mitsubishi Lancer EVO VIII", "2323323"),
        Car("C63D48AAC63D48AA", "Pontiac GTO", "2323323"),
        Car("DAA74D3CDAA74D3C", "Porsche 911 Carrera S", "2323323"),
        Car("6FF43E9B6FF43E9B", "Porsche 911 GT2", "0000000"),
        Car("8D5B7DD28D5B7DD2", "Porsche 911 Turbo S", "2212213"),
        Car("929986C4D43D0667", "Porsche Carrera GT", "1111113"),
        Car("EB5B5541EB5B5541", "Porsche Cayman S", "2323323"),
        Car("EB6718EBEB6718EB", "Renault Clio V6", "3434433"),
        Car("34898C190D563B5F", "Subaru Impreza WRX STI", "2323323"),
        Car("3434F1663434F166", "Toyota Supra", "3434433"),
        Car("534B0579534B0579", "VW Golf GTI", "3434433"),
        Car("A1E1D3D8A1E1D3D8", "Vauxhall Monaro VXR", "2323323")
    };

    private static Model Car(string signature, string name, string caps)
    {
        return new Model { Signature = Hex(signature, 8), Name = name, Caps = caps };
    }

    internal static byte[] Hex(string text, int count)
    {
        string hex = string.Concat((text ?? "").Where(value => !char.IsWhiteSpace(value)));
        if (hex.Length != count * 2) throw new InvalidDataException("Araç şablonundaki veri boyutu tanınmadı.");
        var bytes = new byte[count];
        for (int i = 0; i < count; i++) bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return bytes;
    }

    internal static int[] Rows(byte[] save)
    {
        return Enumerable.Range(0, RegistryCount).Select(row => RegistryStart + RegistrySize * row)
            .TakeWhile(at => save[at + 18] == 0xCD && save[at + 19] == 0xCD).ToArray();
    }

    internal static int PartsOffset(int slot)
    {
        if (slot < FirstPartsSlot) return -1;
        int at = PartsStart + (slot - FirstPartsSlot) * PartsSize;
        return at + PartsSize <= CareerStart ? at : -1;
    }

    internal static bool Match(byte[] save, int at, byte[] expected)
    {
        return at >= 0 && at + expected.Length <= save.Length && expected.SequenceEqual(save.Skip(at).Take(expected.Length));
    }

    internal sealed class Owned
    {
        internal int Row, Parts, Slot;
        internal uint Number;
        internal string Name;
        internal int[] Limits;
        internal bool PinkSlip;
        public override string ToString()
        {
            return Name + (Slot == 255 ? "   ·   Arabalarım" : "   ·   Kariyer yuvası " + (Slot + 1));
        }
    }

    internal static Owned[] OwnedCars(byte[] save)
    {
        var rows = Rows(save);
        var live = rows.Where(row => BitConverter.ToUInt32(save, row) != uint.MaxValue).ToArray();
        var garage = SaveMoney.GarageSlots(save).Select(at => (int)save[at]).ToArray();
        return live.Where(row => {
            int flags = BitConverter.ToUInt16(save, row + 12);
            return (flags == 4 && save[row + 17] == 255) ||
                ((flags == 2 || flags == 66) && garage.Contains((int)save[row + 17]));
        }).Select(row => {
            var model = Models.FirstOrDefault(item => Match(save, row + 4, item.Signature));
            int partsSlot = save[row + 16], offset = PartsOffset(partsSlot);
            bool linked = offset >= 0 && rows.Count(other => save[other + 16] == partsSlot) == 1 &&
                Match(save, offset + PartsMarker, new byte[] { (byte)partsSlot, 0xCD, 0xCD, 0xCD });
            uint number = BitConverter.ToUInt32(save, row);
            return new Owned {
                Row = row, Number = number, Slot = save[row + 17], Parts = linked ? offset : -1,
                PinkSlip = BitConverter.ToUInt16(save, row + 12) == 0x42,
                Name = model == null ? "Araç #" + number : model.Name,
                Limits = model == null ? null : model.Caps.Select(value => value - '0').ToArray()
            };
        }).ToArray();
    }

    internal sealed class Tuning
    {
        internal int Row;
        internal uint Number;
        internal int[] Levels;
        internal int Junkman;
        internal void Apply(byte[] save)
        {
            var car = OwnedCars(save).SingleOrDefault(item => item.Row == Row && item.Number == Number);
            if (car == null || car.Parts < 0 || car.Limits == null)
                throw new InvalidDataException("Aracın parça kaydı doğrulanamadı.");
            for (int part = 0; part < 7; part++)
            {
                if (Levels[part] < 0 || Levels[part] > car.Limits[part] ||
                    (((Junkman >> part) & 1) != 0 && (car.Limits[part] == 0 || (part >= 5 && Levels[part] == 0))))
                    throw new InvalidDataException("Parça seviyesi veya Junkman seçimi bu araca uygun değil.");
                Buffer.BlockCopy(BitConverter.GetBytes(Levels[part]), 0, save, car.Parts + UpgradeStart + 4 * part, 4);
            }
            save[car.Parts + MaskOffset] = (byte)((save[car.Parts + MaskOffset] & 0x80) | Junkman);
        }
    }

    private static bool HasVisualSidecar(byte[] save, Owned car, byte[] signature)
    {
        int next = car.Row + RegistrySize;
        return next < RegistryStart + RegistryCount * RegistrySize &&
            BitConverter.ToUInt32(save, next) == uint.MaxValue &&
            Match(save, next + 4, signature) && save[next + 16] == save[car.Row + 16] + 1;
    }

    internal sealed class VisualParts
    {
        // PC v1.3 primary build fields isolated by single-part save comparisons.
        // One field group per workshop choice. Paired bytes stay together.
        internal static readonly string[] Names = {
            "Gövde kiti", "Jant", "Spoiler", "Tavan", "Kaput", "Vinil",
            "Çıkartmalar", "Cam filmi", "Göstergeler", "Boya"
        };
        private static readonly int[][] Fields = {
            new[] { 0x02e }, new[] { 0x084, 0x085 }, new[] { 0x058, 0x059 },
            new[] { 0x07c }, new[] { 0x07e }, new[] { 0x09a, 0x09b },
            new[] { 0x0a6, 0x0a7, 0x0b6, 0x0b7, 0x0d0, 0x0d1, 0x0d2, 0x0d3, 0x0d4, 0x0d5,
                0x0e0, 0x0e1, 0x0e2, 0x0e3, 0x0e4, 0x0e5, 0x0e6, 0x0e7, 0x0f6, 0x0f7 },
            new[] { 0x106 }, new[] { 0x108, 0x10a, 0x10c, 0x10e }, new[] { 0x098 }
        };
        // The shared visual table is opaque. Never import it from a donor.
        internal const int PaintChoice = 9;
        private const int VisualTable = 0x5577, VisualTableSize = 57 * 8;
        private byte[] paintContext;
        private byte[] signature;
        private uint number;
        private int row;
        private readonly byte[][] values = new byte[Fields.Length][];
        internal string[] ChangedParts
        {
            get { return Names.Where((name, index) => values[index] != null).ToArray(); }
        }

        internal static bool PaintCompatible(byte[] target, byte[] donor)
        {
            return ReferenceEquals(target, donor) ||
                target.Skip(VisualTable).Take(VisualTableSize).SequenceEqual(donor.Skip(VisualTable).Take(VisualTableSize));
        }

        internal static bool Supports(byte[] save, Owned car)
        {
            return car != null && car.Parts >= 0 && car.Limits != null &&
                !HasVisualSidecar(save, car, save.Skip(car.Row + 4).Take(8).ToArray());
        }

        internal static Owned[] Donors(byte[] save, Owned target, byte[] donor)
        {
            if (BitConverter.ToUInt32(save, 0) != BitConverter.ToUInt32(donor, 0))
                return new Owned[0];

            byte[] model = save.Skip(target.Row + 4).Take(8).ToArray();
            return OwnedCars(donor).Where(car => Supports(donor, car) &&
                Match(donor, car.Row + 4, model) &&
                (!ReferenceEquals(save, donor) || car.Row != target.Row)).ToArray();
        }

        internal static VisualParts Prepare(byte[] save, Owned target, byte[] donor, Owned source,
            bool[] selected)
        {
            if (!Supports(save, target) || source == null ||
                !Donors(save, target, donor).Any(car => car.Row == source.Row &&
                    car.Number == source.Number && car.Parts == source.Parts))
                throw new InvalidDataException("Görsel parçalar için uyumlu araç doğrulanamadı.");

            if (selected[PaintChoice] && !PaintCompatible(save, donor))
                throw new InvalidDataException("Bu iki kayıt arasında boya kopyalama doğrulanamadı.");

            var edit = new VisualParts {
                row = target.Row, number = target.Number,
                signature = save.Skip(target.Row + 4).Take(8).ToArray()
            };
            for (int i = 0; i < Fields.Length; i++)
            {
                if (!selected[i]) continue;
                var offsets = Fields[i];
                var next = offsets.Select(offset => donor[source.Parts + offset]).ToArray();
                if (!next.SequenceEqual(offsets.Select(offset => save[target.Parts + offset])))
                    edit.values[i] = next;
            }
            if (edit.values[PaintChoice] != null)
                edit.paintContext = save.Skip(VisualTable).Take(VisualTableSize).ToArray();
            return edit;
        }

        internal void Apply(byte[] save)
        {
            var car = OwnedCars(save).SingleOrDefault(item => item.Row == row && item.Number == number);
            if (!Supports(save, car) || !Match(save, car.Row + 4, signature))
                throw new InvalidDataException("Görsel parçalar için uyumlu araç doğrulanamadı.");
            if (paintContext != null && !Match(save, VisualTable, paintContext))
                throw new InvalidDataException("Kayıt değiştiği için boya yeniden hazırlanmalı.");
            for (int i = 0; i < Fields.Length; i++)
            {
                if (values[i] == null) continue;
                for (int j = 0; j < Fields[i].Length; j++)
                    save[car.Parts + Fields[i][j]] = values[i][j];
            }
        }
    }

    internal sealed class Transfer
    {
        internal readonly int Row;
        internal readonly uint Number;
        internal readonly string Name;
        internal readonly bool ToCareer;

        internal Transfer(Owned car)
        {
            Row = car.Row;
            Number = car.Number;
            Name = car.Name;
            ToCareer = car.Slot == 255;
        }

        private static bool IsReusable(byte[] save, int at)
        {
            return save[at + 1] == 0xcd && save[at + 2] == 3 && save[at + 3] == 0 &&
                save.Skip(at + 4).Take(6).All(value => value == 0) &&
                save[at + 10] == 0xcd && save[at + 11] == 0xcd &&
                BitConverter.ToSingle(save, at + 12) == 1f &&
                save.Skip(at + 16).Take(CareerSize - 16).All(value => value == 0);
        }

        internal void Apply(byte[] save)
        {
            var car = OwnedCars(save).SingleOrDefault(item => item.Row == Row && item.Number == Number);
            if (!VisualParts.Supports(save, car) || car.PinkSlip || (car.Slot == 255) != ToCareer)
                throw new InvalidDataException("Araç bu garaj taşımasına uygun değil.");

            var occupied = SaveMoney.GarageSlots(save).ToArray();
            int? active = SaveMoney.ActiveGarageSlot(save, occupied);
            if (!active.HasValue)
                throw new InvalidDataException("Taşıma için aktif kariyer aracı doğrulanamadı.");

            var links = Rows(save).Where(at => BitConverter.ToUInt32(save, at) != uint.MaxValue &&
                save[at + 17] != 255).GroupBy(at => (int)save[at + 17]).ToDictionary(group => group.Key, group => group.Count());
            if (links.Count != occupied.Length || occupied.Any(at => !links.ContainsKey(save[at]) || links[save[at]] != 1))
                throw new InvalidDataException("Garaj yuvaları ile araç kayıtları eşleşmiyor.");

            if (ToCareer)
            {
                int slot = Enumerable.Range(0, SaveMoney.GarageCapacity).Where(index => {
                    int at = CareerStart + index * CareerSize;
                    return !links.ContainsKey(index) && save[at] == 255 && IsReusable(save, at);
                }).DefaultIfEmpty(-1).First();
                if (slot < 0) throw new InvalidDataException("Taşıma için temiz ve boş kariyer yuvası bulunamadı.");
                save[CareerStart + slot * CareerSize] = (byte)slot;
                save[Row + 12] = 2;
                save[Row + 17] = (byte)slot;
            }
            else
            {
                int at = CareerStart + car.Slot * CareerSize;
                if (active.Value == car.Slot || !IsReusable(save, at))
                    throw new InvalidDataException("Aktif araç veya polis istatistiği olan araç taşınamaz.");
                save[at] = 255;
                save[Row + 12] = 4;
                save[Row + 17] = 255;
            }
        }
    }

    internal sealed class Build
    {
        public sealed class Template
        {
            public string signature_hex { get; set; }
            public int location_bits { get; set; }
            public int misc_bits { get; set; }
        }
        public sealed class Block { public string normalized_hex { get; set; } }
        public sealed class Document
        {
            public string kind { get; set; }
            public string display_name { get; set; }
            public Template primary_owned_record_template { get; set; }
            public Block primary_build_block { get; set; }
            public object optional_visual_sidecar { get; set; }
        }

        internal string Name;
        internal bool Career;
        private bool pinkSlip;
        private ushort misc;
        private byte[] signature, parts;

        internal static Build Read(string json, bool career)
        {
            var doc = new JavaScriptSerializer { MaxJsonLength = 64000 }.Deserialize<Document>(json);
            if (doc == null || (doc.kind != "car_build_snapshot_v2" && doc.kind != "boss_car_build_snapshot_v2") ||
                doc.primary_owned_record_template == null || doc.primary_build_block == null)
                throw new InvalidDataException("Araç şablonu biçimi tanınmadı.");
            if (doc.optional_visual_sidecar != null)
                throw new InvalidDataException("Ek görsel kayıt gerektiren araç şablonları bu sürümde desteklenmiyor.");
            var template = doc.primary_owned_record_template;
            var sig = Hex(template.signature_hex, 8);
            var model = Models.FirstOrDefault(item => item.Signature.SequenceEqual(sig));
            if (model == null || template.misc_bits < 0 || template.misc_bits > ushort.MaxValue)
                throw new InvalidDataException("Araç modeli veya sahiplik alanı doğrulanamadı.");
            var payload = Hex(doc.primary_build_block.normalized_hex, PartsSize);
            for (int part = 0; part < 7; part++)
                if (BitConverter.ToUInt32(payload, UpgradeStart + part * 4) > model.Caps[part] - '0')
                    throw new InvalidDataException("Şablondaki performans düzeyi model sınırını aşıyor.");
            return new Build {
                Name = model.Name, Career = career, pinkSlip = template.location_bits == 66,
                misc = (ushort)template.misc_bits, signature = sig, parts = payload
            };
        }

        internal static string Export(byte[] save, Owned car)
        {
            if (car.Parts < 0 || car.Limits == null) throw new InvalidDataException("Araç yapısı doğrulanamadı.");
            int row = car.Row;
            byte[] sig = save.Skip(row + 4).Take(8).ToArray();
            if (HasVisualSidecar(save, car, sig))
                throw new InvalidDataException("Bu araç dışa aktarma için ek görsel kayıt gerektiriyor.");
            byte[] payload = save.Skip(car.Parts).Take(PartsSize).ToArray();
            Array.Clear(payload, PartsMarker, 4);
            var doc = new Document {
                kind = "car_build_snapshot_v2",
                display_name = car.Name,
                primary_owned_record_template = new Template {
                    signature_hex = BitConverter.ToString(sig).Replace("-", " "),
                    location_bits = BitConverter.ToUInt16(save, row + 12),
                    misc_bits = BitConverter.ToUInt16(save, row + 14)
                },
                primary_build_block = new Block { normalized_hex = BitConverter.ToString(payload).Replace("-", " ") }
            };
            return new JavaScriptSerializer().Serialize(doc);
        }

        internal void Apply(byte[] save)
        {
            var rows = Rows(save);
            if (rows.Length != RegistryCount) throw new InvalidDataException("Araç tablosu doğrulanamadı.");
            var numbers = rows.Select(row => BitConverter.ToUInt32(save, row)).ToArray();
            byte[] emptyRow = Hex("FFFFFFFF000000000000000000000000FFFFCDCD", RegistrySize);
            int rowIndex = Array.FindIndex(rows, row => Match(save, row, emptyRow) &&
                !numbers.Contains((uint)(81 + (row - RegistryStart) / RegistrySize)));
            if (rowIndex < 0) throw new InvalidDataException("Doğrulanmış boş araç kaydı bulunamadı.");

            var reserved = rows.Where(row => !Match(save, row, emptyRow)).Select(row => (int)save[row + 16]).ToArray();
            int partsSlot = FirstPartsSlot;
            for (; PartsOffset(partsSlot) >= 0; partsSlot++)
            {
                int at = PartsOffset(partsSlot);
                if (!reserved.Contains(partsSlot) && Match(save, at + PartsMarker, new byte[] { 0xFF, 0xCD, 0xCD, 0xCD }) &&
                    save.Skip(at).Take(0x116).All(value => value == 0xFF) &&
                    save[at + 0x116] == 0xCD && save[at + 0x117] == 0xCD &&
                    save.Skip(at + UpgradeStart).Take(PartsMarker - UpgradeStart).All(value => value == 0)) break;
            }
            int targetParts = PartsOffset(partsSlot);
            if (targetParts < 0) throw new InvalidDataException("Doğrulanmış boş parça yuvası bulunamadı.");

            int slot = 255;
            var occupied = SaveMoney.GarageSlots(save).ToArray();
            if (Career)
            {
                var referenced = rows.Where(row => BitConverter.ToUInt32(save, row) != uint.MaxValue)
                    .Select(row => (int)save[row + 17]).ToArray();
                slot = Enumerable.Range(0, SaveMoney.GarageCapacity).FirstOrDefault(index =>
                    !referenced.Contains(index) && save[CareerStart + index * CareerSize] == 255);
                if (referenced.Contains(slot) || save[CareerStart + slot * CareerSize] != 255)
                    throw new InvalidDataException("Kariyer garajında doğrulanmış boş yuva yok.");
                int at = CareerStart + slot * CareerSize;
                Array.Clear(save, at, CareerSize);
                save[at] = (byte)slot;
                save[at + 1] = save[at + 10] = save[at + 11] = 0xCD;
                save[at + 2] = 3;
                Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, save, at + 12, 4);
                if (!SaveMoney.ActiveGarageSlot(save, occupied).HasValue)
                {
                    if (occupied.Length != 0) throw new InvalidDataException("Aktif kariyer aracı doğrulanamadı.");
                    save[0x4034] = (byte)(81 + rowIndex);
                }
            }
            int rowOffset = rows[rowIndex];
            Buffer.BlockCopy(BitConverter.GetBytes((uint)(81 + rowIndex)), 0, save, rowOffset, 4);
            Buffer.BlockCopy(signature, 0, save, rowOffset + 4, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)(Career ? (pinkSlip ? 66 : 2) : 4)), 0, save, rowOffset + 12, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(misc), 0, save, rowOffset + 14, 2);
            save[rowOffset + 16] = (byte)partsSlot;
            save[rowOffset + 17] = (byte)slot;
            Buffer.BlockCopy(parts, 0, save, targetParts, PartsMarker);
            save[targetParts + PartsMarker] = (byte)partsSlot;
        }
    }
}
