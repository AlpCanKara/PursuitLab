using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed class SmsLanguage
{
    private readonly Dictionary<uint,string> strings=new Dictionary<uint,string>();
    internal SmsLanguage(string path)
    {
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            if(file.Length<28||file.Length>4*1024*1024)throw Invalid();
            using(var reader=new BinaryReader(file))
            {
                var data=reader.ReadBytes((int)file.Length);
                if(BitConverter.ToUInt32(data,0)!=0x39000||BitConverter.ToUInt32(data,4)>data.Length-8)throw Invalid();
                int end=8+BitConverter.ToInt32(data,4),count=BitConverter.ToInt32(data,12);
                int index=BitConverter.ToInt32(data,16),text=BitConverter.ToInt32(data,20);
                if(count<1||index<16||text<index||text>end-8||count>(text-index)/8)throw Invalid();
                var encoding=Encoding.GetEncoding(1252);
                for(int i=0;i<count;i++)
                {
                    int at=8+index+i*8;
                    uint hash=BitConverter.ToUInt32(data,at),offset=BitConverter.ToUInt32(data,at+4);
                    if(offset>=end-8-text)throw Invalid();
                    int start=8+text+(int)offset;
                    int stop=Array.IndexOf(data,(byte)0,start,end-start);
                    if(stop<0)throw Invalid();
                    strings[hash]=encoding.GetString(data,start,stop-start);
                }
            }
        }
    }

    internal string Lookup(string key,string suffix)
    {
        if(string.IsNullOrEmpty(key))return null;
        string value;
        if(strings.TryGetValue(Hash(key+suffix),out value))return value;
        return strings.TryGetValue(Hash("SMS_"+key+suffix),out value)?value:null;
    }

    private static uint Hash(string key)
    {
        uint result=uint.MaxValue;
        foreach(char c in key.ToUpperInvariant())result=unchecked(result*33+c);
        return result;
    }

    private static InvalidDataException Invalid()
    {
        return new InvalidDataException("Underground 2 dil tablosu okunamadı.");
    }
}
