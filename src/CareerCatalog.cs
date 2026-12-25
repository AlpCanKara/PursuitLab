using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal sealed partial class CareerCatalog
{
    internal sealed class Goal
    {
        internal uint Hash;
        internal string Name;
        internal int Stage,Kind;
        internal bool Special;
    }

    private sealed class Shop
    {
        internal uint Hash,Requirement;
        internal int Stage,Gate;
        internal string Name;
        internal bool NeedsDiscovery;
    }

    private const int CountAt=0xa179, EventsAt=0xa17d, Capacity=384, StageAt=0x9962, StageStride=0x101;
    private readonly uint[] finals=new uint[6];
    private readonly List<Goal> goals=new List<Goal>();
    private readonly List<Shop> shops=new List<Shop>();
    internal readonly Dictionary<uint,string> SmsNames=new Dictionary<uint,string>();
    internal IEnumerable<Goal> Goals { get { return goals; } }

    internal CareerCatalog(byte[] bytes)
    {
        var top=FindChunk(bytes,0,bytes.Length,0,0x80034a10u);
        if(top.Count==0) throw Invalid("Ana kariyer verisi bulunamadı.");
        var chunks=new Dictionary<uint,ArraySegment<byte>>();
        for(int at=top.Offset;at<top.Offset+top.Count;)
        {
            int next=ChunkEnd(bytes,at,top.Offset+top.Count);
            uint id=U32(bytes,at);
            if(chunks.ContainsKey(id)) throw Invalid("Kariyer tablosu yineleniyor.");
            chunks.Add(id,new ArraySegment<byte>(bytes,at+8,next-at-8));
            at=next;
        }
        var strings=Table(chunks,0x34a1d,1);
        var hashes=new HashSet<uint>();
        var sms=Table(chunks,0x34a17,20);
        for(int at=sms.Offset;at<sms.Offset+sms.Count;at+=20)
        {
            int position=BitConverter.ToUInt16(bytes,at);
            string name=StringAt(bytes,strings,position);
            uint hash=uint.MaxValue;
            foreach(char c in name.ToUpperInvariant())hash=unchecked(hash*33+c);
            if(hash==0||SmsNames.ContainsKey(hash))throw Invalid("SMS tanımı doğrulanamadı.");
            SmsNames.Add(hash,name);
        }
        var events=Table(chunks,0x34a11,0x88);
        for(int at=events.Offset;at<events.Offset+events.Count;at+=0x88)
        {
            uint hash=U32(bytes,at+8);
            int stage=bytes[at+0x37],kind=bytes[at+0x34];
            if(hash==0||!hashes.Add(hash)||stage>5||kind>3) throw Invalid("Kariyer etkinliği doğrulanamadı.");
            goals.Add(new Goal{Hash=hash,Stage=stage,Kind=kind,Special=bytes[at+0x0d]==1,
                Name=StringAt(bytes,strings,BitConverter.ToUInt16(bytes,at))});
        }
        var stages=Table(chunks,0x34a18,0x50);
        if(stages.Count!=6*0x50) throw Invalid("Altı aşamalı kariyer kataloğu gerekli.");
        for(int i=0;i<finals.Length;i++)
        {
            int at=stages.Offset+i*0x50;
            uint final=U32(bytes,at+0x28);
            if(bytes[at]!=i||final!=0&&!hashes.Contains(final)) throw Invalid("Aşama finali doğrulanamadı.");
            finals[i]=final;
        }
        var photos=Table(chunks,0x34a16,0x40);
        for(int at=photos.Offset;at<photos.Offset+photos.Count;at+=0x40)
        {
            uint hash=U32(bytes,at+0x20);
            int stage=bytes[at+0x25];
            if(hash==0||!hashes.Add(hash)||stage>5) throw Invalid("Fotoğraf hedefi doğrulanamadı.");
            goals.Add(new Goal{Hash=hash,Name="Fotoğraf "+(goals.Count(goal=>goal.Kind==4)+1),Kind=4,Stage=stage});
        }
        var shopData=Table(chunks,0x34a12,0xa0);
        for(int at=shopData.Offset;at<shopData.Offset+shopData.Count;at+=0xa0)
        {
            int type=bytes[at+0x50],gate=bytes[at+0x9c],stage=bytes[at+0x9d];
            if(type<1||type>5)continue;
            uint hash=U32(bytes,at+0x38);
            if(hash==0||!hashes.Add(hash)||stage>5||gate>4) throw Invalid("Dükkân koşulları doğrulanamadı.");
            string[] types={"","Performans","Gövde","Boya","Bayii","Özel donanım"};
            string name=ReadFixedName(bytes,at+0x40,16);
            shops.Add(new Shop{Hash=hash,Stage=stage,Gate=gate,Requirement=U32(bytes,at+0x74),
                Name=types[type]+" · "+name,NeedsDiscovery=bytes[at+0x51]!=0});
        }
        ReadAccessTables(bytes,chunks);
    }

    private static ArraySegment<byte> FindChunk(byte[] bytes,int start,int end,int depth,uint target)
    {
        if(depth>24) throw Invalid("Oyun kataloğu katman sınırını aşıyor.");
        for(int at=start;at<end;)
        {
            int next=ChunkEnd(bytes,at,end);
            uint id=U32(bytes,at);
            if(id==target) return new ArraySegment<byte>(bytes,at+8,next-at-8);
            if((id&0x80000000u)!=0)
            {
                var nested=FindChunk(bytes,at+8,next,depth+1,target);
                if(nested.Count>0) return nested;
            }
            at=next;
        }
        return default(ArraySegment<byte>);
    }

    private static string StringAt(byte[] bytes,ArraySegment<byte> strings,int position)
    {
        if(position<0||position>=strings.Count)throw Invalid("Katalog adı bulunamadı.");
        int start=strings.Offset+position;
        int end=Array.IndexOf(bytes,(byte)0,start,strings.Count-position);
        if(end<=start)throw Invalid("Katalog adı eksik.");
        return Encoding.GetEncoding(1252).GetString(bytes,start,end-start);
    }

    private static int ChunkEnd(byte[] bytes,int at,int end)
    {
        if(end-at<8||U32(bytes,at+4)>end-at-8) throw Invalid("Oyun kataloğu eksik.");
        return at+8+(int)U32(bytes,at+4);
    }

    private static ArraySegment<byte> Table(Dictionary<uint,ArraySegment<byte>> chunks,uint id,int stride)
    {
        ArraySegment<byte> table;
        if(!chunks.TryGetValue(id,out table)||table.Count==0||table.Count%stride!=0) throw Invalid("Kariyer tablosu eksik.");
        return table;
    }

    internal static Dictionary<uint,int> Saved(byte[] save)
    {
        if(!UndergroundSave.Recognizes(save)||U32(save,0xa175)>6||U32(save,CountAt)>Capacity)
            throw Invalid("Kayıttaki kariyer etkinlikleri doğrulanamadı.");
        var events=new Dictionary<uint,int>();
        for(int i=0;i<U32(save,CountAt);i++)
        {
            int at=EventsAt+i*8;
            uint hash=U32(save,at);
            if(hash==0||events.ContainsKey(hash)) throw Invalid("Kayıtta eksik veya yinelenen etkinlik var.");
            events.Add(hash,at);
        }
        return events;
    }

    internal static bool IsComplete(byte[] save,Dictionary<uint,int> events,uint hash)
    {
        int at;
        return events.TryGetValue(hash,out at)&&save[at+6]==1;
    }

    private static int Ensure(byte[] save,Dictionary<uint,int> events,uint hash)
    {
        int at;
        if(events.TryGetValue(hash,out at)) return at;
        if(events.Count>=Capacity) throw Invalid("Kayıtta yeni etkinlik için boş yer yok.");
        at=EventsAt+events.Count*8;
        Array.Clear(save,at,8);
        Put(save,at,hash);
        events.Add(hash,at);
        Put(save,CountAt,(uint)events.Count);
        return at;
    }

    private static IEnumerable<int> ResultSlots(int stage,int kind)
    {
        int rel=kind==1?0x8c:kind==2?0x9c:0, count=kind==1?4:kind==2?10:35;
        int start=StageAt+stage*StageStride+rel;
        return Enumerable.Range(0,count).Select(i=>start+i*4);
    }

    private static void CompleteGoal(byte[] save,Dictionary<uint,int> events,Goal goal)
    {
        int at=Ensure(save,events,goal.Hash);
        save[at+4]=(byte)(goal.Kind==4?2:1);
        save[at+6]=1;
        if(goal.Kind==4||goal.Kind==0||goal.Kind==3&&goal.Special) return;
        var slots=ResultSlots(goal.Stage,goal.Kind);
        if(slots.Any(index=>U32(save,index)==goal.Hash)) return;
        int empty=slots.FirstOrDefault(index=>U32(save,index)==0);
        if(empty!=0) Put(save,empty,goal.Hash);
    }

    internal int NewlyDiscovered(byte[] before,byte[] after)
    {
        var old=Saved(before);
        var next=Saved(after);
        return shops.Count(shop=>{
            int a,b;
            return (!old.TryGetValue(shop.Hash,out a)||before[a+4]!=1) &&
                next.TryGetValue(shop.Hash,out b)&&after[b+4]==1;
        });
    }

    internal int EligibleShops(byte[] save)
    {
        return Discoverable(save,Saved(save)).Count();
    }

    private IEnumerable<Shop> Discoverable(byte[] save,Dictionary<uint,int> events)
    {
        foreach(var shop in shops)
        {
            int at;
            if(!shop.NeedsDiscovery || events.TryGetValue(shop.Hash,out at)&&save[at+4]==1)continue;
            if(ShopGate(save,events,shop,false)==null)yield return shop;
        }
    }

    internal byte[] Discover(byte[] original,bool all=false)
    {
        var save=(byte[])original.Clone();
        var events=Saved(save);
        var selected=all?shops.Where(shop=>shop.NeedsDiscovery):Discoverable(save,events);
        foreach(var shop in selected.ToArray())
            save[Ensure(save,events,shop.Hash)+4]=1;
        return save;
    }

    internal byte[] Complete(byte[] original,uint? hash)
    {
        var save=(byte[])original.Clone();
        var events=Saved(save);
        if(hash.HasValue)
        {
            var goal=goals.SingleOrDefault(item=>item.Hash==hash.Value);
            if(goal==null || goal.Stage>U32(save,0xa175)) throw Invalid("Bu etkinlik etkin kariyer aşamasına henüz ulaşmadı.");
            CompleteGoal(save,events,goal);
            return save;
        }
        foreach(var goal in goals) CompleteGoal(save,events,goal);
        for(int stage=0;stage<finals.Length;stage++)
        {
            if(finals[stage]!=0&&!IsComplete(save,events,finals[stage])) throw Invalid("Bir aşama finali doğrulanamadı.");
            int at=StageAt+stage*StageStride+0xfc;
            save[at]=1;
            Put(save,at+1,(uint)stage);
        }
        Put(save,0xa175,6);
        return Discover(save);
    }

    private static InvalidDataException Invalid(string message){return new InvalidDataException(message);}
    private static uint U32(byte[] data,int at){return BitConverter.ToUInt32(data,at);}
    private static void Put(byte[] data,int at,uint value){Buffer.BlockCopy(BitConverter.GetBytes(value),0,data,at,4);}
}
