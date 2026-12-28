// <copyright file="TerrainLayer.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Numerics;
using ImGuiNET;

// Rasterize the union of nearby grid cells. Scanline runs keep the draw cost
// bounded by the size of the overview, independent of the size of the Atlas.
internal sealed class TerrainLayer
{
    private const int W = 180;
    private const int H = 100;
    private const int Count = W * H;
    private readonly float[] weights = new float[Count];
    private readonly uint[] colors = new uint[Count];
    private readonly List<(Vector2 Low, Vector2 High, uint Color)> runs = new();
    private int version = -1;
    private Vector2? player;
    private bool rim;
    private bool biomes;
    private Vector2 origin;
    private float factor;
    public int RunCount => this.runs.Count;
    public Vector2 Project(Vector2 world) => (world - this.origin) * this.factor + new Vector2(W, H) * .5f;
    public Vector2 Scale(Vector2 size) => size * this.factor / new Vector2(W, H);
    public uint Pixel(int x, int y) => this.colors[x + y * W];

    // Biome identifiers follow Atlas2/json/biome.json. Colors are ImGui ABGR.
    private static uint Color(byte biome) => biome switch
    {
        Overview.Mist => 0xff483629,
        0 or 10 => 0xff84542a,
        1 => 0xff998a7c,
        2 or 11 => 0xff60947b,
        3 => 0xff567041,
        4 => 0xff747645,
        5 => 0xff5b90b6,
        6 or 7 or 8 or 9 or 12 or 13 or 14 or 15 => 0xff707dab,
        _ => 0xff837246,
    };

    public void Build(Overview map, bool showRim, bool useBiomes)
    {
        if (this.version == map.Revision && this.player == map.Player && this.rim == showRim && this.biomes == useBiomes) return;
        this.version = map.Revision;
        this.player = map.Player;
        this.rim = showRim;
        this.biomes = useBiomes;
        this.runs.Clear();
        Array.Clear(this.colors);
        Array.Fill(this.weights, float.PositiveInfinity);

        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);
        var points = new List<(Vector2 Position, byte Id)>(map.Terrain.Count);
        var spacing = new List<float>();
        var sparse = new List<(Vector2 Position, byte Id)>();
        var known = new HashSet<(int, int)>();
        foreach (var (key, id) in map.Terrain)
            if (id != Overview.Mist) known.Add((key.X >> 4, key.Y >> 4));

        // Keep one chunk of fog around revealed regions, including all
        // unreachable land. Distant placeholder-only chunks are not landmarks.
        var fringe = new HashSet<(int, int)>();
        foreach (var (cx, cy) in known)
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
                fringe.Add((cx + dx, cy + dy));
        foreach (var (key, biome) in map.Terrain)
        {
            if (biome == Overview.Mist &&
                (!showRim || (known.Count > 0 && !fringe.Contains((key.X >> 4, key.Y >> 4))))) continue;
            var p = map.Basis.Project(key.Point);
            var nearest = 1000;
            // A lone placeholder or a corrupt grid coordinate must not
            // collapse a region to one pixel. Keep distant groups intact.
            for (var y = -4; y <= 4; y++)
            for (var x = -4; x <= 4; x++)
            {
                var d = x * x + y * y;
                if (d == 0 || d >= nearest) continue;
                if (map.Terrain.TryGetValue(new(key.X + x, key.Y + y), out var neighbor) &&
                    (showRim || neighbor != Overview.Mist)) nearest = d;
            }

            if (nearest == 1000 && map.Terrain.Count > 16 && map.Player != key.Point)
            {
                sparse.Add((p, biome));
                continue;
            }
            if (nearest != 1000 && spacing.Count < 1024) spacing.Add(MathF.Sqrt(nearest));
            points.Add((p, biome));
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        // Retain unconnected edges near the main body. Sparse grids with
        // widely spaced keys must still render without any close pairs.
        var sparseGrid = sparse.Count > points.Count;
        var margin = Vector2.Max(new Vector2(10), (max - min) * .25f);
        var low = min - margin;
        var high = max + margin;
        foreach (var item in sparse)
        {
            var p = item.Position;
            if (!sparseGrid && (p.X < low.X || p.X > high.X || p.Y < low.Y || p.Y > high.Y)) continue;
            points.Add(item);
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        if (sparseGrid && points.Count > 1)
        {
            spacing.Clear();
            for (var i = 0; i < Math.Min(48, points.Count); i++)
            {
                var d = float.PositiveInfinity;
                foreach (var p in points)
                    if (p.Position != points[i].Position)
                        d = Math.Min(d, Vector2.DistanceSquared(p.Position, points[i].Position));
                if (float.IsFinite(d)) spacing.Add(MathF.Sqrt(d));
            }
        }

        if (points.Count == 0)
        {
            this.origin = map.Center;
            this.factor = 1;
            return;
        }

        spacing.Sort();
        var pitch = spacing.Count == 0 ? 1 : spacing[spacing.Count / 2];
        this.origin = (min + max) / 2;
        var extent = max - min + new Vector2(pitch * 3);
        this.factor = Math.Min((W - 6) / extent.X, (H - 6) / extent.Y);
        var radius = Math.Max(1.15f, pitch * this.factor * 1.08f);
        foreach (var (position, id) in points)
        {
            var p = this.Project(position);
            var mist = id == Overview.Mist;
            var color = Color(mist || useBiomes ? id : (byte)2);
            var r2 = radius * radius;
            for (var y = Math.Max(1, (int)(p.Y - radius)); y < H - 1 && y <= p.Y + radius; y++)
            for (var x = Math.Max(1, (int)(p.X - radius)); x < W - 1 && x <= p.X + radius; x++)
            {
                var d = Vector2.DistanceSquared(p, new Vector2(x + .5f, y + .5f));
                var index = x + y * W;
                if (d > r2) continue;
                var score = mist ? d + r2 * .45f : d;
                if (score >= this.weights[index]) continue;
                this.colors[index] = color;
                this.weights[index] = score;
            }
        }

        // Both concave shorelines and internal holes have their own outline.
        var filled = (uint[])this.colors.Clone();
        for (var i = W + 1; i < Count - W - 1; i++)
        {
            var c = filled[i];
            if (c == 0) continue;
            bool Edge(uint other) => other == 0 || (c != Color(Overview.Mist) && other == Color(Overview.Mist));
            if (Edge(filled[i - W]) || Edge(filled[i + W]) || Edge(filled[i - 1]) || Edge(filled[i + 1]))
                this.colors[i] = c == Color(Overview.Mist) ? 0xff735842 : 0xffcac58e;
        }

        // Coarsen dense mosaics as a whole instead of truncating half a map.
        for (var step = 1; step <= 2; step++)
        {
            this.runs.Clear();
            for (var y = 0; y < H; y += step)
            for (var x = 0; x < W;)
            {
                var start = x;
                var c = this.Pixel(x, y);
                do { x += step; } while (x < W && this.Pixel(x, y) == c);
                if (c != 0) this.runs.Add((new(start, y), new(x, y + step), c));
            }

            if (this.runs.Count <= 6000) break;
        }
    }

    public void Draw(ImDrawListPtr draw, Vector2 low, Vector2 size, uint alpha)
    {
        var unit = size / new Vector2(W, H);
        foreach (var run in this.runs)
            draw.AddRectFilled(low + unit * run.Low, low + unit * run.High, (run.Color & 0xffffff) | alpha);
    }

    public Vector2 ToPanel(Vector2 world, Vector2 low, Vector2 size) =>
        low + this.Project(world) * size / new Vector2(W, H);
}
