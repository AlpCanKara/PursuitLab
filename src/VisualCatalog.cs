using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

internal sealed class VisualCatalog
{
    private static readonly Dictionary<int,string> Labels=new Dictionary<int,string> {
        {1,"Ön tampon"},{2,"Arka tampon"},{6,"Geniş gövde kiti"},{7,"Tavan"},{9,"Kaput"},
        {11,"Yan etek"},{12,"Spoiler"},{14,"Farlar"},{15,"Stop lambaları"},{16,"Egzoz"},
        {29,"Jant"},{31,"Dönen jant kapağı"},{34,"Bagaj ses sistemi"},{63,"Gövde boyası"},
        {68,"Motor boyası"},{69,"Spoiler boyası"},{73,"Jant boyası"},{153,"Cam filmi"},
        {154,"Gövde neonu"},{155,"Motor neonu"},{156,"Kabin neonu"},{157,"Bagaj neonu"},
        {159,"Far ampulü"},{160,"Kapı stili"},{161,"Hidrolik"},{162,"NOS tahliyesi"},{163,"Gösterge seti"}
    };

    internal sealed class Slot
    {
        internal int Index, Type;
        internal string Key, Group;
        public override string ToString()
        {
            string name;
            if(Labels.TryGetValue(Index,out name)) return name;
            if(Index>=64&&Index<=67) return "Vinil katmanı "+(Index-63);
            if(Index>=77&&Index<=92) return "Vinil "+((Index-77)/4+1)+" · Renk "+((Index-77)%4+1);
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Key.ToLowerInvariant().Replace('_',' '));
        }
    }

    internal sealed class Part
    {
        internal uint Hash, Group;
        internal int Type, Level, Variant;
        internal string Name;
        internal Dictionary<uint,List<uint>> Attributes;
        internal uint Attribute(string name) { return First(GameHash(name)); }
        internal uint First(uint key)
        {
            List<uint> values;
            return Attributes.TryGetValue(key,out values)?values[0]:0;
        }
        internal bool Has(uint key,uint value)
        {
            List<uint> values;
            return Attributes.TryGetValue(key,out values)&&values.Contains(value);
        }
        internal Color Swatch
        {
            get
            {
                uint[] keys={GameHash("RED"),GameHash("GREEN"),GameHash("BLUE")};
                if(!keys.All(Attributes.ContainsKey)) return Color.Empty;
                uint[] rgb=keys.Select(First).ToArray();
                return rgb.All(value=>value<=255)?Color.FromArgb((int)rgb[0],(int)rgb[1],(int)rgb[2]):Color.Empty;
            }
        }
        public override string ToString() { return Name.Replace('_',' '); }
    }

    private const int Count=170;
    private static readonly HashSet<uint> Underground1=new HashSet<uint>(new uint[] {
        0x3455d6b,0x163087,0xdb7c,0xdc00,0xac6d1,0x150fb80,0x290c04d,0x2ca04df,
        0x72b2e513,0x3b8c48a,0x4fd0522,0x545aec60,0x7502da84,0x79aebfec,0xbe48375e});
    private static readonly HashSet<uint> Underground2=new HashSet<uint>(new uint[] {
        0x30236ee,0xacc9,0x453,0x6e7,0xa86e,0xdc01,0x293fad7,0x4b10070a,0x9d2eff6,0x2d7c9b5d,
        0x35165819,0xcf4458f8,0xf77c13eb});
    private static readonly HashSet<uint> Suv=new HashSet<uint>(new uint[]{0x219c94a,0x6126dd4d,0xcf704771});

    private readonly Slot[] slots;
    private readonly Dictionary<uint,string> cars=new Dictionary<uint,string>();
    private readonly Dictionary<Tuple<uint,int>,uint[]> overrides=new Dictionary<Tuple<uint,int>,uint[]>();
    private readonly Dictionary<Tuple<uint,int>,Part[]> optionCache=new Dictionary<Tuple<uint,int>,Part[]>();
    private readonly uint[] defaults=new uint[Count*2];
    private readonly ILookup<uint,Part> parts;
    internal int PartCount { get; private set; }
    internal IEnumerable<Slot> EditableSlots { get { return slots.Where(slot=>slot.Group!=null); } }

    internal VisualCatalog(byte[] data, Stream slotTable)
    {
        using(var reader=new StreamReader(slotTable))
            slots=Enumerable.Range(0,Count).Select(index=>{
                string line=reader.ReadLine();
                if(line==null) throw Invalid();
                string[] fields=line.Split('\t');
                if(fields.Length!=2) throw Invalid();
                return new Slot { Index=index,Key=fields[0],Type=int.Parse(fields[1]),Group=Section(index) };
            }).ToArray();

        var chunks=new Dictionary<uint,ArraySegment<byte>>();
        Scan(data,0,data.Length,chunks,0);
        var carTable=Chunk(chunks,0x34600,1);
        int carStart=carTable.Offset;
        while(carStart<carTable.Offset+Math.Min(16,carTable.Count) && data[carStart]==0x11) carStart++;
        for(int at=carStart;at<=carTable.Offset+carTable.Count-0x890;at+=0x890)
        {
            uint model=U32(data,at+0xd0);
            int end=Array.IndexOf(data,(byte)0,at,32);
            if(model!=0 && end>at) cars[model]=Encoding.ASCII.GetString(data,at,end-at);
        }
        if(cars.Count==0) throw Invalid();

        var header=Chunk(chunks,0x34603,4);
        var descriptors=Chunk(chunks,0x34604,1);
        var attrs=Chunk(chunks,0x34605,8);
        var strings=Chunk(chunks,0x34606,1);
        var tables=Chunk(chunks,0x34607,1);
        var groups=Chunk(chunks,0x3460b,4);
        var lists=Chunk(chunks,0x3460c,2);
        if(header.Count!=60 || tables.Count<Count*8 || (tables.Count-Count*8)%16!=0) throw Invalid();
        uint count=U32(data,header.Offset+56);
        if(count==0 || count>descriptors.Count/14 || descriptors.Count-count*14>3) throw Invalid();
        for(int i=0;i<defaults.Length;i++) defaults[i]=U32(data,tables.Offset+i*4);
        for(int i=Count*8;i<tables.Count;i+=16)
        {
            int at=tables.Offset+i;
            uint id=U32(data,at+4);
            if(id>=Count) throw Invalid();
            overrides[Tuple.Create(U32(data,at),(int)id)]=new[]{U32(data,at+8),U32(data,at+12)};
        }
        var entries=new List<Part>((int)count);
        Encoding encoding=Encoding.GetEncoding(1252);
        for(int i=0;i<count;i++)
        {
            int at=descriptors.Offset+i*14;
            int nameOffset=U16(data,at+8)*4;
            int groupOffset=data[at+7]*4;
            if(nameOffset>=strings.Count || groupOffset>groups.Count-4 || data[at+4]>68) throw Invalid();
            int nameAt=strings.Offset+nameOffset;
            int end=Array.IndexOf(data,(byte)0,nameAt,strings.Count-nameOffset);
            if(end<0) throw Invalid();
            entries.Add(new Part { Hash=U32(data,at),Name=encoding.GetString(data,nameAt,end-nameAt),Type=data[at+4],
                Level=data[at+5]>>5,Variant=data[at+5]&31,Group=U32(data,groups.Offset+groupOffset),
                Attributes=ReadAttributes(data,attrs,lists,U16(data,at+10)) });
        }
        parts=entries.ToLookup(part=>part.Group);
        PartCount=entries.Count;
    }

    private static Dictionary<uint,List<uint>> ReadAttributes(byte[] data,ArraySegment<byte> attrs,ArraySegment<byte> lists,int index)
    {
        var values=new Dictionary<uint,List<uint>>();
        if(index==65535) return values;
        int first=index*2;
        if(first>lists.Count-2) throw Invalid();
        int count=U16(data,lists.Offset+first);
        if(first+2+count*2>lists.Count) throw Invalid();
        for(int i=0;i<count;i++)
        {
            int offset=U16(data,lists.Offset+first+2+i*2)*8;
            if(offset>attrs.Count-8) throw Invalid();
            int at=attrs.Offset+offset;
            uint key=U32(data,at);
            List<uint> list;
            if(!values.TryGetValue(key,out list)) values.Add(key,list=new List<uint>());
            list.Add(U32(data,at+4));
        }
        return values;
    }

    private static void Scan(byte[] data,int start,int end,Dictionary<uint,ArraySegment<byte>> chunks,int depth)
    {
        if(depth>24) throw Invalid();
        for(int at=start;at<end;)
        {
            if(end-at<8) throw Invalid();
            uint id=U32(data,at), size=U32(data,at+4);
            if(size>end-at-8) throw Invalid();
            int begin=at+8;
            if((id&0x80000000u)!=0) Scan(data,begin,begin+(int)size,chunks,depth+1);
            else if(id==0x34600 || id>=0x34603 && id<=0x3460c)
            {
                if(chunks.ContainsKey(id)) throw Invalid();
                chunks.Add(id,new ArraySegment<byte>(data,begin,(int)size));
            }
            at=begin+(int)size;
        }
    }

    private static ArraySegment<byte> Chunk(Dictionary<uint,ArraySegment<byte>> chunks,uint id,int stride)
    {
        ArraySegment<byte> segment;
        if(!chunks.TryGetValue(id,out segment)||segment.Count==0||segment.Count%stride!=0) throw Invalid();
        return segment;
    }

    private static InvalidDataException Invalid() { return new InvalidDataException("Underground 2 GLOBALB.BUN parça tabloları okunamadı."); }
    private static int U16(byte[] data,int at) { return BitConverter.ToUInt16(data,at); }
    private static uint U32(byte[] data,int at) { return BitConverter.ToUInt32(data,at); }
    private static uint GameHash(string name)
    {
        uint hash=uint.MaxValue;
        foreach(char c in name.ToUpperInvariant()) hash=unchecked(hash*33+c);
        return hash;
    }

    private static string Section(int slot)
    {
        if(new[]{1,2,3,4,6,7,8,9,10,11,12,13,14,15,16,29,31,32}.Contains(slot)||slot>=93&&slot<=96) return "Gövde ve jant";
        if(slot==63||slot>=68&&slot<=76||slot==153) return "Boya ve cam filmi";
        if(slot>=64&&slot<=67||slot>=77&&slot<=92||slot>=105&&slot<=152) return "Vinil ve çıkartma";
        if(slot>=34&&slot<=46||slot>=154&&slot<=157||slot>=159&&slot<=166) return "Özel donanım";
        return null;
    }

    private Part[] Options(uint model,int index)
    {
        if(!cars.ContainsKey(model)) return new Part[0];
        var key=Tuple.Create(model,index);
        Part[] cached;
        if(optionCache.TryGetValue(key,out cached)) return cached;
        uint[] groups;
        if(!overrides.TryGetValue(key,out groups))
            groups=new[]{defaults[2*index],defaults[2*index+1]}.Select(value=>value==uint.MaxValue?model:value).ToArray();
        cached=groups.Distinct().SelectMany(group=>parts[group])
            .Where(part=>part.Type==slots[index].Type &&
                !(Underground1.Contains(part.Group)&&part.Attribute("EXCLUDE_UG1")!=0) &&
                !(Underground2.Contains(part.Group)&&part.Attribute("EXCLUDE_UG2")!=0) &&
                !(Suv.Contains(part.Group)&&part.Attribute("EXCLUDE_SUV")!=0)).ToArray();
        optionCache.Add(key,cached);
        return cached;
    }

    private Part Find(uint model,int index,uint hash) { return Options(model,index).FirstOrDefault(part=>part.Hash==hash); }
    private int Level(uint model,int index,uint hash) { var part=Find(model,index,hash); return part==null?0:part.Level; }

    internal IEnumerable<Part> Selectable(uint model,int index)
    {
        if(index<0||index>=Count||slots[index].Group==null) return new Part[0];
        uint[] filter=null;
        if(new[]{63,69,75,76}.Contains(index)) filter=new uint[]{0x2daab07,0x3437a52,0x3797533};
        else if(index==68) filter=new uint[]{0x16bdce};
        else if(index==70) filter=new uint[]{0xd6640dff};
        else if(index==71) filter=new uint[]{0x66350f0};
        else if(index==73||index==74) filter=new uint[]{0xda27};
        else if(index>=77&&index<=92) filter=new uint[]{0x3e871f1};
        return Options(model,index).Where(part=>part.Hash!=0&&(filter==null||filter.Contains(part.First(0xebb03e66))));
    }

    internal bool Hidden(uint model,uint[] installed,int index)
    {
        if(index==69) return false;
        if(Level(model,6,installed[6])>0 && new[]{1,2,5,11,23,24}.Contains(index)) return true;
        uint key=GameHash(slots[index].Key);
        for(int i=0;i<installed.Length;i++)
        {
            if(installed[i]==0) continue;
            Part part=Find(model,i,installed[i]);
            if(part!=null && part.Has(0xe80a3b62,key)) return true;
        }
        return false;
    }

    internal void Apply(UndergroundSave save,int carSlot,int index,uint hash)
    {
        if(!save.HasCar(carSlot)||save.Locked(carSlot)) throw new InvalidDataException("Dolu ve açık bir araç yuvası seç.");
        uint model=save.Model(carSlot);
        Part selected=Selectable(model,index).FirstOrDefault(part=>part.Hash==hash);
        if(selected==null) throw new InvalidDataException("Bu parça seçili araç ve kategoriyle uyumlu değil.");
        uint[] visual=save.ReadVisual(carSlot);
        if(Hidden(model,visual,index)) throw new InvalidDataException("Takılı parçalar bu yuvayı kapatıyor.");
        visual[index]=hash;
        if(index==29) visual[30]=hash;
        if(index==34)
            for(int i=35;i<=46;i++) visual[i]=HashOf(Options(model,i).FirstOrDefault(part=>part.Level==0));
        if(index==9)
        {
            visual[25]=HashOf(Find(model,25,selected.Attribute("HOODUNDER"))??Options(model,25).FirstOrDefault());
            if(selected.Attribute("CARBONFIBRE")!=0) ClearVinyls(model,visual,part=>part.Variant==20);
        }
        if(index==6) ApplyWidebody(model,visual,selected);
        if((index==6||index==93)&&Level(model,93,visual[93])>0)
        {
            bool wide=Level(model,6,visual[6])>0||index==6;
            ClearVinyls(model,visual,part=>wide?part.Variant!=20:new[]{14,15,21,22,23,24,25,26}.Contains(part.Variant));
        }
        byte[] flags=null;
        if(new[]{1,2,6,11,12}.Contains(index))
        {
            flags=new byte[12];
            int[] slotIndices={1,11,2,12};
            bool wide=Level(model,6,visual[6])>0;
            for(int i=0;i<slotIndices.Length;i++)
            {
                int slot=slotIndices[i], level=wide?3:Math.Min(3,Level(model,slot,visual[slot]));
                if(level>0) flags[i*3+level-1]=1;
            }
        }
        save.WriteVisual(carSlot,visual,flags);
    }

    private void ApplyWidebody(uint model,uint[] visual,Part selected)
    {
        bool wide=selected.Level!=0;
        string prefix=cars[model]+"_";
        string[] doors={"LEFT","RIGHT","PANEL_LEFT","PANEL_RIGHT","SILL_LEFT","SILL_RIGHT"};
        for(int i=0;i<doors.Length;i++)
        {
            int index=17+i;
            uint hash=wide?GameHash(prefix+"KITW0"+selected.Variant+"_DOOR_"+doors[i]):0;
            visual[index]=HashOf(Options(model,index).FirstOrDefault(part=>!wide||part.Hash==hash));
        }
        if(!wide) return;
        string[] decals={"LEFT_DOOR","RIGHT_DOOR","LEFT_QUARTER","RIGHT_QUARTER"};
        for(int i=0;i<decals.Length;i++)
            visual[59+i]=HashOf(Find(model,59+i,GameHash(prefix+"WIDE"+selected.Variant+"_DECAL_"+decals[i]+"_RECT_MEDIUM")));
    }

    private void ClearVinyls(uint model,uint[] visual,Predicate<Part> predicate)
    {
        for(int i=64;i<=67;i++)
        {
            Part part=Find(model,i,visual[i]);
            if(part!=null&&predicate(part)) visual[i]=0;
        }
    }

    private static uint HashOf(Part part) { return part==null?0:part.Hash; }
}
