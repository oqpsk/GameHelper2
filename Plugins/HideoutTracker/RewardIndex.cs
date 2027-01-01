// <copyright file="RewardIndex.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using GameHelper.RemoteObjects.States.InGameStateObjects;
using TrackerUI;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

internal readonly record struct MapCell(Grid Grid, string Id, AtlasMapNodeState State,
    AtlasPlayerHideout? Hideout, IReadOnlyList<Grid> Neighbors, int Index = -1, bool Mist = false);

internal sealed record RewardSpot(Grid Grid, short? Key, string Name, string Owner, int Index, bool Mist)
{
    public int Distance { get; init; } = int.MaxValue;
    public bool Estimated { get; init; }
    public bool CanGuide => !this.Mist && this.Distance != int.MaxValue;
}

// Match Atlas2's PlayerHideout membership independently of the route graph.
// The graph may contain a second (e.g. mist) node at the same grid position.
internal sealed class RewardIndex(string? cacheRoot = null)
{
    private readonly RewardCache cache = new(cacheRoot);
    private readonly AtlasRoutes routes = new();
    private bool dirty;
    private long nextSave;
    private readonly Dictionary<Grid, RewardSpot> spots = new();
    private RewardSpot? selection;
    public Grid? Selected => this.selection?.Grid;
    public RewardSpot? Target => this.Selected is { } grid ? this.spots.GetValueOrDefault(grid) : null;
    public int Count => this.spots.Count;

    public void Open(string character)
    {
        this.Flush();
        this.cache.Open(character, this.spots, this.routes);
        this.dirty = false;
        this.nextSave = 0;
        this.selection = null;
    }

    public void Flush()
    {
        if (this.dirty && this.cache.Save(this.spots.Values, this.routes)) this.dirty = false;
        this.nextSave = Environment.TickCount64 + 4000;
    }

    public void Select(Grid? grid)
    {
        this.selection = grid is { } target && this.spots.TryGetValue(target, out var entry) &&
            entry.CanGuide && !target.Equals(this.Selected) ? entry : null;
    }

    public void Update(IEnumerable<MapCell> snapshot)
    {
        var observed = new Dictionary<Grid, RewardSpot>();
        var retired = new HashSet<Grid>();
        var graph = new Dictionary<Grid, MapCell>();
        var names = new Dictionary<short, string?>();
        foreach (var cell in snapshot)
        {
            if (!cell.Mist && (!string.IsNullOrEmpty(cell.Id) || cell.Hideout != null) &&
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
            if (!observed.TryGetValue(cell.Grid, out var old) || Quality(spot) >= Quality(old))
                observed[cell.Grid] = spot;
        }

        foreach (var grid in this.spots.Keys)
            if (graph.TryGetValue(grid, out var cell) && cell.Id != "PlayerAtlasHideout" &&
                cell.Hideout == null && !observed.ContainsKey(grid))
                retired.Add(grid);

        foreach (var grid in retired)
        {
            observed.Remove(grid);
            this.dirty |= this.spots.Remove(grid);
            if (grid.Equals(this.Selected)) this.selection = null;
        }

        this.dirty |= this.routes.Update(graph.Values.Select(c =>
            RouteNode.Create(c.Grid, c.State, c.Id, c.Hideout != null, c.Neighbors)));
        foreach (var (grid, fresh) in observed)
        {
            var spot = fresh;
            if (this.spots.TryGetValue(grid, out var old))
            {
                bool replaced = (old.Key.HasValue && spot.Key.HasValue && old.Key != spot.Key) ||
                    (old.Owner.Length > 0 && spot.Owner.Length > 0 && old.Owner != spot.Owner);
                if (replaced)
                {
                    if (grid.Equals(this.Selected)) this.selection = null;
                }
                else
                {
                    spot = spot with
                    {
                        Owner = spot.Owner.Length == 0 ? old.Owner : spot.Owner,
                        Key = spot.Key ?? old.Key,
                        Name = spot.Name.Length == 0 ? old.Name : spot.Name,
                        Distance = old.Distance,
                    };
                }
            }

            if (spot.Name.Length == 0 && spot.Key is short key && names.GetValueOrDefault(key) is { } name)
                spot = spot with { Name = name };
            this.dirty |= old == null || old.Key != spot.Key || old.Name != spot.Name ||
                old.Owner != spot.Owner || old.Mist != spot.Mist;
            this.spots[grid] = spot;
        }

        foreach (var (grid, spot) in this.spots)
        {
            bool loaded = observed.ContainsKey(grid);
            int? previous = spot.Distance == int.MaxValue ? null : spot.Distance;
            // A newly locked gate must not retain a stale zero-hop result.
            if (previous == 0 && graph.TryGetValue(grid, out var cell) &&
                cell.State != AtlasMapNodeState.AccessibleNow && cell.Neighbors.Count > 0) previous = null;
            var (count, estimated) = this.routes.Resolve(grid, loaded && !spot.Mist, previous);
            this.dirty |= spot.Distance != (count ?? int.MaxValue);
            this.spots[grid] = spot with
            {
                Distance = count ?? int.MaxValue,
                Estimated = estimated,
                Index = loaded ? spot.Index : -1,
            };
        }

        if (this.dirty && Environment.TickCount64 >= this.nextSave) this.Flush();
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
            .Select(g => g.OrderByDescending(s => s.CanGuide).ThenBy(s => s.Distance).ThenBy(s => s.Estimated)
                .ThenBy(s => s.Owner).ThenBy(s => s.Grid.X).ThenBy(s => s.Grid.Y).ToArray())
            .OrderByDescending(g => Starred(g[0])).ThenByDescending(g => g[0].CanGuide).ThenBy(g => g[0].Name.Length == 0)
            .ThenBy(g => g[0].Distance).ThenBy(g => g[0].Name);
    }
}
