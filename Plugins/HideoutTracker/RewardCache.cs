// <copyright file="RewardCache.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrackerUI;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

// Only local Atlas data, never UI indices, player character names or screen coordinates.
internal sealed class RewardCache(string? root = null)
{
    private sealed record Entry(RouteKey Grid, short? Key, string Name, string Owner, int? Hops, bool Mist);
    private sealed record Snapshot(IEnumerable<Entry> Rewards, IEnumerable<RouteNode> Roads);
    private string? file;

    internal void Open(string character, Dictionary<Grid, RewardSpot> spots, AtlasRoutes routes)
    {
        this.file = null;
        spots.Clear();
        routes.Restore([]);
        if (string.IsNullOrWhiteSpace(character)) return;
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(character)));
        this.file = Path.Combine(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameHelper2", "HideoutTracker"), id + ".v1.json");
        try
        {
            if (!File.Exists(this.file) || new FileInfo(this.file).Length > 64 * 1024 * 1024) return;
            using var input = File.OpenRead(this.file);
            if (JsonSerializer.Deserialize<Snapshot>(input) is not { Rewards: not null, Roads: not null } snapshot) return;
            routes.Restore(snapshot.Roads);
            foreach (var row in snapshot.Rewards)
            {
                if (row == null || !row.Grid.Valid || row.Name == null || row.Owner == null) continue;
                var grid = row.Grid.ToGrid();
                spots[grid] = new(grid, row.Key, row.Name, row.Owner, -1, row.Mist)
                {
                    Distance = row.Hops is >= 0 and <= 524288 ? row.Hops.Value : int.MaxValue,
                    Estimated = true,
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"[HideoutTracker] Cache read failed ({ex.GetType().Name})");
        }
    }

    internal bool Save(IEnumerable<RewardSpot> spots, AtlasRoutes routes)
    {
        if (this.file == null) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this.file)!);
            var rows = spots.Select(s => new Entry(RouteKey.From(s.Grid), s.Key, s.Name, s.Owner,
                s.Distance == int.MaxValue ? null : s.Distance, s.Mist));
            using (var output = File.Create(this.file + ".tmp"))
                JsonSerializer.Serialize(output, new Snapshot(rows, routes.Nodes));
            File.Move(this.file + ".tmp", this.file, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[HideoutTracker] Cache write failed ({ex.GetType().Name})");
            return false;
        }
    }
}
