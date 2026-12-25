using System;
using System.IO;
using System.Linq;

internal sealed class CarTemplate
{
    internal readonly string Name;
    internal readonly byte[][] Blocks;
    internal uint Model { get { return BitConverter.ToUInt32(Blocks[0],0x14); } }
    internal CarTemplate(string line)
    {
        string[] fields=line.Split('\t');
        if(fields.Length!=4) throw new InvalidDataException("Araç kataloğu kaydı eksik.");
        Name=fields[0];
        Blocks=fields.Skip(1).Select(Decode).ToArray();
        if(Blocks[0].Length<24 || Blocks[0].Length>0x120 ||
            Blocks[1].Length!=64 || Blocks[2].Length!=16 || Model==0)
            throw new InvalidDataException("Araç kataloğundaki veri doğrulanamadı.");
    }
    private static byte[] Decode(string value)
    {
        return Enumerable.Range(0,value.Length/2).Select(i=>Convert.ToByte(value.Substring(i*2,2),16)).ToArray();
    }
    public override string ToString() { return Name; }
}
