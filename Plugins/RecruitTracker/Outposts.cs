// <copyright file="Outposts.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker
{
    using GameHelper;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameOffsets.Objects.UiElement;
    using Grid = GameOffsets.Natives.StdTuple2D<int>;

    /// <summary>What is remembered about an outpost while the game has it unloaded.</summary>
    internal sealed record SeenOutpost(Recruit Recruit, AtlasMapNodeState State, int? Units);

    /// <summary>An outpost to show. Index is -1 when the game doesn't have it loaded right now.</summary>
    internal sealed record Outpost(Grid Grid, Recruit Recruit, AtlasMapNodeState State, int Index, List<Grid>? Path)
    {
        /// <summary>Gets the units left to hire; null while the outpost is locked or completed.</summary>
        public int? Units { get; init; }

        public bool IsCompleted => this.State == AtlasMapNodeState.CompletedBase;

        public bool IsLoaded => this.Index >= 0;

        /// <summary>Gets the number of maps to finish before this outpost opens; null when completed or unknown.</summary>
        public int? MapsAway => this.Path == null || this.IsCompleted ? null : this.Path.Count - 1;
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
        private bool dirty;
        private long nextSave;

        public void Open(string character, RecruitTable table)
        {
            this.Clear();
            this.cache.Open(character, table.Rows, this.seen);
        }

        public void Checkpoint()
        {
            if (this.dirty && Environment.TickCount64 >= this.nextSave) this.Save();
        }

        private void Save()
        {
            if (this.dirty && this.cache.Save(this.seen)) this.dirty = false;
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
            this.Outposts = [];
        }

        public void Update(IReadOnlyList<AtlasMapNode> nodes, RecruitTable table)
        {
            var outposts = nodes.Where(n => !n.IsMistNode && n.MapId == OutpostMapId).ToList();
            if (!LayoutLooksRight(nodes, outposts, table, out var indexes))
            {
                // Wrong names are worse than none.
                this.Status = "outpost data looks wrong; the plugin needs an update";
                this.Outposts = [];
                return;
            }

            foreach (var node in nodes)
            {
                // Something else stands where an outpost was: another atlas. Forget it.
                if (!node.IsMistNode && node.MapId.Length > 0 && node.MapId != OutpostMapId)
                    this.dirty |= this.seen.Remove(node.GridPosition);
            }

            var loaded = new Dictionary<Grid, int>();
            for (var i = 0; i < outposts.Count; i++)
            {
                var node = outposts[i];
                loaded[node.GridPosition] = node.Index;
                var current = new SeenOutpost(table.Rows[indexes[i]], node.State, UnitsLeft(node));
                if (this.seen.GetValueOrDefault(node.GridPosition) != current)
                {
                    this.dirty = true;
                    this.seen[node.GridPosition] = current;
                }
            }

            this.Checkpoint();
            var routes = new Routes(nodes);
            var result = new List<Outpost>();
            foreach (var (grid, s) in this.seen)
            {
                var outpost = loaded.TryGetValue(grid, out var index)
                    ? new Outpost(grid, s.Recruit, s.State, index, routes.To(grid))
                    : new Outpost(grid, s.Recruit, s.State, -1, null);
                result.Add(outpost with { Units = s.Units });
            }

            this.Outposts = result;
            this.Status = $"{outposts.Count} outposts loaded, {this.seen.Count} known";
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

        // The index byte is 0 on every other map. After a patch moves it, ordinary maps would hold
        // random values there, or outposts would point past the end of the table.
        private static bool LayoutLooksRight(IReadOnlyList<AtlasMapNode> nodes, List<AtlasMapNode> outposts,
            RecruitTable table, out int[] indexes)
        {
            indexes = new int[outposts.Count];
            for (var i = 0; i < outposts.Count; i++)
            {
                if (!Core.Process.TryRead<byte>(outposts[i].Address + RecruitIndexOffset, out var index) ||
                    index >= table.Rows.Count)
                    return false;
                indexes[i] = index;
            }

            if (outposts.Count >= 20 && indexes.Distinct().Count() == 1) return false;
            var others = nodes.Where(n => n.MapId.Length > 0 && n.MapId != OutpostMapId).Take(50).ToList();
            var nonZero = others.Count(n =>
                Core.Process.TryRead<byte>(n.Address + RecruitIndexOffset, out var value) && value != 0);
            return nonZero <= others.Count / 5;
        }

        /// <summary>Fewest-maps routes from the maps that can be opened now.</summary>
        private sealed class Routes
        {
            private readonly Dictionary<Grid, Grid> cameFrom = new();
            private readonly HashSet<Grid> open = new();

            public Routes(IReadOnlyList<AtlasMapNode> nodes)
            {
                var byGrid = new Dictionary<Grid, AtlasMapNode>();
                foreach (var node in nodes) if (!node.IsMistNode) byGrid[node.GridPosition] = node;

                var queue = new Queue<Grid>();
                foreach (var node in byGrid.Values.Where(n => n.State == AtlasMapNodeState.AccessibleNow))
                {
                    this.open.Add(node.GridPosition);
                    queue.Enqueue(node.GridPosition);
                }

                while (queue.TryDequeue(out var current))
                {
                    // An outpost is a dead end: nothing is reached through it.
                    if (!byGrid.TryGetValue(current, out var node) || node.MapId == OutpostMapId) continue;
                    foreach (var next in node.ConnectedGridPositions)
                    {
                        if (byGrid.ContainsKey(next) && !this.open.Contains(next) && this.cameFrom.TryAdd(next, current)) queue.Enqueue(next);
                    }
                }
            }

            public List<Grid>? To(Grid target)
            {
                if (!this.open.Contains(target) && !this.cameFrom.ContainsKey(target)) return null;
                var path = new List<Grid> { target };
                while (this.cameFrom.TryGetValue(path[^1], out var previous)) path.Add(previous);
                path.Reverse();
                return path;
            }
        }
    }
}
