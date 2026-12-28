// <copyright file="RewardIndex.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using GameHelper.RemoteObjects.States.InGameStateObjects;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

internal readonly record struct MapCell(Grid Grid, string Id, AtlasMapNodeState State,
    AtlasPlayerHideout? Hideout, IReadOnlyList<Grid> Neighbors, int Index = -1, bool Mist = false);

internal sealed record RewardSpot(Grid Grid, short? Key, string Name, string Owner, int Index, bool Mist)
{
    public int Distance { get; set; } = int.MaxValue;
    public bool CanGuide => !this.Mist && this.Distance != int.MaxValue;
}

// Match Atlas2's PlayerHideout membership independently of the route graph.
// The graph may contain a second (e.g. mist) node at the same grid position.
internal sealed class RewardIndex
{
    private readonly Dictionary<Grid, RewardSpot> spots = new();
    private RewardSpot? selection;
    private long lastLinked;
    public Grid? Selected => this.selection?.Grid;
    public RewardSpot? Target => this.Selected is { } grid ? this.spots.GetValueOrDefault(grid) : null;
    public int Count => this.spots.Count;

    public void Reset()
    {
        this.spots.Clear();
        this.selection = null;
    }

    public void Select(Grid? grid, long? now = null)
    {
        this.selection = grid is { } target && this.spots.TryGetValue(target, out var entry) &&
            entry.CanGuide && !target.Equals(this.Selected) ? entry : null;
        this.lastLinked = now ?? Environment.TickCount64;
    }

    public void Update(IEnumerable<MapCell> snapshot, long? now = null)
    {
        var time = now ?? Environment.TickCount64;
        this.spots.Clear();
        var retired = new HashSet<Grid>();
        var graph = new Dictionary<Grid, MapCell>();
        var names = new Dictionary<short, string?>();
        foreach (var cell in snapshot)
        {
            if (!cell.Mist && !string.IsNullOrEmpty(cell.Id) &&
                (!graph.TryGetValue(cell.Grid, out var existing) || existing.Hideout == null))
                graph[cell.Grid] = cell;
            if (cell.Id == "PlayerAtlasHideoutInert" ||
                (cell.State == AtlasMapNodeState.CompletedBase && (cell.Hideout != null || cell.Id == "PlayerAtlasHideout")))
            {
                retired.Add(cell.Grid);
                continue;
            }

            if (cell.Hideout is not { } reward) continue;
            var name = reward.RewardName.Trim();
            if (reward.RewardKey is short key && name.Length > 0)
            {
                // Only borrow a localized name from an unambiguous key in THIS snapshot.
                if (!names.TryAdd(key, name) && names[key] != name) names[key] = null;
            }

            var spot = new RewardSpot(cell.Grid, reward.RewardKey, name, reward.Owner,
                cell.Index, cell.Mist);
            if (!this.spots.TryGetValue(cell.Grid, out var old) || Quality(spot) >= Quality(old))
                this.spots[cell.Grid] = spot;
        }

        foreach (var grid in retired) this.spots.Remove(grid);
        if (this.selection is { } prior && (retired.Contains(prior.Grid) ||
            (graph.TryGetValue(prior.Grid, out var replacement) && replacement.Id != "PlayerAtlasHideout" &&
             replacement.Hideout == null && !this.spots.ContainsKey(prior.Grid))))
            this.selection = null;
        if (this.spots.Count == 0) return;
        foreach (var spot in this.spots.Values)
        {
            if (spot.Name.Length == 0 && spot.Key is short key && names.GetValueOrDefault(key) is { } name)
                this.spots[spot.Grid] = spot with { Name = name };
        }

        // Prove there is a continuous path from a playable map without crossing fog.
        // This is not the polyline drawn on screen: the guide always has just two endpoints.
        var queue = new Queue<(Grid Grid, int Distance)>();
        var visited = new HashSet<Grid>();
        foreach (var cell in graph.Values)
        {
            if (cell.State != AtlasMapNodeState.AccessibleNow || cell.Id == "MapUniqueReactor_04") continue;
            visited.Add(cell.Grid);
            queue.Enqueue((cell.Grid, 0));
        }

        while (queue.TryDequeue(out var item))
        {
            if (this.spots.TryGetValue(item.Grid, out var spot)) spot.Distance = item.Distance;
            var cell = graph[item.Grid];
            if (cell.Id is "MapUniqueReactor_04" or "Conquerors_Endgame_Recruit" || cell.Hideout != null) continue;
            foreach (var next in cell.Neighbors)
                if (graph.ContainsKey(next) && visited.Add(next)) queue.Enqueue((next, item.Distance + 1));
        }

        this.RefreshSelection(time);
    }

    private void RefreshSelection(long now)
    {
        // Only the user's selection survives a partial snapshot. Never retain the old region's list.
        if (this.selection is not { } old || this.Target is not { } current) return;
        if ((old.Key.HasValue && current.Key.HasValue && old.Key != current.Key) ||
            (old.Owner.Length > 0 && current.Owner.Length > 0 && old.Owner != current.Owner))
        {
            this.selection = null;
            return;
        }

        var refreshed = current with
        {
            Owner = current.Owner.Length == 0 ? old.Owner : current.Owner,
            Key = current.Key ?? old.Key,
            Name = current.Name.Length == 0 ? old.Name : current.Name,
        };
        if (current.CanGuide) this.lastLinked = now;
        else if (!current.Mist && now - this.lastLinked <= 650)
            refreshed.Distance = old.Distance;

        this.selection = refreshed;
        this.spots[current.Grid] = refreshed;
    }

    private static int Quality(RewardSpot spot) =>
        (spot.Mist ? 0 : 8) + (spot.Name.Length > 0 ? 4 : 0) + (spot.Key.HasValue ? 2 : 0) + (spot.Owner.Length > 0 ? 1 : 0);

    public IEnumerable<RewardSpot[]> Groups(string filter, HashSet<short> stars, bool favoritesOnly)
    {
        var query = filter.Trim();
        bool Starred(RewardSpot spot) => spot.Key is short key && stars.Contains(key);
        return this.spots.Values.Where(s => (!favoritesOnly || Starred(s)) &&
                (s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 s.Owner.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(s => (s.Key, s.Name))
            .Select(g => g.OrderByDescending(s => s.CanGuide).ThenBy(s => s.Distance)
                .ThenBy(s => s.Owner).ThenBy(s => s.Grid.X).ThenBy(s => s.Grid.Y).ToArray())
            .OrderByDescending(g => Starred(g[0])).ThenByDescending(g => g[0].CanGuide).ThenBy(g => g[0].Name.Length == 0)
            .ThenBy(g => g[0].Distance).ThenBy(g => g[0].Name);
    }
}
