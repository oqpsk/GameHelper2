// <copyright file="RewardIndex.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using GameHelper.RemoteObjects.States.InGameStateObjects;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

internal readonly record struct MapCell(Grid Grid, string Id, AtlasMapNodeState State,
    AtlasPlayerHideout? Hideout, IReadOnlyList<Grid> Neighbors, int Index = -1, bool Mist = false);

internal sealed record RewardSpot(Grid Grid, short? Key, string Name, string Owner, int Index, bool Completed, bool Mist)
{
    public int Distance { get; set; } = int.MaxValue;
    public bool CanGuide => !this.Completed && !this.Mist && this.Distance != int.MaxValue;
}

// Match Atlas2's PlayerHideout membership independently of the route graph.
// The graph may contain a second (e.g. mist) node at the same grid position.
internal sealed class RewardIndex
{
    private readonly Dictionary<Grid, RewardSpot> spots = new();
    public Grid? Selected { get; private set; }
    public RewardSpot? Target => this.Selected is { } grid ? this.spots.GetValueOrDefault(grid) : null;
    public int Count => this.spots.Count;

    public void Reset()
    {
        this.spots.Clear();
        this.Selected = null;
    }

    public void Select(Grid? grid) => this.Selected = grid is { } target &&
        this.spots.TryGetValue(target, out var entry) && entry.CanGuide && !target.Equals(this.Selected) ? target : null;

    public void Update(IEnumerable<MapCell> snapshot)
    {
        var selected = this.Target;
        this.Reset();
        var graph = new Dictionary<Grid, MapCell>();
        var names = new Dictionary<short, string?>();
        foreach (var cell in snapshot)
        {
            if (!cell.Mist && !string.IsNullOrEmpty(cell.Id) &&
                (!graph.TryGetValue(cell.Grid, out var existing) || existing.Hideout == null))
                graph[cell.Grid] = cell;
            if (cell.Hideout is not { } reward || cell.Id == "PlayerAtlasHideoutInert") continue;
            var name = reward.RewardName.Trim();
            if (reward.RewardKey is short key && name.Length > 0)
            {
                // Only borrow a localized name from an unambiguous key in THIS snapshot.
                if (!names.TryAdd(key, name) && names[key] != name) names[key] = null;
            }

            var spot = new RewardSpot(cell.Grid, reward.RewardKey, name, reward.Owner,
                cell.Index, cell.State == AtlasMapNodeState.CompletedBase, cell.Mist);
            if (!this.spots.TryGetValue(cell.Grid, out var old) || Quality(spot) >= Quality(old))
                this.spots[cell.Grid] = spot;
        }

        if (this.spots.Count == 0) return;
        foreach (var spot in this.spots.Values)
        {
            if (spot.Name.Length == 0 && spot.Key is short key && names.GetValueOrDefault(key) is { } name)
                this.spots[spot.Grid] = spot with { Name = name };
        }

        // Keep a pending selection when the game fills in its owner or reward later.
        if (selected != null && this.spots.TryGetValue(selected.Grid, out var current) &&
            (selected.Key == null || selected.Key == current.Key) &&
            (selected.Owner.Length == 0 || selected.Owner == current.Owner))
            this.Selected = current.Grid;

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

        if (this.Target is not { CanGuide: true }) this.Selected = null;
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
            .Select(g => g.OrderByDescending(s => s.CanGuide).ThenBy(s => s.Completed).ThenBy(s => s.Distance)
                .ThenBy(s => s.Owner).ThenBy(s => s.Grid.X).ThenBy(s => s.Grid.Y).ToArray())
            .OrderByDescending(g => Starred(g[0])).ThenByDescending(g => g[0].CanGuide).ThenBy(g => g[0].Name.Length == 0)
            .ThenBy(g => g[0].Distance).ThenBy(g => g[0].Name);
    }
}
