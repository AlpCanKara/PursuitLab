using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

// Save layout and event assignments verified by sprintstate/nfs-mw-save-editor.
internal sealed class BlacklistProgress
{
    internal sealed class Event
    {
        internal int Rank;
        internal uint? RaceHash;
        internal string Name, Icon, Detail;
        internal bool Done, Boss, Locked;
    }

    private sealed class Race
    {
        internal int Rank;
        internal bool Boss;
        internal string Id;
    }

    private static readonly Lazy<Dictionary<uint, Race>> RaceSchedule = new Lazy<Dictionary<uint, Race>>(LoadSchedule);
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    internal static readonly int[] RequiredWins = { 0, 9, 8, 8, 7, 7, 7, 7, 5, 5, 5, 5, 4, 4, 4, 3 };
    internal static readonly int[] RequiredGoals = { 0, 5, 5, 5, 5, 4, 4, 4, 4, 4, 4, 3, 3, 3, 3, 3 };
    internal static readonly int[] RequiredBounty = { 0, 10000000, 7550000, 5550000, 4050000, 3050000, 2300000, 1680000,
        1180000, 790000, 500000, 300000, 180000, 100000, 50000, 20000 };
    // Marker cards each rival offers after the chapter: six cards, the player takes two.
    // Ids are the game's marker ids (1-7 performance, 8-12 part, 13-14 visual,
    // 17 free bail, 18 pink slip, 19 cash, 20 impound strike, 21 impound release).
    // Offer table from sprintstate/nfs-mw-save-editor (core/blacklist_rewards.py, decoded
    // from gameplay.bin). Razor has none: his chapter ends in the Final Pursuit.
    private static readonly int[][] KnownRewards = {
        new int[0], new int[0],
        new[] {13, 4, 17, 18, 21, 14}, new[] {20, 17, 18, 11, 6, 12}, new[] {8, 19, 2, 18, 21, 14},
        new[] {20, 9, 4, 17, 18, 14}, new[] {19, 5, 17, 18, 11, 14}, new[] {17, 18, 21, 10, 6, 14},
        new[] {20, 8, 17, 18, 7, 10}, new[] {20, 9, 4, 18, 21, 13}, new[] {20, 5, 17, 18, 12, 9},
        new[] {19, 17, 18, 10, 6, 11}, new[] {20, 8, 4, 18, 21, 14}, new[] {19, 19, 13, 18, 7, 8},
        new[] {20, 19, 5, 9, 18, 14}, new[] {1, 19, 17, 18, 11, 14}
    };

    // Marker-select order: bonus cards, then visual, part, performance. Stable, so
    // repeated categories keep the vault's own order.
    internal static int MarkerGroup(int marker)
    {
        if (marker >= 17) return 0;
        if (marker >= 13) return 1;
        if (marker >= 8) return 2;
        return 3;
    }

    internal int Current;
    internal bool Endgame;
    internal long Bounty;
    internal Event[] Races, Goals;
    internal bool Defeated(int rank) { return Current > 0 && (Endgame || rank > Current); }
    internal static int[] RewardOffers(int rank)
    {
        return KnownRewards[rank].Select((marker, i) => new { marker, i })
            .OrderBy(x => MarkerGroup(x.marker)).ThenBy(x => x.i).Select(x => x.marker).ToArray();
    }

    internal static BlacklistProgress Read(byte[] save)
    {
        var progress = new BlacklistProgress();
        if (save == null || save.Length != 63596) return progress;
        int rank = save[0x4038];
        if (rank < 1 || rank > 15) return progress;
        progress.Current = rank;
        progress.Endgame = (BitConverter.ToUInt16(save, 0x4040) & 0x1000) != 0;
        progress.Bounty = SaveMoney.GarageSlots(save).Sum(at => (long)BitConverter.ToUInt32(save, at + 0x10))
            + BitConverter.ToUInt32(save, 0xE865);
        progress.Races = ReadRaces(save, rank);
        progress.Goals = ReadGoals(save);
        return progress;
    }

    private static Dictionary<uint, Race> LoadSchedule()
    {
        var result = new Dictionary<uint, Race>();
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("career-races.tsv"))
        {
            if (stream == null) return result;
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    var fields = line.Split('\t');
                    result.Add(uint.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                        new Race { Rank = int.Parse(fields[1]), Boss = fields[2] == "1", Id = fields[3] });
                }
            }
        }
        return result;
    }

    private const int RaceStart = 0x42c1, RaceStride = 16, RaceCount = 248;
    private const byte RaceDoneMask = 0x0a;

    internal static void CompleteRaces(byte[] save, IEnumerable<uint> hashes)
    {
        int rank = save[0x4038];
        var schedule = RaceSchedule.Value;
        var offsets = new List<int>();
        foreach (uint hash in hashes)
        {
            Race race;
            if (!schedule.TryGetValue(hash, out race) || race.Rank != rank || race.Boss ||
                (BitConverter.ToUInt16(save, 0x4040) & 0x1000) != 0)
                throw new InvalidDataException("Sadece kayıttaki rakibin normal yarışları düzenlenebilir.");
            var matching = Enumerable.Range(0, RaceCount).Select(i => RaceStart + RaceStride * i)
                .Where(at => BitConverter.ToUInt32(save, at) == hash).ToArray();
            if (matching.Length != 1)
                throw new InvalidDataException("Yarış kaydı tek bir etkinlikle eşleştirilemedi.");
            offsets.Add(matching[0] + 4);
        }
        foreach (int at in offsets) save[at] |= RaceDoneMask;
    }

    private static Event[] ReadRaces(byte[] save, int currentRank)
    {
        var schedule = RaceSchedule.Value;
        var entries = new List<Event>();
        var matched = new HashSet<uint>();
        for (int i = 0; i < RaceCount; i++)
        {
            int offset = RaceStart + RaceStride * i;
            uint hash = BitConverter.ToUInt32(save, offset);
            Race race;
            if (!schedule.TryGetValue(hash, out race)) continue;
            if (!matched.Add(hash)) return null;
            uint flags = BitConverter.ToUInt32(save, offset + 4);
            string title, icon;
            switch (race.Id.Split('.')[1])
            {
                case "1": title = "Tur yarışı"; icon = "circuit"; break;
                case "2": title = "Sprint"; icon = "sprint"; break;
                case "3": title = "Elemeli tur"; icon = "lap_knockout"; break;
                case "4": title = "Kontrol noktası"; icon = "tollbooth"; break;
                case "5": title = "Hız kamerası"; icon = "speedtrap"; break;
                case "7": title = "Drag"; icon = "drag"; break;
                default: title = "Yarış"; icon = "race_events"; break;
            }
            entries.Add(new Event {
                Rank = race.Rank, RaceHash = hash, Boss = race.Boss, Name = title, Icon = icon,
                Done = (flags & RaceDoneMask) == RaceDoneMask, Locked = race.Rank < currentRank,
                Detail = "Etkinlik " + race.Id + (race.Boss ? "  ·  Rakip serisi" : "")
            });
        }
        // Online saves carry 166 of the 168 scheduled races, and some offline saves 167.
        // Show whatever was found instead of hiding the whole list; a race missing from
        // the save simply does not appear. Duplicates above still mean an unknown layout.
        return schedule.Count > 0 && matched.Count > 0 ? entries.ToArray() : null;
    }

    // Goal type hashes seen in every save that still carries the "cellusage" anchor.
    private static readonly uint[] KnownGoalTypes = {
        0x033FA23A, 0x2377E50D, 0x5392E4FD, 0x850A64BC, 0xA61CAC24, 0xCDF36FC2, 0xEB45F99D, 0xFD989A3A
    };

    // Online saves and careers that have not started lack the "cellusage" string the
    // goal table is normally located from. Fall back to scanning for the one offset
    // where every goal row has a known type and a valid rank and every trap row is
    // valid. On all anchored saves checked, this lands on the same offset as the anchor.
    // Returns -1 unless exactly one offset qualifies.
    private static int FindGoalTable(byte[] save, uint goals, uint traps)
    {
        int found = -1;
        int span = (int)(goals + traps) * 20;
        for (int start = 0x44; start + span <= 0x4034; start++)
        {
            bool valid = true;
            for (int i = 0; i < goals && valid; i++)
            {
                int offset = start + 20 * i;
                int rank = BitConverter.ToUInt16(save, offset + 10);
                valid = rank >= 1 && rank <= 15 && Array.IndexOf(KnownGoalTypes, BitConverter.ToUInt32(save, offset)) >= 0;
            }
            for (int i = 0; i < traps && valid; i++)
            {
                uint packed = BitConverter.ToUInt32(save, start + (int)goals * 20 + 20 * i + 4);
                int rank = (int)(packed >> 16);
                valid = rank >= 1 && rank <= 15 && (packed & 0xffff) <= 5;
            }
            if (!valid) continue;
            if (found >= 0) return -1;
            found = start;
        }
        return found;
    }

    private static Event[] ReadGoals(byte[] save)
    {
        if (Encoding.ASCII.GetString(save, 0x44, 4) != "Game") return null;
        uint timers = BitConverter.ToUInt32(save, 0x50);
        uint types = BitConverter.ToUInt32(save, 0x54);
        uint goals = BitConverter.ToUInt32(save, 0x58);
        uint traps = BitConverter.ToUInt32(save, 0x5C);
        if (timers == 0 || timers > 64 || types == 0 || types > 128 || goals == 0 || goals > 256 || traps > 128)
            return null;
        int anchor = Encoding.ASCII.GetString(save, 0x44, 0x4034 - 0x44).IndexOf("cellusage\0", StringComparison.Ordinal);
        int start = anchor >= 12 ? 0x44 + anchor - 12 + (int)timers * 32 + (int)types * 16
            : FindGoalTable(save, goals, traps);
        if (start < 0) return null;
        int trapStart = start + (int)goals * 20;
        if (trapStart + traps * 20 > 0x4034) return null;
        var events = new List<Event>();
        for (int i = 0; i < goals; i++)
        {
            int offset = start + 20 * i;
            int rank = BitConverter.ToUInt16(save, offset + 10);
            if (rank < 1 || rank > 15) return null;
            string name, icon, unit = "";
            switch (BitConverter.ToUInt32(save, offset))
            {
                case 0x033FA23A: name = "Takip süresi"; icon = "pursuit_duration"; unit = " sn"; break;
                case 0x2377E50D: name = "Takip puanı"; icon = "pursuit_bounty"; break;
                case 0x5392E4FD: name = "Kaçış süresi"; icon = "pursuit_mintime"; unit = " sn"; break;
                case 0x850A64BC: name = "Polis hasarı"; icon = "cops_damaged"; break;
                case 0xA61CAC24: name = "İhlaller"; icon = "infractions"; break;
                case 0xCDF36FC2: name = "Çivili şerit"; icon = "spikestrips"; break;
                case 0xEB45F99D: name = "Barikat"; icon = "roadblocks"; break;
                case 0xFD989A3A: name = "Kamu zararı"; icon = "cost_to_state"; unit = " $"; break;
                default: name = "Polis görevi"; icon = "milestone_main"; break;
            }
            bool done = save[offset + 8] == 4;
            float required = BitConverter.ToSingle(save, offset + 12);
            float recorded = BitConverter.ToSingle(save, offset + 16);
            events.Add(new Event { Rank = rank, Name = name, Icon = icon, Done = done,
                Detail = "Hedef  " + Value(required, unit) + (done ? "\r\nKaydedilen  " + Value(recorded, unit) : "") });
        }
        for (int i = 0; i < traps; i++)
        {
            int offset = trapStart + 20 * i;
            uint packed = BitConverter.ToUInt32(save, offset + 4);
            int rank = (int)(packed >> 16);
            if (rank < 1 || rank > 15 || (packed & 0xffff) > 5) return null;
            float best = BitConverter.ToSingle(save, offset) * 3.6f;
            float goal = BitConverter.ToSingle(save, offset + 16) * 3.6f;
            events.Add(new Event { Rank = rank, Name = "Hız noktası", Icon = "speedtrap", Done = (packed & 0xffff) == 5,
                Detail = "Hedef  " + Value(goal, " km/sa") + "\r\nKaydedilen en iyi hız  " + (best > 0 ? Value(best, " km/sa") : "—") });
        }
        return events.ToArray();
    }

    private static string Value(float value, string unit)
    {
        return float.IsNaN(value) || float.IsInfinity(value) ? "—" : value.ToString("N0", Turkish) + unit;
    }
}
