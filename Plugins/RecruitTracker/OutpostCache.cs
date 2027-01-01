// <copyright file="OutpostCache.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using TrackerUI;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

// Store durable identities only. Rejoin the current game table for names, tiers and power.
internal sealed class OutpostCache(string? root = null)
{
    private sealed record Row(int X, int Y, string Id, int Faction, AtlasMapNodeState State, int? Units, int? LastMapsAway = null);
    private string? file;
    private string? routeFile;

    internal void Open(string character, IReadOnlyList<Recruit> table, Dictionary<Grid, SeenOutpost> seen)
    {
        this.file = this.routeFile = null;
        seen.Clear();
        if (string.IsNullOrWhiteSpace(character)) return;
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(character)));
        var dir = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameHelper2", "RecruitTracker");
        this.file = Path.Combine(dir, id + ".v1.json");
        this.routeFile = Path.Combine(dir, id + ".roads.json");
        try
        {
            if (!File.Exists(this.file) || new FileInfo(this.file).Length > 16_777_216) return;
            var soldiers = table.DistinctBy(r => (r.Id, r.Faction)).ToDictionary(r => (r.Id, r.Faction));
            foreach (var row in JsonSerializer.Deserialize<Row[]>(File.ReadAllBytes(this.file)) ?? [])
            {
                if (row == null || row.X is < -524288 or > 524288 || row.Y is < -524288 or > 524288 ||
                    row.Units < 0 || !Enum.IsDefined(row.State) ||
                    !soldiers.TryGetValue((row.Id, row.Faction), out var recruit)) continue;
                seen[new(row.X, row.Y)] = new(recruit, row.State, row.Units)
                {
                    LastMapsAway = row.State == AtlasMapNodeState.None && row.LastMapsAway is > 0 and <= 524288
                        ? row.LastMapsAway : null,
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"[RecruitTracker] Cache read failed ({ex.GetType().Name})");
        }
    }

    internal RouteNode[] ReadRoutes()
    {
        try
        {
            if (this.routeFile == null || !File.Exists(this.routeFile) || new FileInfo(this.routeFile).Length > 64 * 1024 * 1024) return [];
            using var input = File.OpenRead(this.routeFile);
            return JsonSerializer.Deserialize<RouteNode[]>(input) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"[RecruitTracker] Skipping unreadable roads ({ex.GetType().Name})");
            return [];
        }
    }

    internal bool Save(Dictionary<Grid, SeenOutpost> seen, IEnumerable<RouteNode>? roads = null)
    {
        if (this.file == null) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this.file)!);
            var rows = seen.Select(p => new Row(p.Key.X, p.Key.Y, p.Value.Recruit.Id,
                p.Value.Recruit.Faction, p.Value.State, p.Value.Units, p.Value.LastMapsAway));
            File.WriteAllBytes(this.file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(rows));
            File.Move(this.file + ".tmp", this.file, true);
            if (roads != null && this.routeFile != null)
            {
                using (var output = File.Create(this.routeFile + ".tmp"))
                    JsonSerializer.Serialize(output, roads);
                File.Move(this.routeFile + ".tmp", this.routeFile, true);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[RecruitTracker] Cache write failed ({ex.GetType().Name})");
            return false;
        }
    }
}
