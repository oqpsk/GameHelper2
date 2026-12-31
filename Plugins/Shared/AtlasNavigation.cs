// <copyright file="AtlasNavigation.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace TrackerUI;

using System.Numerics;
using AtlasMinimap;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;

// Each plugin lives in its own collectible load context. Only BCL value tuples
// cross that boundary. Never pin plugin objects, delegates or game addresses.
internal sealed class AtlasNavigation
{
    private const string PinKey = "oqpsk.AtlasNavigation.pin.v1";
    private const string CameraKey = "oqpsk.AtlasNavigation.camera.v1";
    private readonly Overview fallback = new();
    private AtlasMapNode? head;
    private int count;
    private long nextRetry;
    private long lastGood;
    private long lastFrame;
    private readonly List<AtlasMapNode> anchors = new();
    private readonly List<(AtlasMapNode Node, float Distance)> nearest = new();
    private readonly Dictionary<int, GridKey> byIndex = new();

    internal static (string Source, Vector2 Grid, uint Color)? Current(string character)
    {
        if (AppDomain.CurrentDomain.GetData(PinKey) is (string name, string source, Vector2 grid, uint color, long time)
            && name == character && name.Length > 0 && Environment.TickCount64 - time < 700)
            return (source, grid, color);
        return null;
    }

    internal static void Pin(string character, string source, Vector2 grid, uint color) =>
        AppDomain.CurrentDomain.SetData(PinKey, (character, source, grid, color, Environment.TickCount64));

    internal static bool Superseded(string character, string source) =>
        Current(character) is { } other && other.Source != source;

    internal static void Clear(string source)
    {
        if (AppDomain.CurrentDomain.GetData(PinKey) is (string, string owner, Vector2, uint, long) && owner == source)
            AppDomain.CurrentDomain.SetData(PinKey, null);
    }

    internal void Reset(bool publisher = false)
    {
        if (publisher) AppDomain.CurrentDomain.SetData(CameraKey, null);
        this.head = null;
        this.anchors.Clear();
        this.nearest.Clear();
        this.byIndex.Clear();
        this.fallback.CloseView();
        this.nextRetry = this.lastFrame = this.lastGood = 0;
    }

    internal void Update(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers,
        Vector2 display, long now, Overview map, string character)
    {
        this.Track(atlas, maps, markers, display, now, map, true);
        if (map.Tracking)
            AppDomain.CurrentDomain.SetData(CameraKey, (character, display, map.Basis.X, map.Basis.Y,
                map.Center, map.Zoom, map.Player.HasValue, map.Player.GetValueOrDefault(), this.lastGood));
        else AppDomain.CurrentDomain.SetData(CameraKey, null);
    }

    private void Track(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers,
        Vector2 display, long now, Overview map, bool terrain)
    {
        if (now >= this.nextRetry)
        {
            if (this.SampleView(atlas, maps, display, map, terrain)) this.lastGood = now;
            else this.nextRetry = now + 80;
        }
        if (now - this.lastGood > 350) map.Lost();
        if (maps.Count == 0 || this.head == null) return;
        foreach (var marker in markers)
        {
            if (!this.byIndex.TryGetValue(marker.MapNodeIndex, out var key)) continue;
            map.Locate(key);
            break;
        }
    }

    internal (Vector2 From, Vector2 To)? Guide(string character, UiElementBase atlas,
        IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers, Vector2 display,
        Vector2 target, Vector2? widget)
    {
        var now = Environment.TickCount64;
        if (AppDomain.CurrentDomain.GetData(CameraKey) is
            (string name, Vector2 screen, Vector2 x, Vector2 y, Vector2 center, float zoom, bool located, Vector2 player, long at)
            && name == character && display == screen && now - at <= 250)
            return Project(display, new(x, y, default), center, zoom, located ? player : null, target, widget);

        // Standalone trackers use the same sampler only while guiding.
        if (now - this.lastFrame > 500) this.Reset();
        this.lastFrame = now;
        var map = this.fallback;
        this.Track(atlas, maps, markers, display, now, map, false);
        return map.Tracking ? Project(display, map.Basis, map.Center, map.Zoom, map.Player, target, widget) : null;
    }

    internal static (Vector2 From, Vector2 To)? Project(Vector2 screen, Camera basis, Vector2 center,
        float zoom, Vector2? player, Vector2 target, Vector2? widget)
    {
        if (!Camera.WellConditioned(basis.X, basis.Y) || !(zoom > .05f && zoom < 10000)) return null;
        var mid = screen * .5f;
        Vector2 Screen(Vector2 grid) => mid + (basis.Project(grid) - center) * zoom;
        bool Visible(Vector2 p) => p.X > 0 && p.X < screen.X && p.Y > 0 && p.Y < screen.Y;
        var to = Screen(target);
        if (!float.IsFinite(to.LengthSquared())) return null;
        // Grid projection is approximate. Snap only to a consistent visible widget.
        if (widget is { } exact && Visible(exact) && Vector2.Distance(exact, to) < zoom * 1.6f + 12)
            to = exact;
        var from = player is { } grid ? Screen(grid) : mid;
        if (!Visible(from)) from = mid;
        return (from, to);
    }

    private static GridKey Key(AtlasMapNode node) => new(node.GridPosition.X, node.GridPosition.Y);

    private static Vector2? Center(UiElementBase? widget)
    {
        if (widget == null) return null;
        var size = widget.Size;
        if (!(size.X > 0 && size.Y > 0)) return null;
        var center = widget.Position + size * .5f;
        return float.IsFinite(center.X) && float.IsFinite(center.Y) ? center : null;
    }

    private bool SampleView(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, Vector2 display, Overview map, bool terrain)
    {
        if (maps.Count == 0) return false;
        var refresh = this.head == null || !ReferenceEquals(maps[0], this.head) || this.count != maps.Count;
        if (refresh)
        {
            this.byIndex.Clear();
            foreach (var node in maps)
            {
                var key = Key(node);
                if (terrain) map.Add(key, node.BiomeId, node.IsMistNode);
                if (!node.IsMistNode) this.byIndex[node.Index] = key;
            }

            this.head = maps[0];
            this.count = maps.Count;
            // Reuse nearby live widgets while panning. Samples are for the
            // moving frame only. Hidden cells still contribute to geography.
            this.anchors.Clear();
            this.nearest.Clear();
            foreach (var node in maps)
            {
                var child = atlas[node.Index];
                if (child?.Address != node.Address || Center(child) is not { } point) continue;
                if (point.X < -display.X || point.X > 2 * display.X ||
                    point.Y < -display.Y || point.Y > 2 * display.Y) continue;
                this.nearest.Add((node, Vector2.DistanceSquared(point, display * .5f)));
            }

            this.nearest.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
            var step = Math.Max(1, Math.Min(160, this.nearest.Count) / 20);
            for (var i = 0; i < this.nearest.Count && this.anchors.Count < 20; i += step)
                this.anchors.Add(this.nearest[i].Node);
        }

        Span<Sample> samples = stackalloc Sample[20];
        var n = 0;
        foreach (var node in this.anchors)
        {
            if (Center(atlas.FindChildByAddress(node.Index, node.Address)) is not { } point ||
                point.X < -display.X || point.X > 2 * display.X ||
                point.Y < -display.Y || point.Y > 2 * display.Y) continue;
            var grid = Key(node).Point;
            var duplicate = false;
            for (var i = 0; i < n; i++)
                if (samples[i].Grid == grid || samples[i].Screen == point) { duplicate = true; break; }
            if (!duplicate) samples[n++] = new Sample(grid, point);
        }

        // A single stale pair can imply an arbitrary pan or scale near fog.
        if (n < 3 || !map.Track(samples[..n], display, refresh))
        {
            this.head = null; // resample nearby anchors even when GH reuses the snapshot
            return false;
        }

        return true;
    }
}
