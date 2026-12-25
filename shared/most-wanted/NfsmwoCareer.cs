using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

internal sealed class CareerStage
{
    private static readonly int[] Boundaries = {
        0x34, 0x4034, 0x4038, 0x4039, 0x403D, 0x429D, 0x42B9, 0x5241,
        0x5241, 0x5739, 0x5B41, 0x5B42, 0x5B62, 0x5B64
    };
    private readonly byte[][] blocks;
    private readonly uint bounty;
    internal readonly int Rank;
    internal readonly string Variant;

    private CareerStage(byte[][] blocks, uint bounty, int rank, string variant)
    {
        this.blocks = blocks;
        this.bounty = bounty;
        Rank = rank;
        Variant = variant;
    }

    public sealed class StageDocument
    {
        public string kind { get; set; }
        public int schema_version { get; set; }
        public string snapshot_id { get; set; }
        public int stage_bin { get; set; }
        public string variant { get; set; }
        public long donor_total_bounty { get; set; }
        public StageBlock[] spans { get; set; }
    }

    public sealed class StageBlock
    {
        public int start { get; set; }
        public int end { get; set; }
        public string normalized_hex { get; set; }
    }

    internal static string TemplateName(int rank, string variant)
    {
        return "stage" + rank.ToString("D2") + "_" + variant;
    }

    internal static CareerStage Read(string json, int rank, string variant)
    {
        if (rank < 1 || rank > 15 || (variant != "chapter_start" && variant != "boss_ready") || json.Length > 100000)
            throw new InvalidDataException("Geçerli bir Blacklist aşaması seç.");
        var doc = new JavaScriptSerializer { MaxJsonLength = 100000 }.Deserialize<StageDocument>(json);
        if (doc == null || doc.kind != "career_stage_snapshot_v1" || doc.schema_version != 1 ||
            doc.stage_bin != rank || doc.variant != variant || doc.snapshot_id != TemplateName(rank, variant) ||
            doc.donor_total_bounty < 0 || doc.donor_total_bounty > uint.MaxValue ||
            doc.spans == null || doc.spans.Length * 2 != Boundaries.Length)
            throw new InvalidDataException("Şablon seçtiğin rakip veya aşamayla eşleşmiyor.");

        var blocks = new byte[doc.spans.Length][];
        for (int i = 0; i < blocks.Length; i++)
        {
            var span = doc.spans[i];
            if (span == null || span.start != Boundaries[i * 2] || span.end != Boundaries[i * 2 + 1] ||
                span.normalized_hex == null || span.normalized_hex.Length != (span.end - span.start) * 2)
                throw new InvalidDataException("Şablondaki kariyer alanları tanınmadı.");
            blocks[i] = new byte[span.end - span.start];
            for (int offset = 0; offset < blocks[i].Length; offset++)
                blocks[i][offset] = Convert.ToByte(span.normalized_hex.Substring(offset * 2, 2), 16);
        }
        if (blocks[1][0] != rank || !ValidGameBlock(blocks[0], 0))
            throw new InvalidDataException("Şablonun kariyer bütünlüğü doğrulanamadı.");
        return new CareerStage(blocks, (uint)doc.donor_total_bounty, rank, variant);
    }

    private static bool ValidGameBlock(byte[] data, int offset)
    {
        int start = offset + 16;
        if (data[start] != 'G' || data[start + 1] != 'a' || data[start + 2] != 'm' || data[start + 3] != 'e')
            return false;
        using (var md5 = MD5.Create())
            return md5.ComputeHash(data, start, 0x4034 - 0x44).SequenceEqual(data.Skip(offset).Take(16));
    }

    internal byte[] Apply(byte[] source)
    {
        SaveMoney.Read(source);
        if (!ValidGameBlock(source, 0x34))
            throw new InvalidDataException("Seçili kaydın kariyer bölümü doğrulanamadı.");
        var garage = SaveMoney.GarageSlots(source).ToArray();
        if (!SaveMoney.ActiveGarageSlot(source, garage).HasValue)
            throw new InvalidDataException("Geçerli bir aktif kariyer aracı gerekiyor.");

        var updated = (byte[])source.Clone();
        for (int i = 0; i < blocks.Length; i++)
            Buffer.BlockCopy(blocks[i], 0, updated, Boundaries[i * 2], blocks[i].Length);
        const int soldBounty = 0xE865;
        uint sold = BitConverter.ToUInt32(source, soldBounty);
        long total = garage.Sum(at => (long)BitConverter.ToUInt32(source, at + 0x10)) + sold;
        if (bounty > total)
            Buffer.BlockCopy(BitConverter.GetBytes(sold + (uint)(bounty - total)), 0, updated, soldBounty, 4);
        SaveMoney.RefreshIntegrity(updated);
        return updated;
    }
}
