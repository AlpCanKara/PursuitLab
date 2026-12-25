using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal sealed class SmsInbox
{
    private const int Start=0xae9a,Stride=20,Capacity=256,CountAt=0xc29a,UnreadAt=0xc29e;

    internal sealed class Message
    {
        internal int Index;
        internal uint Hash;
        internal string Title,Key;
        internal bool Read,Actioned,Editable;
        internal bool Unread { get { return !Read&&!Actioned; } }
    }

    internal static Message[] Read(byte[] data,IDictionary<uint,string> names)
    {
        if(!UndergroundSave.Recognizes(data))throw Invalid();
        uint count=BitConverter.ToUInt32(data,CountAt);
        if(count>Capacity)throw Invalid();
        var messages=new Message[(int)count];
        for(int i=0;i<messages.Length;i++)
        {
            int at=Start+i*Stride;
            uint hash=BitConverter.ToUInt32(data,at);
            if(hash==0||data[at+4]>1)throw Invalid();
            string name=null;
            bool known=names!=null&&names.TryGetValue(hash,out name);
            bool actioned=data[at+6]==1;
            messages[i]=new Message{Index=i,Hash=hash,Key=name,Title=known?Friendly(name):"Mesaj "+hash.ToString("X8"),
                Read=data[at+4]==1,Actioned=actioned,Editable=known&&!actioned};
        }
        return messages;
    }

    internal static byte[] SetRead(byte[] data,IDictionary<uint,string> names,int? index,bool read)
    {
        var messages=Read(data,names);
        if(BitConverter.ToUInt32(data,UnreadAt)!=messages.Count(item=>item.Unread))throw Invalid();
        if(index.HasValue&&(index.Value<0||index.Value>=messages.Length||!messages[index.Value].Editable))
            throw new InvalidDataException("Bu mesajın okundu durumu düzenlenemiyor.");
        var updated=(byte[])data.Clone();
        int unread=0;
        foreach(var message in messages)
        {
            bool change=message.Editable&&(!index.HasValue||message.Index==index.Value);
            bool marked=change?read:message.Read;
            if(change)updated[Start+message.Index*Stride+4]=marked?(byte)1:(byte)0;
            if(!marked&&!message.Actioned)unread++;
        }
        Buffer.BlockCopy(BitConverter.GetBytes(unread),0,updated,UnreadAt,4);
        return updated;
    }

    private static string Friendly(string value)
    {
        string name=value.StartsWith("SMS_",StringComparison.OrdinalIgnoreCase)?value.Substring(4):value;
        return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant().Replace('_',' '));
    }

    private static InvalidDataException Invalid(){return new InvalidDataException("SMS kayıtları ve sayaçları doğrulanamadı.");}
}
