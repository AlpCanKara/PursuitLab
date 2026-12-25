using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal sealed class UndergroundSave
{
    internal const int Size = 54966, GarageSize = 32 + 5 * 0x7f2;
    private const int Header = 28, Payload = 36, NameOffset = 0xd225, MoneyOffset = 0xa16a;
    private static readonly Encoding Latin = Encoding.GetEncoding(28591, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    internal static readonly string[] UniqueNames = {
        "Ağırlık azaltma", "Şanzıman", "NOS", "Motor", "Turbo", "Süspansiyon", "Fren", "ECU ve yakıt", "Lastik"
    };

    internal static readonly string[] VisualGroups = {
        "Gövde, kaput ve karbon", "Jantlar ve jant boyası", "Gövde ve parça boyası", "Vinil katmanları ve renkleri",
        "Çıkartmalar", "Cam filmi", "Neon ve far ışığı", "Bagaj ses sistemi", "Göstergeler", "Kapı ve özel donanım"
    };
    private static readonly int[][] VisualSlots = {
        Enumerable.Range(0,29).Concat(new[]{32}).Concat(Enumerable.Range(59,4)).Concat(Enumerable.Range(93,4)).ToArray(),
        new[]{29,30,31,73,74,168},
        new[]{63,68,69,70,71,72,75,76},
        Enumerable.Range(64,4).Concat(Enumerable.Range(77,16)).ToArray(),
        Enumerable.Range(52,7).Concat(Enumerable.Range(97,56)).ToArray(),
        new[]{153}, Enumerable.Range(154,6).ToArray(), Enumerable.Range(34,13).ToArray(),
        Enumerable.Range(163,4).ToArray(), new[]{160,161,162}
    };
    internal static readonly string[] UnlockNames={"Gövde parçaları","Özel donanım","Grafikler","Performans"};
    private static readonly int[][] UnlockOffsets={
        Ranges(0x462,0x475,0x47e,0x485,0x59a,0x5fd,0x61e,0x64d,0x696,0x6b1,0x6b6,0x6bd,0x6c2,0x6c9),
        Ranges(0x486,0x495,0x49a,0x49d,0x4a2,0x4ad,0x4b6,0x4bd,0x5fe,0x61d,0x7da,0x7e1),
        Ranges(0x4ce,0x53d), Ranges(0x586,0x58d)
    };
    private static int[] Ranges(params int[] bounds)
    {
        return Enumerable.Range(0,bounds.Length/2).SelectMany(i=>
            Enumerable.Range(bounds[i*2],bounds[i*2+1]-bounds[i*2]+1)).ToArray();
    }

    internal static readonly string[] DynoSetups = {"Tur yarışı", "Drag", "Drift", "Street X", "URL"};
    private const int DynoStart=0x354, DynoLength=41, CurvePoints=9;

    internal readonly byte[] Career;
    internal readonly byte[] Garage;

    internal UndergroundSave(byte[] career, byte[] garage = null)
    {
        if (!Recognizes(career)) throw new InvalidDataException("Desteklenen Underground 2 kariyer kaydı bulunamadı.");
        Career = (byte[])career.Clone();
        if (garage == null) return;
        if (!GarageMatches(career, garage)) throw new InvalidDataException("GARAGE.DAT bu profilin geçerli garaj dosyasıyla eşleşmiyor.");
        Garage = (byte[])garage.Clone();
    }

    internal static bool Recognizes(byte[] data)
    {
        return data != null && data.Length == Size && Read(data, 0) == 0x4d433032u &&
            Read(data, 4) == Size && Read(data, 8) == 8 && Read(data, 12) == Size - Payload &&
            Read(data, Header) == 0x10d && Read(data, Header + 4) == Size - Payload;
    }

    internal int SlotCount { get { return Garage == null ? 5 : 10; } }
    internal int Money { get { return BitConverter.ToInt32(Career, MoneyOffset); } }
    internal uint Stage { get { return Read(Career, 0xa175); } }
    internal string Driver
    {
        get
        {
            int end = Array.IndexOf(Career, (byte)0, NameOffset, 32);
            return Latin.GetString(Career, NameOffset, end < 0 ? 32 : end - NameOffset);
        }
    }

    internal void ChangeProfile(string name, int money)
    {
        if (money < 0 && money != Money) throw new InvalidDataException("Para değeri sıfır ile 2.147.483.647 arasında olmalı.");
        if (name != Driver)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
                throw new InvalidDataException("Geçerli bir sürücü adı gir.");
            byte[] encoded;
            try { encoded = Latin.GetBytes(name); }
            catch (EncoderFallbackException) { throw new InvalidDataException("Sürücü adında oyunun desteklediği Latin-1 karakterleri kullan."); }
            if (encoded.Length > 31) throw new InvalidDataException("Sürücü adı en fazla 31 karakter olabilir.");
            Array.Clear(Career, NameOffset, 32);
            Buffer.BlockCopy(encoded, 0, Career, NameOffset, encoded.Length);
        }
        Put(Career, MoneyOffset, unchecked((uint)money));
    }

    private int SlotAt(int slot)
    {
        if (slot < 0 || slot >= SlotCount) throw new ArgumentOutOfRangeException("slot");
        return slot < 5 ? 0x5870 + slot * 0x7f2 : 40 + (slot - 5) * 0x7f2;
    }

    private byte[] SlotData(int slot) { return slot < 5 ? Career : Garage; }
    internal uint Model(int slot) { int at = SlotAt(slot); return Read(SlotData(slot), at + 0x14); }
    internal bool Locked(int slot) { int at = SlotAt(slot); return SlotData(slot)[at + 0x428] != 0; }
    internal bool HasCar(int slot) { int at = SlotAt(slot); return SlotData(slot)[at + 0x429] == 1 && Model(slot) != 0; }
    internal void Unlock(int slot) { int at = SlotAt(slot); SlotData(slot)[at + 0x428] = 0; }
    internal void LockEmptySlot(int slot)
    {
        if(!EmptySlot(slot))throw new InvalidDataException("Yalnızca boş yuvalar kilitlenebilir.");
        SlotData(slot)[SlotAt(slot)+0x428]=1;
    }

    internal uint Unique(int slot, int part)
    {
        if (part < 0 || part >= UniqueNames.Length) throw new ArgumentOutOfRangeException("part");
        int at = SlotAt(slot);
        return Read(SlotData(slot), at + 0x2e8 + part * 4);
    }

    internal void SetUnique(int slot, int part, bool enabled)
    {
        if (Locked(slot) || !HasCar(slot) || Unique(slot, part) > 1)
            throw new InvalidDataException("Bu araç veya özel parça alanı doğrulanamadı.");
        Put(SlotData(slot), SlotAt(slot) + 0x2e8 + part * 4, enabled ? 1u : 0u);
    }

    internal byte Installed(int slot, int part)
    {
        if (part < 0 || part >= 56 || part == 33 || part == 34)
            throw new ArgumentOutOfRangeException("part");
        return SlotData(slot)[SlotAt(slot) + 0x310 + part];
    }

    internal bool OwnsPerformancePart(int slot,int part)
    {
        if(part<0||part>=56||part==33||part==34)
            throw new ArgumentOutOfRangeException("part");
        int at=SlotAt(slot)+0x586+(part>>3);
        return (SlotData(slot)[at]&(1<<(part&7)))!=0;
    }

    internal uint PerformanceSpending(int slot)
    {
        return Read(SlotData(slot),SlotAt(slot)+0x6be);
    }

    internal void SetInstalled(int slot, int part, bool enabled, int[] conflicts)
    {
        if(enabled&&conflicts==null)throw new ArgumentNullException("conflicts");
        if (Locked(slot) || !HasCar(slot) || Installed(slot,part)>1 ||
            enabled && conflicts.Any(index=>Installed(slot,index)>1))
            throw new InvalidDataException("Bu performans parçası veya çakışan parça doğrulanamadı.");
        var bytes = SlotData(slot);
        int start = SlotAt(slot) + 0x310;
        if (enabled)
            foreach (int index in conflicts) bytes[start+index]=0;
        bytes[start+part]=enabled?(byte)1:(byte)0;
    }

    internal int UnlockCount(int slot,int category)
    {
        int at=SlotAt(slot);
        return UnlockOffsets[category].Count(offset=>SlotData(slot)[at+offset]==255);
    }

    internal static int UnlockCapacity(int category) { return UnlockOffsets[category].Length; }

    internal void UnlockParts(int slot,int category,bool enabled=true)
    {
        if (!HasCar(slot) || Locked(slot)) throw new InvalidDataException("Parçaları açmak için kullanılabilir araç seç.");
        int at=SlotAt(slot);
        foreach(int offset in UnlockOffsets[category]) SlotData(slot)[at+offset]=enabled?(byte)255:(byte)0;
    }

    internal void ApplyCareerData(byte[] staged)
    {
        if(!Recognizes(staged)) throw new InvalidDataException("Kariyer değişikliği doğrulanamadı.");
        Buffer.BlockCopy(staged,0,Career,0,Career.Length);
    }

    internal void SetStage(int stage)
    {
        if (stage<0 || stage>6) throw new ArgumentOutOfRangeException("stage");
        Put(Career,0xa175,(uint)stage);
    }

    internal void SwapCars(int first,int second)
    {
        if(first==second||!HasCar(first)||!HasCar(second)||Locked(first)||Locked(second))
            throw new InvalidDataException("Yer değiştirmek için iki farklı, açık ve dolu yuva seç.");
        ExchangeSlotPayloads(first,second);
    }

    internal void MoveCar(int source,int destination)
    {
        if(source==destination||!HasCar(source)||!EmptySlot(destination)||Locked(source)||Locked(destination))
            throw new InvalidDataException("Taşımak için dolu bir kaynak ve boş, kilidi açık bir hedef seç.");
        ExchangeSlotPayloads(source,destination);
    }

    private void ExchangeSlotPayloads(int first,int second)
    {
        int a=SlotAt(first),b=SlotAt(second);
        // The eight bytes before SlotAt belong to the slot, including its career handle.
        const int payload=0x7f2-8;
        var firstData=SlotData(first);
        var secondData=SlotData(second);
        var saved=new byte[payload];
        Buffer.BlockCopy(firstData,a,saved,0,payload);
        Buffer.BlockCopy(secondData,b,firstData,a,payload);
        Buffer.BlockCopy(saved,0,secondData,b,payload);
    }

    internal bool EmptySlot(int slot)
    {
        return SlotData(slot)[SlotAt(slot)+0x429]==0;
    }

    internal UndergroundSave WithCars(int[] slots,CarTemplate[] cars)
    {
        if(slots==null||cars==null||slots.Length==0||slots.Length!=cars.Length||cars.Any(car=>car==null)||slots.Distinct().Count()!=slots.Length||
            slots.Any(slot=>slot<0||slot>=SlotCount||!EmptySlot(slot)))
            throw new InvalidDataException("Her araç için ayrı bir boş garaj yuvası gerekiyor.");
        var career=(byte[])Career.Clone();
        byte[] garage=Garage==null?null:(byte[])Garage.Clone();
        if(garage!=null)Buffer.BlockCopy(BitConverter.GetBytes(Fingerprint(career)),0,garage,8,8);
        var copy=new UndergroundSave(career,garage);
        for(int i=0;i<slots.Length;i++)copy.InstallCar(slots[i],cars[i]);
        return copy;
    }

    internal void InstallCar(int slot, CarTemplate template, bool replace=false)
    {
        int at=SlotAt(slot);
        byte[] data=SlotData(slot);
        // Validate all blocks before clearing the destination, including mutable catalog arrays.
        if(template==null||template.Blocks==null||template.Blocks.Length!=3||
            template.Blocks.Any(block=>block==null)||template.Blocks[0].Length<24||
            template.Blocks[0].Length>0x120||template.Blocks[1].Length!=64||
            template.Blocks[2].Length!=16||template.Model==0)
            throw new InvalidDataException("Araç şablonundaki veri doğrulanamadı.");
        if(replace)
        {
            if(!HasCar(slot)||Locked(slot))throw new InvalidDataException("Değiştirmek için açık ve dolu bir yuva seç.");
        }
        else if(data[at+0x429]!=0)throw new InvalidDataException("Araç eklemek için boş bir garaj yuvası seç.");
        Array.Clear(data,at+0x18,170*4);
        int[] offsets={0,0xe0,0x2b0};
        for(int i=0;i<offsets.Length;i++)
            Buffer.BlockCopy(template.Blocks[i],0,data,at+offsets[i],template.Blocks[i].Length);
        foreach(int part in VisualSlots[3].Concat(VisualSlots[4]).Concat(VisualSlots[6]))
            Put(data,at+0x18+part*4,0);
        Array.Clear(data,at+0x2e8,9*4);
        Array.Clear(data,at+0x310,68);
        if(replace)
        {
            Array.Clear(data,at+0x586,8);
            Array.Clear(data,at+0x6be,4);
        }
        for(int i=0;i<DynoLength*DynoSetups.Length;i++) data[at+DynoStart+i]=100;
        data[at+0x428]=0;
        data[at+0x429]=1;
    }

    internal bool VisualDiffers(int slot, UndergroundSave other, int otherSlot, int group)
    {
        int a=SlotAt(slot)+0x18, b=other.SlotAt(otherSlot)+0x18;
        return VisualSlots[group].Any(part=>Read(SlotData(slot),a+part*4)!=Read(other.SlotData(otherSlot),b+part*4)) ||
            group==0&&!ReadBodyFlags(slot).SequenceEqual(other.ReadBodyFlags(otherSlot));
    }

    private byte[] ReadBodyFlags(int slot)
    {
        return SlotData(slot).Skip(SlotAt(slot)+0x310+56).Take(12).ToArray();
    }

    internal AppearancePreset ExportAppearance(int slot)
    {
        if(!HasCar(slot)||Locked(slot))throw new InvalidDataException("Açık ve dolu bir araç yuvası seç.");
        return new AppearancePreset(Model(slot),ReadVisual(slot),ReadBodyFlags(slot));
    }

    internal void CopyVisual(int slot, UndergroundSave source, int sourceSlot, bool[] groups)
    {
        ImportAppearance(slot,source.ExportAppearance(sourceSlot),groups);
    }

    internal void ImportAppearance(int slot,AppearancePreset preset,bool[] groups)
    {
        if(preset==null||groups==null||!HasCar(slot)||Locked(slot)||Model(slot)!=preset.Model||groups.Length!=VisualGroups.Length||
            preset.Parts.Length!=170||preset.Flags.Length!=12||preset.Flags.Any(flag=>flag>1))
            throw new InvalidDataException("Görünüm aktarımı için aynı modelde kullanılabilir bir araç seç.");
        var data=SlotData(slot);
        int target=SlotAt(slot);
        for(int group=0;group<groups.Length;group++)
        {
            if(!groups[group])continue;
            foreach(int part in VisualSlots[group])
                Put(data,target+0x18+part*4,preset.Parts[part]);
        }
        if(groups[0])Buffer.BlockCopy(preset.Flags,0,data,target+0x310+56,preset.Flags.Length);
    }

    internal uint[] ReadVisual(int slot)
    {
        int at=SlotAt(slot)+0x18;
        byte[] bytes=SlotData(slot);
        return Enumerable.Range(0,170).Select(index=>Read(bytes,at+index*4)).ToArray();
    }

    internal void WriteVisual(int slot,uint[] values,byte[] flags)
    {
        if(values==null||values.Length!=170 || flags!=null&&(flags.Length!=12||flags.Any(flag=>flag>1)))
            throw new ArgumentException("Görsel alan boyutu veya donanım değeri geçersiz.");
        if(!HasCar(slot)||Locked(slot))throw new InvalidDataException("Görünümü düzenlemek için açık ve dolu bir yuva seç.");
        int at=SlotAt(slot);
        byte[] bytes=SlotData(slot);
        for(int i=0;i<values.Length;i++) Put(bytes,at+0x18+i*4,values[i]);
        if(flags!=null) Buffer.BlockCopy(flags,0,bytes,at+0x310+56,flags.Length);
    }

    internal bool[] DynoInstalled(int slot)
    {
        return SlotData(slot).Skip(SlotAt(slot)+0x310).Take(68).Select(value=>value!=0).ToArray();
    }

    private int CurveAt(int slot,int setup,bool turbo)
    {
        if(setup<0 || setup>=DynoSetups.Length) throw new ArgumentOutOfRangeException("setup");
        return SlotAt(slot)+DynoStart+setup*DynoLength+(turbo?0x20:0x17);
    }

    internal int[] ReadCurve(int slot,int setup,bool turbo)
    {
        int at=CurveAt(slot,setup,turbo);
        return SlotData(slot).Skip(at).Take(CurvePoints).Select(value=>(int)value).ToArray();
    }

    internal void SetCurve(int slot,int setup,bool turbo,int[] values)
    {
        if(values==null||!HasCar(slot) || Locked(slot) || values.Length!=CurvePoints || values.Any(value=>value<0||value>200))
            throw new InvalidDataException("Dyno eğrisi için kullanılabilir araç ve 0–200 arasında dokuz değer gerekli.");
        int at=CurveAt(slot,setup,turbo);
        for(int i=0;i<values.Length;i++) SlotData(slot)[at+i]=(byte)values[i];
    }

    internal void CopyDynoSetup(int slot,int source,int[] targets,bool parameters,bool curves)
    {
        if(targets==null||!HasCar(slot)||Locked(slot)||targets.Length==0||(!parameters&&!curves)||
            targets.Contains(source)||targets.Distinct().Count()!=targets.Length)
            throw new InvalidDataException("Kaynak ayarı ve farklı hedef yarış türlerini seç.");
        int start=CurveAt(slot,source,false)-23+(parameters?0:23);
        int length=parameters?(curves?DynoLength:23):2*CurvePoints;
        var data=SlotData(slot);
        var values=data.Skip(start).Take(length).ToArray();
        var destinations=targets.Select(setup=>CurveAt(slot,setup,false)-23+(parameters?0:23)).ToArray();
        if(values.Any(value=>value>200))throw new InvalidDataException("Kaynak ayarda 0–200 dışında değer var.");
        foreach(int destination in destinations)Buffer.BlockCopy(values,0,data,destination,length);
    }

    internal byte[] ReadDynoParameters(int slot,int setup)
    {
        int at=CurveAt(slot,setup,false)-0x17;
        return SlotData(slot).Skip(at).Take(23).ToArray();
    }

    internal void SetDynoParameters(int slot,int setup,byte[] values)
    {
        if(values==null||!HasCar(slot)||Locked(slot)||values.Length!=23)
            throw new InvalidDataException("Dyno ayarları için açık bir araç yuvası seç.");
        int at=CurveAt(slot,setup,false)-0x17;
        byte[] data=SlotData(slot);
        for(int i=0;i<values.Length;i++)
            if(values[i]>200&&values[i]!=data[at+i])
                throw new InvalidDataException("Dyno ayarı 0–200 aralığında olmalı.");
        Buffer.BlockCopy(values,0,data,at,values.Length);
    }

    private static readonly int[] RegularPartIds=Enumerable.Range(0,56).Where(id=>id!=33&&id!=34).ToArray();

    internal TuningPreset ExportTuning(int slot)
    {
        if(!HasCar(slot)||Locked(slot))throw new InvalidDataException("Ayarları çıkarmak için açık ve dolu bir yuva seç.");
        uint[] unique=Enumerable.Range(0,9).Select(i=>Unique(slot,i)).ToArray();
        if(unique.Any(value=>value>1))throw new InvalidDataException("Bu araçtaki Outrun değerleri ayar dosyasıyla uyumlu değil.");
        int at=SlotAt(slot)+DynoStart;
        return new TuningPreset(Model(slot),RegularPartIds.Select(id=>Installed(slot,id)).ToArray(),
            unique.Select(value=>(byte)value).ToArray(),SlotData(slot).Skip(at).Take(DynoLength*DynoSetups.Length).ToArray());
    }

    internal void ImportTuning(int slot,TuningPreset preset,bool regular,bool unique,bool dyno)
    {
        if(preset==null||!HasCar(slot)||Locked(slot)||Model(slot)!=preset.Model||
            preset.Regular.Length!=54||preset.Unique.Length!=9||preset.Dyno.Length!=205||
            regular&&preset.Regular.Any(value=>value>1)||unique&&preset.Unique.Any(value=>value>1)||
            dyno&&preset.Dyno.Any(value=>value>200))
            throw new InvalidDataException("Ayar dosyası açık garaj yuvasındaki araçla uyumlu değil.");
        int at=SlotAt(slot);
        var data=SlotData(slot);
        if(regular)
            for(int i=0;i<RegularPartIds.Length;i++)data[at+0x310+RegularPartIds[i]]=preset.Regular[i];
        if(unique)
            for(int i=0;i<9;i++)Put(data,at+0x2e8+i*4,preset.Unique[i]);
        if(dyno)Buffer.BlockCopy(preset.Dyno,0,data,at+DynoStart,preset.Dyno.Length);
    }

    internal bool[] Checksums()
    {
        return new[] { Read(Career, 16) == Crc(Career, Header, Payload),
            Read(Career, 20) == Crc(Career, Payload, Career.Length), Read(Career, 24) == Crc(Career, 0, 24) };
    }

    internal void Finish()
    {
        Put(Career, 16, Crc(Career, Header, Payload));
        Put(Career, 20, Crc(Career, Payload, Career.Length));
        Put(Career, 24, Crc(Career, 0, 24));
        if (Garage != null) Buffer.BlockCopy(BitConverter.GetBytes(Fingerprint(Career)), 0, Garage, 8, 8);
    }

    internal static bool GarageMatches(byte[] career, byte[] garage)
    {
        return Recognizes(career) && garage != null && garage.Length == GarageSize && Read(garage, 0) == 0x4147324eu &&
            Read(garage, 4) == 1 && BitConverter.ToUInt64(garage, 8) == Fingerprint(career);
    }

    internal static ulong Fingerprint(byte[] career)
    {
        ulong hash = 14695981039346656037ul;
        for (int i = Payload; i < Payload + 39230; i++) hash = unchecked((hash ^ career[i]) * 1099511628211ul);
        return hash;
    }

    private static uint Crc(byte[] bytes, int start, int end)
    {
        uint register = ~((uint)bytes[start] << 24 | (uint)bytes[start + 1] << 16 |
            (uint)bytes[start + 2] << 8 | bytes[start + 3]);
        for (int i = start + 4; i < end; i++)
        {
            uint lead = register & 0xff000000;
            for (int bit = 0; bit < 8; bit++)
                lead = (lead << 1) ^ ((lead & 0x80000000u) != 0 ? 0x04c11db7u : 0u);
            register = ((register << 8) | bytes[i]) ^ lead;
        }
        return ~register;
    }

    private static uint Read(byte[] data, int offset) { return BitConverter.ToUInt32(data, offset); }
    private static void Put(byte[] data, int offset, uint value) { Buffer.BlockCopy(BitConverter.GetBytes(value), 0, data, offset, 4); }
}
