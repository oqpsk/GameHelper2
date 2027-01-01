// <copyright file="AtlasRoutes.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace TrackerUI;

using GameHelper.RemoteObjects.States.InGameStateObjects;
using Grid = GameOffsets.Natives.StdTuple2D<int>;
using static GameHelper.RemoteObjects.States.InGameStateObjects.AtlasMapNodeState;

// Value equality and compact keys for the graph. Never persist widget indices or addresses.
internal readonly record struct RouteKey(int X, int Y)
{
    internal Grid ToGrid() => new(X, Y);
    internal static RouteKey From(Grid grid) => new(grid.X, grid.Y);
    internal bool Valid => X is >= -524288 and <= 524288 && Y is >= -524288 and <= 524288;
}

internal sealed record RouteNode(RouteKey Key, AtlasMapNodeState State, bool Terminal, RouteKey[] Links)
{
    internal static RouteNode Create(Grid grid, AtlasMapNodeState state, string id, bool hideout, IReadOnlyList<Grid> links)
    {
        bool terminal = hideout || id is "Conquerors_Endgame_Recruit" or "PlayerAtlasHideout" or "MapUniqueReactor_04";
        if (id == "MapUniqueReactor_04") state = None;
        return new(RouteKey.From(grid), state, terminal, links.Select(RouteKey.From).ToArray());
    }
}

internal sealed class AtlasRoutes
{
    private readonly Dictionary<RouteKey, RouteNode> known = new();
    private Dictionary<RouteKey, int> remembered = new();
    private Dictionary<RouteKey, int> live = new();

    internal IEnumerable<RouteNode> Nodes => this.known.Values;

    internal void Restore(IEnumerable<RouteNode> nodes)
    {
        this.known.Clear();
        this.live.Clear();
        foreach (var node in nodes)
        {
            if (node is not null && node.Key.Valid && Enum.IsDefined(node.State) &&
                node.Links is { Length: <= 128 } && node.Links.All(k => k.Valid))
                this.known[node.Key] = node;
        }

        this.remembered = Distances(this.known);
    }

    internal bool Update(IEnumerable<RouteNode> snapshot)
    {
        var current = new Dictionary<RouteKey, RouteNode>();
        foreach (var node in snapshot)
            if (node.Key.Valid) current[node.Key] = node;

        this.live = Distances(current);
        bool changed = false;
        foreach (var (key, node) in current)
        {
            var updated = node;
            if (this.known.TryGetValue(key, out var old))
            {
                // The client can trim edges across the edge of its loaded region.
                // Replace edges between live endpoints, but keep those to unloaded neighbors.
                if (!old.Links.AsSpan().SequenceEqual(node.Links))
                {
                    var links = node.Links.Length == 0 && old.Terminal == node.Terminal
                        ? old.Links
                        : node.Links.Concat(old.Links.Where(k => !current.ContainsKey(k))).Distinct().ToArray();
                    updated = node with { Links = links };
                }

                if (old.State == updated.State && old.Terminal == updated.Terminal &&
                    old.Links.AsSpan().SequenceEqual(updated.Links)) continue;
            }

            this.known[key] = updated;
            changed = true;
        }

        if (changed) this.remembered = Distances(this.known);
        return changed;
    }

    // Accessible maps are zero hops away. Recruitment and reward sites are endpoints.
    private static Dictionary<RouteKey, int> Distances(Dictionary<RouteKey, RouteNode> graph)
    {
        var distance = new Dictionary<RouteKey, int>(graph.Count);
        var queue = new Queue<RouteKey>();
        foreach (var node in graph.Values)
        {
            if (node.State != AccessibleNow) continue;
            distance.Add(node.Key, 0);
            queue.Enqueue(node.Key);
        }

        while (queue.TryDequeue(out var key))
        {
            var node = graph[key];
            if (node.Terminal) continue;
            int next = distance[key] + 1;
            foreach (var neighbor in node.Links)
                if (graph.ContainsKey(neighbor) && distance.TryAdd(neighbor, next)) queue.Enqueue(neighbor);
        }

        return distance;
    }

    internal (int? Count, bool Estimated) Resolve(Grid grid, bool loaded, int? last)
    {
        var key = RouteKey.From(grid);
        if (loaded && this.live.TryGetValue(key, out var hops)) return (hops, false);
        if (this.remembered.TryGetValue(key, out hops) && (last == null || hops < last)) return (hops, true);
        return last.HasValue ? (last, true) : (null, false);
    }
}
