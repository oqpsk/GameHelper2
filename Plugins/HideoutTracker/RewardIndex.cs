// <copyright file="RewardIndex.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using GameHelper.RemoteObjects.States.InGameStateObjects;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

internal readonly record struct MapCell(Grid Grid, string Id, AtlasMapNodeState State,
    AtlasPlayerHideout? Hideout, IReadOnlyList<Grid> Neighbors);

internal sealed record RewardSpot(Grid Grid, short Key, string Name, string Owner)
{
    public int Distance { get; set; } = int.MaxValue;
}

// Rebuild exclusively from the same current Atlas snapshot used by Atlas2.
internal sealed class RewardIndex
{
    private readonly Dictionary<Grid, RewardSpot> spots = new();
    private readonly Dictionary<Grid, Grid> previous = new();
    public Grid? Selected { get; private set; }
    public int Count => this.spots.Count;

    public void Reset()
    {
        this.spots.Clear();
        this.previous.Clear();
        this.Selected = null;
    }

    public void Select(Grid? grid) => this.Selected = grid is { } target &&
        this.spots.ContainsKey(target) && !target.Equals(this.Selected) ? target : null;

    public void Update(IEnumerable<MapCell> snapshot)
    {
        var selected = this.Selected is { } grid ? this.spots.GetValueOrDefault(grid) : null;
        this.Reset();
        var graph = new Dictionary<Grid, MapCell>();
        foreach (var cell in snapshot) graph[cell.Grid] = cell;
        foreach (var cell in graph.Values)
        {
            if (cell.Id != "PlayerAtlasHideout" || cell.State == AtlasMapNodeState.CompletedBase ||
                cell.Hideout is not { RewardKey: short key } reward || string.IsNullOrWhiteSpace(reward.RewardName))
                continue;

            this.spots[cell.Grid] = new(cell.Grid, key, reward.RewardName, reward.Owner);
            if (selected != null && selected.Grid.Equals(cell.Grid) && selected.Key == key && selected.Owner == reward.Owner)
                this.Selected = cell.Grid;
        }

        if (this.spots.Count == 0) return;

        // One breadth-first walk from all currently accessible maps. Reactor is a dead end.
        var queue = new Queue<(Grid Grid, int Distance)>();
        foreach (var cell in graph.Values)
        {
            if (cell.State != AtlasMapNodeState.AccessibleNow || cell.Id == "MapUniqueReactor_04") continue;
            this.previous[cell.Grid] = cell.Grid;
            queue.Enqueue((cell.Grid, 0));
        }

        while (queue.TryDequeue(out var item))
        {
            if (this.spots.TryGetValue(item.Grid, out var spot)) spot.Distance = item.Distance;
            var cell = graph[item.Grid];
            if (cell.Id == "MapUniqueReactor_04") continue;
            foreach (var next in cell.Neighbors)
                if (graph.ContainsKey(next) && this.previous.TryAdd(next, item.Grid))
                    queue.Enqueue((next, item.Distance + 1));
        }
    }

    // Target first. A location without a known path still gets a single marker.
    public IEnumerable<Grid> Route()
    {
        if (this.Selected is not { } grid) yield break;
        yield return grid;
        while (this.previous.TryGetValue(grid, out var parent) && !parent.Equals(grid))
        {
            yield return parent;
            grid = parent;
        }
    }

    public IEnumerable<RewardSpot[]> Groups(string filter, HashSet<short> stars, bool favoritesOnly)
    {
        var query = filter.Trim();
        return this.spots.Values.Where(s => (!favoritesOnly || stars.Contains(s.Key)) &&
                (s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 s.Owner.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(s => s.Key)
            .Select(g => g.OrderBy(s => s.Distance)
                .ThenBy(s => s.Owner).ThenBy(s => s.Grid.X).ThenBy(s => s.Grid.Y).ToArray())
            .OrderByDescending(g => stars.Contains(g[0].Key))
            .ThenBy(g => g[0].Distance).ThenBy(g => g[0].Name);
    }
}
