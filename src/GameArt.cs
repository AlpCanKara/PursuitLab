using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

// Reads the Underground 2 icons from the player's own installation, so they need not be
// distributed with Pursuit Lab. They are kept as PNG files in the player's local data folder.
internal static class GameArt
{
    // Icon key and the hash the game stores for the texture, in GLOBALB.BUN or FrontB.
    private static readonly Dictionary<uint,string> Wanted=new Dictionary<uint,string>
    {
        {0xB802F10E,"body"},{0xBAA23A28,"brakes"},{0xB0C46023,"cat_visual"},{0x3975BFAE,"circuit"},{0x9574FA59,"drag"},
        {0x441467B4,"drift"},{0x502ABEED,"ecu"},{0xC15C94E6,"engine"},{0xB1D63A5A,"mail"},{0x22F2CEAB,"milestone_main"},
        {0x03704F3D,"nav_career"},{0x9C0A19E0,"nav_garage"},{0x6B303856,"nav_profile"},{0x8ADA6FD4,"nav_save"},
        {0xFE1E723E,"nav_tuning"},{0x9701BDE4,"nitrous"},{0x2287E063,"open"},{0xC56D3032,"performance"},{0x845E43CC,"reset"},
        {0x228B7E32,"save"},{0x8244F164,"shop"},{0xD1D9D8A4,"speedtrap"},{0x7A9B397A,"sponsor"},{0xE97F8A5B,"sprint"},
        {0x13A4CEEB,"streetx"},{0x178475E7,"suspension"},{0x06E8E477,"tires"},{0x01A29FFA,"transmission"},{0x06EF789C,"turbo"},
        {0xC5FA3835,"url"},{0xEA57D2C4,"weight"}
    };
    private const int MaximumFile=64*1024*1024;
    private static readonly Dictionary<string,byte[]> icons=new Dictionary<string,byte[]>();
    internal static event Action Changed;

    internal static int Count { get { return icons.Count; } }
    internal static int Total { get { return Wanted.Count; } }
    internal static bool Has(string key) { return icons.ContainsKey(key); }
    internal static Stream Open(string key) { return new MemoryStream(icons[key],false); }

    // Icons are decoration: whatever goes wrong here, the app opens without them.
    internal static void Load(string cache,string game)
    {
        try
        {
            string folder=Path.Combine(cache,"icons");
            foreach(string key in Wanted.Values)
            {
                string file=Path.Combine(folder,key+".png");
                if(File.Exists(file)&&new FileInfo(file).Length<256*1024)icons[key]=File.ReadAllBytes(file);
            }
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        if(icons.Count<Wanted.Count)Import(cache,game);
    }

    internal static void Import(string cache,string game)
    {
        var found=new Dictionary<string,byte[]>();
        foreach(string name in new[]{@"GLOBAL\GLOBALB.BUN",@"FRONTEND\FrontB.lzc",@"FRONTEND\FrontB.bun"})
        {
            try
            {
                var file=new FileInfo(Path.Combine(game,name));
                if(file.Exists&&file.Length>16&&file.Length<=MaximumFile)
                    Scan(Expand(File.ReadAllBytes(file.FullName)),found);
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            catch(ArgumentException){}
            catch(IndexOutOfRangeException){}
            catch(OverflowException){}
            catch(ExternalException){}
        }
        if(found.Count==0)return;
        foreach(var pair in found)icons[pair.Key]=pair.Value;
        try
        {
            string folder=Path.Combine(cache,"icons");
            Directory.CreateDirectory(folder);
            foreach(var pair in found)File.WriteAllBytes(Path.Combine(folder,pair.Key+".png"),pair.Value);
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        if(Changed!=null)Changed();
    }

    // The game's JDLZ compression; other data is returned as it is.
    internal static byte[] Expand(byte[] data)
    {
        if(data.Length<16||BitConverter.ToUInt32(data,0)!=0x5A4C444A)return data;
        int length=BitConverter.ToInt32(data,8);
        if(length<0||length>MaximumFile)throw new InvalidDataException("JDLZ");
        var output=new byte[length];
        int from=16,to=0,flags=1,kinds=1;
        while(from<data.Length&&to<length)
        {
            if(flags==1)flags=data[from++]|0x100;
            if(kinds==1)kinds=data[from++]|0x100;
            if((flags&1)!=0)
            {
                int first=data[from],second=data[from+1],count,distance;
                from+=2;
                if((kinds&1)!=0){count=(second|(first&0xF0)<<4)+3;distance=(first&0x0F)+1;}
                else{count=(first&0x1F)+3;distance=(second|(first&0xE0)<<3)+17;}
                for(int i=0;i<count&&to<length;i++,to++)output[to]=output[to-distance];
                kinds>>=1;
            }
            else output[to++]=data[from++];
            flags>>=1;
        }
        return output;
    }

    private sealed class Chunk { internal uint Id; internal int Start,Length; }

    private static IEnumerable<Chunk> Chunks(byte[] data,int start,int end)
    {
        while(start+8<=end)
        {
            var chunk=new Chunk{Id=BitConverter.ToUInt32(data,start),Start=start+8,Length=BitConverter.ToInt32(data,start+4)};
            if(chunk.Length<0||chunk.Length>end-chunk.Start)yield break;
            yield return chunk;
            start=chunk.Start+chunk.Length;
        }
    }

    // Texture pack: 0xB3300000 holds the texture table (0x33310004, 0x7C bytes each), their
    // formats (0x33310005, 0x20 bytes each) and the pixels (0x33320002, after 120 bytes).
    private static void Scan(byte[] data,Dictionary<string,byte[]> found)
    {
        foreach(var pack in Chunks(data,0,data.Length).Where(chunk=>chunk.Id==0xB3300000))
        {
            var parts=Chunks(data,pack.Start,pack.Start+pack.Length).Where(chunk=>chunk.Id>=0x80000000)
                .SelectMany(chunk=>Chunks(data,chunk.Start,chunk.Start+chunk.Length)).ToList();
            var table=parts.FirstOrDefault(chunk=>chunk.Id==0x33310004);
            var formats=parts.FirstOrDefault(chunk=>chunk.Id==0x33310005);
            var pixels=parts.FirstOrDefault(chunk=>chunk.Id==0x33320002);
            if(table==null||formats==null||pixels==null)continue;
            for(int i=0;i<table.Length/0x7C&&i<formats.Length/0x20;i++)
            {
                int row=table.Start+i*0x7C;
                string key;
                if(!Wanted.TryGetValue(BitConverter.ToUInt32(data,row+0x24),out key)||found.ContainsKey(key))continue;
                int offset=BitConverter.ToInt32(data,row+0x30);
                if(offset<0||offset>pixels.Length-120)continue;
                var png=Picture(data,pixels.Start+120+offset,data,row,data,formats.Start+i*0x20,false);
                if(png!=null)found.Add(key,png);
            }
        }
    }

    internal static string Text(byte[] data,int start,int length)
    {
        string text=Encoding.ASCII.GetString(data,start,length);
        int end=text.IndexOf('\0');
        return end<0?text:text.Substring(0,end);
    }

    // One texture as PNG, or null when it is not of a kind used for these pictures.
    // crop: leave out the empty border around the picture.
    internal static byte[] Picture(byte[] data,int at,byte[] table,int row,byte[] formats,int format,bool crop)
    {
        int width=BitConverter.ToUInt16(table,row+0x44),height=BitConverter.ToUInt16(table,row+0x46);
        uint kind=BitConverter.ToUInt32(formats,format+20);
        if(width<4||height<4||width>512||height>512||width%4!=0||height%4!=0)return null;
        if(kind==0x33545844&&data.Length-at>=width*height)return Png(Dxt3(data,at,width,height),width,height,crop);
        if(kind!=21||data.Length-at<width*height*4)return null;
        var bgra=new byte[width*height*4];
        Buffer.BlockCopy(data,at,bgra,0,bgra.Length);
        return Png(bgra,width,height,crop);
    }

    // 16 bytes for each block of 4 x 4 pixels.
    private static byte[] Dxt3(byte[] data,int at,int width,int height)
    {
        var bgra=new byte[width*height*4];
        var palette=new int[4,3];
        for(int top=0;top<height;top+=4)
            for(int left=0;left<width;left+=4,at+=16)
            {
                for(int c=0;c<2;c++)
                {
                    int packed=BitConverter.ToUInt16(data,at+8+c*2);
                    palette[c,0]=(packed&31)*255/31;palette[c,1]=(packed>>5&63)*255/63;palette[c,2]=(packed>>11)*255/31;
                }
                for(int c=0;c<3;c++)
                {
                    palette[2,c]=(2*palette[0,c]+palette[1,c])/3;
                    palette[3,c]=(palette[0,c]+2*palette[1,c])/3;
                }
                uint picks=BitConverter.ToUInt32(data,at+12);
                for(int i=0;i<16;i++)
                {
                    int pixel=((top+i/4)*width+left+i%4)*4,pick=(int)(picks>>i*2&3);
                    for(int c=0;c<3;c++)bgra[pixel+c]=(byte)palette[pick,c];
                    bgra[pixel+3]=(byte)((data[at+i/2]>>i%2*4&15)*17);
                }
            }
        return bgra;
    }

    private static byte[] Png(byte[] bgra,int width,int height,bool crop)
    {
        var bounds=new Rectangle(0,0,width,height);
        if(crop)
        {
            int left=width,top=height,right=0,bottom=0;
            for(int y=0;y<height;y++)
                for(int x=0;x<width;x++)
                {
                    if(bgra[(y*width+x)*4+3]<=16)continue;
                    left=Math.Min(left,x);top=Math.Min(top,y);
                    right=Math.Max(right,x+1);bottom=Math.Max(bottom,y+1);
                }
            if(right<=left)return null;
            bounds=Rectangle.FromLTRB(left,top,right,bottom);
        }
        using(var image=new Bitmap(width,height,PixelFormat.Format32bppArgb))
        using(var output=new MemoryStream())
        {
            var bits=image.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(bgra,0,bits.Scan0,bgra.Length);
            image.UnlockBits(bits);
            if(!crop)image.Save(output,ImageFormat.Png);
            else using(var part=image.Clone(bounds,PixelFormat.Format32bppArgb))part.Save(output,ImageFormat.Png);
            return output.ToArray();
        }
    }
}
