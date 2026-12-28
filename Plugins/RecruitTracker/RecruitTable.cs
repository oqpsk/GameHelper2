// <copyright file="RecruitTable.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker
{
    using System.Runtime.CompilerServices;
    using System.Runtime.InteropServices;
    using GameHelper;

    internal enum Tier
    {
        Basic,
        Veteran,
        Elite,
    }

    /// <summary>One soldier an atlas outpost can offer.</summary>
    internal sealed record Recruit(string Id, string Name, int Power, IReadOnlyList<string> Tags)
    {
        public Tier Tier { get; init; }

        /// <summary>Gets the row in <see cref="RecruitTable.Factions" />; 0 is "no faction".</summary>
        public int Faction { get; init; }

        public string FullName => this.Tier == Tier.Basic ? this.Name : $"{this.Name} ({this.Tier})";
    }

    /// <summary>
    ///     The game's ConquerorsAtlasRecruits.dat, read from memory. Outposts store a row index into it.
    ///     Nothing on the atlas points at the table, so it is found by name in the game's list of loaded
    ///     files (about 25,000 entries): call <see cref="TryLoad" /> off the render thread.
    /// </summary>
    internal sealed class RecruitTable
    {
        private const string FileName = "Data/Balance/ConquerorsAtlasRecruits.dat";
        private const string FactionsFileName = "Data/Balance/ConquerorsFactions.dat";
        private const int FactionRowSize = 188;
        private const int FactionNameOffset = 20;
        private const int BucketCount = 16;
        private const int BucketSize = 0x40;
        private const int RowSize = 65;

        private RecruitTable(IReadOnlyList<Recruit> rows, IReadOnlyList<string> factions)
        {
            this.Rows = rows;
            this.Factions = factions;
        }

        public IReadOnlyList<Recruit> Rows { get; }

        /// <summary>Gets faction names by row; row 0 is "no faction". Empty when they couldn't be read.</summary>
        public IReadOnlyList<string> Factions { get; }

        /// <summary>Reads the table, or explains why it can't be used.</summary>
        public static RecruitTable? TryLoad(nint fileRoot, out string error)
        {
            var file = FindFile(fileRoot, FileName);
            if (file == 0)
            {
                error = "recruit table not loaded by the game yet";
                return null;
            }

            if (!Core.Process.TryRead<LoadedFile>(file, out var info) ||
                !Core.Process.TryRead<RowRange>(info.Rows, out var range))
            {
                error = "recruit table could not be read";
                return null;
            }

            var bytes = range.End - range.First;
            if (range.First == 0 || bytes <= 0 || bytes % RowSize != 0 || bytes / RowSize > 256)
            {
                error = $"recruit table has an unexpected size ({bytes} bytes); the plugin needs an update";
                return null;
            }

            var (factionStart, factions) = ReadFactions(fileRoot);
            var rows = new List<Recruit>();
            for (var address = range.First; address < range.End; address += RowSize)
            {
                if (ReadRow(address, factionStart, ref factions) is not { } row)
                {
                    error = $"recruit table row {rows.Count} looks wrong; the plugin needs an update";
                    return null;
                }

                rows.Add(row);
            }

            error = string.Empty;
            return new RecruitTable(WithTiers(rows), factions);
        }

        // "...Veteran" and "...Elite" ids are tiers only when the same soldier also exists without the
        // suffix: MutewindWomanSpearElite is its own soldier (Faridun Impaler), not an elite Spearwoman.
        private static List<Recruit> WithTiers(List<Recruit> rows)
        {
            var names = rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First().Name);
            return rows.Select(r => r with { Tier = TierOf(r) }).ToList();

            Tier TierOf(Recruit r)
            {
                foreach (var tier in new[] { Tier.Veteran, Tier.Elite })
                {
                    var suffix = tier.ToString();
                    if (r.Id.EndsWith(suffix, StringComparison.Ordinal) &&
                        names.TryGetValue(r.Id[..^suffix.Length], out var name) && name == r.Name)
                        return tier;
                }

                return Tier.Basic;
            }
        }

        // Factions only feed a filter, so a problem here turns that filter off instead of failing.
        private static (nint Start, List<string> Names) ReadFactions(nint fileRoot)
        {
            var file = FindFile(fileRoot, FactionsFileName);
            if (file == 0 || !Core.Process.TryRead<LoadedFile>(file, out var info) ||
                !Core.Process.TryRead<RowRange>(info.Rows, out var range))
                return (0, []);

            var bytes = range.End - range.First;
            if (range.First == 0 || bytes is <= 0 or > 64 * FactionRowSize || bytes % FactionRowSize != 0) return (0, []);
            var names = new List<string>();
            for (var row = range.First; row < range.End; row += FactionRowSize)
                names.Add(Core.Process.TryRead<nint>(row + FactionNameOffset, out var name) ? Text(name) : string.Empty);
            return names.Skip(1).All(n => n.Length > 0) ? (range.First, names) : (0, []);
        }

        private static Recruit? ReadRow(nint address, nint factionStart, ref List<string> factions)
        {
            if (!Core.Process.TryRead<RecruitRow>(address, out var row) || row.Cost is <= 0 or > 1_000_000 ||
                !Core.Process.TryRead<TroopRow>(row.Troop, out var troop) || troop.Power is <= 0 or > 10_000)
                return null;

            var id = Text(troop.Id);
            var name = Text(troop.Name);
            if (id.Length == 0 || name.Length == 0) return null;

            // Tags only help searching, so a bad list doesn't reject the row.
            var tags = new List<string>();
            if (troop.TagCount is > 0 and <= 16)
            {
                for (var i = 0; i < troop.TagCount; i++)
                {
                    if (Core.Process.TryRead<nint>(troop.Tags + (i * 16), out var tag) &&
                        Core.Process.TryRead<nint>(tag, out var tagId) && Text(tagId) is { Length: > 0 } text)
                        tags.Add(text);
                }
            }

            var faction = 0;
            if (factions.Count > 0)
            {
                var offset = troop.Faction - factionStart;
                if (offset >= 0 && offset % FactionRowSize == 0 && offset / FactionRowSize < factions.Count)
                    faction = (int)(offset / FactionRowSize);
                else
                    factions = [];
            }

            return new Recruit(id, name, troop.Power, tags) { Faction = faction };
        }

        private static nint FindFile(nint fileRoot, string fileName)
        {
            if (fileRoot == 0 || !Core.Process.TryRead<nint>(fileRoot, out var buckets)) return 0;
            for (var i = 0; i < BucketCount; i++)
            {
                if (!Core.Process.TryRead<RowRange>(buckets + (i * BucketSize), out var bucket)) continue;
                if (bucket.First == 0 || bucket.End - bucket.First is <= 0 or > 16_000_000) continue;
                for (var entry = bucket.First; entry < bucket.End; entry += 16)
                {
                    if (Core.Process.TryRead<nint>(entry + 8, out var address) && address != 0 &&
                        Core.Process.TryRead<LoadedFile>(address, out var file) &&
                        file.NameLength == fileName.Length && Text(file.Name) == fileName)
                        return address;
                }
            }

            return 0;
        }

        private static string Text(nint address)
        {
            if (address == 0 || !Core.Process.TryRead<TextBuffer>(address, out var buffer)) return string.Empty;
            var chars = MemoryMarshal.Cast<ushort, char>((ReadOnlySpan<ushort>)buffer);
            var end = chars.IndexOf('\0');
            return end <= 0 ? string.Empty : new string(chars[..end]);
        }

        // A file name is always longer than 7 characters, so it is never stored inline.
        [StructLayout(LayoutKind.Explicit, Pack = 1)]
        private struct LoadedFile
        {
            [FieldOffset(0x08)] public nint Name;
            [FieldOffset(0x18)] public int NameLength;
            [FieldOffset(0x28)] public nint Rows;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct RowRange
        {
            public nint First;
            public nint End;
        }

        [StructLayout(LayoutKind.Explicit, Pack = 1)]
        private struct RecruitRow
        {
            [FieldOffset(24)] public nint Troop;
            [FieldOffset(40)] public int Cost;
        }

        // ConquerorsTroopTypes.dat; same layout as the Conquerors plugin's TroopRow.
        [StructLayout(LayoutKind.Explicit, Pack = 1)]
        private struct TroopRow
        {
            [FieldOffset(0)] public nint Id;
            [FieldOffset(8)] public nint Faction;
            [FieldOffset(29)] public nint Name;
            [FieldOffset(77)] public int Power;
            [FieldOffset(221)] public long TagCount;
            [FieldOffset(229)] public nint Tags;
        }

        [InlineArray(96)]
        private struct TextBuffer
        {
            private ushort first;
        }
    }
}
