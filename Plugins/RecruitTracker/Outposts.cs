// <copyright file="Outposts.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker
{
    using GameHelper;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameOffsets.Objects.UiElement;
    using TrackerUI;
    using Grid = GameOffsets.Natives.StdTuple2D<int>;

    /// <summary>What is remembered about an outpost while the game has it unloaded.</summary>
    internal sealed record SeenOutpost(Recruit Recruit, AtlasMapNodeState State, int? Units)
    {
        public int? LastMapsAway { get; init; }
    }

    /// <summary>An outpost to show. Index is -1 when the game doesn't have it loaded right now.</summary>
    internal sealed record Outpost(Grid Grid, Recruit Recruit, AtlasMapNodeState State, int Index, int? MapsAway, bool Estimated)
    {
        /// <summary>Gets the units left to hire; null while the outpost is locked or completed.</summary>
        public int? Units { get; init; }

        internal nint Widget { get; init; }

        public bool IsCompleted => this.State == AtlasMapNodeState.CompletedBase;

        public bool IsLoaded => this.Index >= 0;
    }

    /// <summary>Reads outposts from the loaded atlas nodes and merges them with the remembered ones.</summary>
    internal sealed class OutpostTracker
    {
        private const string OutpostMapId = "Conquerors_Endgame_Recruit";
        private const int RecruitIndexOffset = 0x369; // 1.0.0: 0x367

        // Looked up by name at run time: the number changes with game patches, and a constant would be
        // baked in when this plugin is built. Null when this GameHelper doesn't know the stat.
        private static readonly uint? UnitsStat =
            Enum.TryParse<GameStats>("map_num_recruits_remaining", out var stat) ? (uint)stat : null;

        private readonly Dictionary<Grid, SeenOutpost> seen = new();
        private readonly OutpostCache cache = new();
        private readonly AtlasRoutes routes = new();
        private bool dirty;
        private long nextSave;

        public void Open(string character, RecruitTable table)
        {
            this.Clear();
            this.cache.Open(character, table.Rows, this.seen);
            this.routes.Restore(this.cache.ReadRoutes());
            this.Rebuild([]);
        }

        public void Checkpoint()
        {
            if (this.dirty && Environment.TickCount64 >= this.nextSave) this.Save();
        }

        private void Save()
        {
            if (this.dirty && this.cache.Save(this.seen, this.routes.Nodes)) this.dirty = false;
            this.nextSave = Environment.TickCount64 + 4000;
        }

        public string Status { get; private set; } = string.Empty;

        public IReadOnlyList<Outpost> Outposts { get; private set; } = [];

        public void Clear()
        {
            this.Save();
            this.dirty = false;
            this.nextSave = 0;
            this.seen.Clear();
            this.routes.Restore([]);
            this.Outposts = [];
        }

        public void Update(IReadOnlyList<AtlasMapNode> nodes, RecruitTable table)
        {
            var outposts = nodes.Where(n => !n.IsMistNode && n.MapId == OutpostMapId).ToList();
            if (!LayoutLooksRight(nodes, outposts, table, out var indexes))
            {
                this.UseSaved();
                return;
            }

            // Duplicate widgets can briefly occupy the same grid during a pan.
            var outpostGrids = outposts.Select(n => RouteKey.From(n.GridPosition)).ToHashSet();
            foreach (var node in nodes)
            {
                if (!node.IsMistNode && node.MapId.Length > 0 && node.MapId != OutpostMapId &&
                    !outpostGrids.Contains(RouteKey.From(node.GridPosition)))
                    this.dirty |= this.seen.Remove(node.GridPosition);
            }

            var loaded = new Dictionary<Grid, AtlasMapNode>();
            for (var i = 0; i < outposts.Count; i++)
            {
                var node = outposts[i];
                if (indexes[i] < 0) continue;
                loaded[node.GridPosition] = node;
                var current = new SeenOutpost(table.Rows[indexes[i]], node.State, UnitsLeft(node));
                var previous = this.seen.GetValueOrDefault(node.GridPosition);
                if (previous?.Recruit == current.Recruit && previous.State == current.State)
                    current = current with { LastMapsAway = previous.LastMapsAway, Units = current.Units ?? previous.Units };
                if (previous == current) continue;
                this.dirty = true;
                this.seen[node.GridPosition] = current;
            }

            var reliable = nodes.Where(n => !n.IsMistNode && n.MapId.Length > 0 &&
                (n.MapId == OutpostMapId ? loaded.ContainsKey(n.GridPosition) : !outpostGrids.Contains(RouteKey.From(n.GridPosition))));
            this.dirty |= this.routes.Update(reliable.Select(n =>
                RouteNode.Create(n.GridPosition, n.State, n.MapId, n.PlayerHideout != null, n.ConnectedGridPositions)));
            this.Rebuild(loaded);
            this.Checkpoint();
        }

        internal void UseSaved()
        {
            // An Atlas rebuild can invalidate the whole sample. Never drop the list or the pin.
            this.Rebuild([]);
            this.Status = "Refreshing atlas...";
            this.Checkpoint();
        }

        private void Rebuild(Dictionary<Grid, AtlasMapNode> loaded)
        {
            var result = new List<Outpost>(this.seen.Count);
            foreach (var (grid, s) in this.seen)
            {
                bool isLoaded = loaded.TryGetValue(grid, out var node);
                var (count, estimated) = s.State switch
                {
                    AtlasMapNodeState.CompletedBase => ((int?)null, false),
                    AtlasMapNodeState.AccessibleNow => (0, !isLoaded),
                    _ => this.routes.Resolve(grid, isLoaded, s.LastMapsAway),
                };
                if (count is > 0 && count != s.LastMapsAway)
                {
                    this.seen[grid] = s with { LastMapsAway = count };
                    this.dirty = true;
                }

                result.Add(new Outpost(grid, s.Recruit, s.State, node?.Index ?? -1, count, estimated)
                {
                    Units = s.Units,
                    Widget = node?.Address ?? 0,
                });
            }

            this.Outposts = result;
            this.Status = $"{loaded.Count} outposts loaded, {this.seen.Count} known";
        }

        // The node's stat list holds (stat, value) pairs. The game leaves out stats that are 0, so an
        // open outpost without the stat has nobody left to hire.
        private static int? UnitsLeft(AtlasMapNode node)
        {
            if (UnitsStat == null || node.State != AtlasMapNodeState.AccessibleNow) return null;

            // Not AtlasMapNode.ContentTokens: those are packed and can't hold a value above 1023.
            // The position comes from GameHelper's own node layout, so its updates keep this right.
            if (!Core.Process.TryRead<AtlasNodeOffsets>(node.Address, out var data)) return null;
            var stats = data.ContentVector;
            var count = (stats.Last - stats.First) / 8;
            if (count is < 0 or > 64) return null;
            for (var i = 0; i < count; i++)
            {
                if (!Core.Process.TryRead<ulong>(stats.First + ((nint)i * 8), out var entry)) return null;
                if ((uint)entry == UnitsStat) return (int)(entry >> 32);
            }

            return 0;
        }

        internal static bool ValidSample(int[] indexes)
        {
            int valid = indexes.Count(i => i >= 0);
            return indexes.Length == 0 || (valid > 0 && valid * 2 >= indexes.Length &&
                (valid < 20 || indexes.Where(i => i >= 0).Distinct().Take(2).Count() == 2));
        }

        // The index byte is 0 on every other map. After a patch moves it, ordinary maps would hold
        // random values there, or outposts would point past the end of the table.
        private static bool LayoutLooksRight(IReadOnlyList<AtlasMapNode> nodes, List<AtlasMapNode> outposts,
            RecruitTable table, out int[] indexes)
        {
            indexes = new int[outposts.Count];
            for (var i = 0; i < outposts.Count; i++)
            {
                // Skip a disappearing widget, while allowing other rows to refresh normally.
                indexes[i] = Core.Process.TryRead<byte>(outposts[i].Address + RecruitIndexOffset, out var index) &&
                    index < table.Rows.Count ? index : -1;
            }

            if (!ValidSample(indexes)) return false;
            var others = nodes.Where(n => n.MapId.Length > 0 && n.MapId != OutpostMapId).Take(50).ToList();
            var nonZero = others.Count(n =>
                Core.Process.TryRead<byte>(n.Address + RecruitIndexOffset, out var value) && value != 0);
            return nonZero <= others.Count / 5;
        }
    }
}
