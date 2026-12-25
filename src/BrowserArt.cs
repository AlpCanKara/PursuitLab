using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Reads the Most Wanted icons and rival portraits from the game files the browser version keeps
// on the player's own computer (next to the saves SaveScan finds), so they need not be
// distributed with Pursuit Lab. Found pictures are kept as PNG files in the local data folder.
internal static class BrowserArt
{
    // Picture, texture hash and the kind of texture pack to take it from: the same hash can be a
    // different drawing in another pack.
    private static readonly string[] Icons=
    {
        "nav_career 03704F3D F","nav_garage 9C0A19E0 F","nav_junkman FF5D3B69 F","nav_profile 2FD8B206 F",
        "nav_save 228B7E32 F","nav_tuning 483238FD I","cat_bonus_markers BDAA5794 F","cat_parts 73272ED2 F",
        "cat_performance C61C8D3A F","cat_police 3787231C D","cat_unknown 39949433 G","cat_visual E69D4F7C F",
        "checksums 696AE039 F","open 2287E063 F","perf_brakes 4887F351 F","perf_engine 4F424E0F F",
        "perf_nos 6FEA04C8 F","perf_supercharger 630071E4 F","perf_suspension 00190EB6 F","perf_tires 7373F1EF F",
        "perf_transmission D142D3E3 F","perf_turbo 12FE30A5 F","pink_slip 67E2461D F","pol_badge 67E2461D F",
        "pol_impound_release 189F4EF0 F","pol_impound_strike B06C3D98 F","pol_jail 28D4FE33 F","pol_money 28D128D2 F",
        "reset B295A6B6 I","save 228B7E32 F","vis_body AF393DBA F","vis_decal A9135927 F","vis_gauge 8BA602FC F",
        "vis_hood F375276E F","vis_rims C19491CC F","vis_roof 25A4375E F","vis_spoiler C51A4F62 F",
        "vis_spray 0DB89E17 F","vis_vinyl D35F04C0 F","blacklist_top_15 2C14AC23 F","boss_race_key_2 68A29A8B G",
        "bounty 021A4B0C F","circuit E9638D3E G","cops_damaged 88E8DE9E G","cops_taken_out 0FE608E6 G",
        "cost_to_state 87807869 G","drag AAAB31E9 G","heat C30EA0A9 F","infractions 6784A80E G",
        "lap_knockout 3A015595 G","milestone_main D807E9B3 F","pursuit_bounty B4E6456B G",
        "pursuit_duration 8C76CD0F G","pursuit_maxtime 831B7EBE G","pursuit_mintime 950FCEBC G",
        "race_events EFC9662E F","rival_race 9F562D57 I","roadblocks C43959D2 G","speedtrap 66C9A7B6 G",
        "spikestrips E621B2EF G","sprint 2521E5EB G","tollbooth 1A091045 G"
    };
    private static readonly Dictionary<string,char> Packs=new Dictionary<string,char>
    {
        {"FRONTENDTEXTURES",'F'},{"GLOBAL",'G'},{"GLOBALTEXTURES",'G'},{"GLOBALTEXTURESPC",'G'},{"MODEICON",'G'},
        {"INGAMETEXTURES",'I'},{"INGAME",'D'},{"HUDTEXTURESGLOBAL",'H'}
    };
    private const int LargestTable=1024*1024,LargestPicture=4*1024*1024;
    private static string folder;
    private static Task import;

    private sealed class Wanted { internal string Name; internal uint Hash; internal char Pack; }

    private static string FileOf(string name) { return Path.Combine(folder,name+".png"); }

    // Every picture this class knows, without the ones already kept.
    private static List<Wanted> Missing()
    {
        var all=Icons.Select(line=>line.Split(' ')).Select(part=>new Wanted{Name=part[0],Hash=Convert.ToUInt32(part[1],16),Pack=part[2][0]}).ToList();
        // The game names them RIVAL_01 to RIVAL_15; the hashes run on, with a gap at each new digit.
        for(int rank=1;rank<=15;rank++)
            all.Add(new Wanted{Name="rival_"+rank.ToString("D2")+"_hero_fg",Hash=0xF954383Du+(uint)(rank-1)+(rank>9?23u:0u),Pack='R'});
        return all.Where(item=>!File.Exists(FileOf(item.Name))).ToList();
    }

    // Looks for missing pictures in the background.
    internal static void Start(string cache)
    {
        folder=cache;
        var missing=Missing();
        if(missing.Count==0)return;
        import=Task.Run(()=>{
            foreach(string file in SaveScan.Run(null).GameFiles)
            {
                if(missing.Count==0)break;
                try{using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))Scan(stream,missing);}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
                catch(ArgumentException){}
                catch(IndexOutOfRangeException){}
                catch(OverflowException){}
                catch(ExternalException){}
            }
        });
    }

    // Gives the search a moment to finish before a Most Wanted page is shown.
    internal static void Wait()
    {
        try{if(import!=null)import.Wait(4000);}
        catch(AggregateException){}
        GameIcons.RetryMissing();
    }

    internal static Bitmap Read(string file)
    {
        if(folder==null||file!=Path.GetFileName(file))return null;
        try
        {
            string path=Path.Combine(folder,file);
            if(!File.Exists(path))return null;
            using(var stream=new MemoryStream(File.ReadAllBytes(path)))
            using(var image=Image.FromStream(stream))return new Bitmap(image);
        }
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        catch(ArgumentException){return null;}
    }

    private static void Keep(Wanted item,byte[] png,List<Wanted> missing)
    {
        Directory.CreateDirectory(folder);
        string temporary=FileOf(item.Name)+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllBytes(temporary,png);
            if(!File.Exists(FileOf(item.Name)))File.Move(temporary,FileOf(item.Name));
        }
        finally{File.Delete(temporary);}
        missing.Remove(item);
    }

    private static byte[] Part(Stream stream,long start,int length)
    {
        if(start<0||length<0||start+length>stream.Length)throw new InvalidDataException();
        var bytes=new byte[length];
        stream.Position=start;
        for(int at=0;at<length;)
        {
            int count=stream.Read(bytes,at,length-at);
            if(count==0)throw new EndOfStreamException();
            at+=count;
        }
        return bytes;
    }

    private struct Block { internal uint Id; internal long Start; internal int Length; }

    // Only the headers are read here: the files are large and most of them hold cars and tracks.
    private static List<Block> Blocks(Stream stream,long start,long end)
    {
        var found=new List<Block>();
        while(start+8<=end)
        {
            var header=Part(stream,start,8);
            var block=new Block{Id=BitConverter.ToUInt32(header,0),Start=start+8,Length=BitConverter.ToInt32(header,4)};
            if(block.Length<0||block.Length>end-block.Start)break;
            found.Add(block);
            start=block.Start+block.Length;
        }
        return found;
    }

    private static void Scan(Stream stream,List<Wanted> missing)
    {
        foreach(var pack in Blocks(stream,0,stream.Length).Where(block=>block.Id==0xB3300000))
        {
            var parts=Blocks(stream,pack.Start,pack.Start+pack.Length).Where(block=>block.Id>=0x80000000)
                .SelectMany(block=>Blocks(stream,block.Start,block.Start+block.Length)).ToList();
            var title=parts.FirstOrDefault(block=>block.Id==0x33310001);
            if(title.Length<36)continue;
            string name=GameArt.Text(Part(stream,title.Start,36),4,28);
            if(name=="RIVALS")Portraits(stream,pack.Start-8,parts.FirstOrDefault(block=>block.Id==0x33310003),missing);
            char kind;
            if(!Packs.TryGetValue(name,out kind))continue;
            var table=parts.FirstOrDefault(block=>block.Id==0x33310004);
            var formats=parts.FirstOrDefault(block=>block.Id==0x33310005);
            var pixels=parts.FirstOrDefault(block=>block.Id==0x33320002);
            if(table.Length==0||table.Length>LargestTable||formats.Length==0||formats.Length>LargestTable||pixels.Length==0)continue;
            var rows=Part(stream,table.Start,table.Length);
            var types=Part(stream,formats.Start,formats.Length);
            for(int i=0;i<rows.Length/0x7C&&i<types.Length/0x20;i++)
            {
                uint hash=BitConverter.ToUInt32(rows,i*0x7C+0x24);
                foreach(var item in missing.Where(item=>item.Hash==hash&&item.Pack==kind).ToList())
                {
                    int offset=BitConverter.ToInt32(rows,i*0x7C+0x30),size=BitConverter.ToInt32(rows,i*0x7C+0x38);
                    if(offset<0||size<16||size>LargestPicture)continue;
                    long left=pixels.Length-120L-offset;
                    if(left<size)continue;
                    var png=GameArt.Picture(Part(stream,pixels.Start+120+offset,size),0,rows,i*0x7C,types,i*0x20,false);
                    if(png!=null)Keep(item,png,missing);
                }
            }
        }
    }

    // The rivals are compressed one by one; each carries its own table row and format at its end.
    private static void Portraits(Stream stream,long pack,Block slots,List<Wanted> missing)
    {
        if(slots.Length==0||slots.Length>LargestTable)return;
        var list=Part(stream,slots.Start,slots.Length);
        for(int i=0;i+24<=list.Length;i+=24)
        {
            var item=missing.FirstOrDefault(wanted=>wanted.Pack=='R'&&wanted.Hash==BitConverter.ToUInt32(list,i));
            if(item==null)continue;
            int size=BitConverter.ToInt32(list,i+8);
            if(size<16||size>LargestPicture)continue;
            var data=GameArt.Expand(Part(stream,pack+BitConverter.ToUInt32(list,i+4),size));
            int tail=data.Length-0x9C;
            if(tail<0||BitConverter.ToUInt32(data,tail+0x24)!=item.Hash)continue;
            var png=GameArt.Picture(data,0,data,tail,data,tail+0x7C,true);
            if(png!=null)Keep(item,png,missing);
        }
    }
}
