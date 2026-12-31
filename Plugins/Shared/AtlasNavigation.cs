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
    private readonly List<(AtlasMapNode Node, Vector2 Screen, float Distance)> nearby = new();
    private readonly Dictionary<nint, AtlasMapNode> byAddress = new();
    private bool resample;
    private const string OrientationKey = "oqpsk.AtlasNavigation.axes.v1";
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
        this.count = 0;
        this.anchors.Clear();
        this.nearby.Clear();
        this.byAddress.Clear();
        this.resample = false;
        this.byIndex.Clear();
        this.fallback.CloseView();
        this.nextRetry = this.lastFrame = this.lastGood = 0;
    }

    internal void Update(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers,
        Vector2 display, long now, Overview map, string character)
    {
        // A plugin reload loses its local state. Only reuse the linear axes;
        // the viewport, zoom and player must be measured on the current Atlas.
        if (!map.HasAxes && AppDomain.CurrentDomain.GetData(OrientationKey) is
            (string owner, Vector2 x, Vector2 y) && owner == character)
            map.RestoreAxes(x, y);
        var revision = map.Revision;
        this.Track(atlas, maps, markers, display, now, map, true);
        if (map.Tracking && map.Revision != revision)
            AppDomain.CurrentDomain.SetData(OrientationKey, (character, map.Basis.X, map.Basis.Y));
        if (map.Tracking)
            AppDomain.CurrentDomain.SetData(CameraKey, (character, display, map.Basis.X, map.Basis.Y,
                map.Center, map.Zoom, map.Player.HasValue, map.Player.GetValueOrDefault(), this.lastGood));
        else AppDomain.CurrentDomain.SetData(CameraKey, null);
    }

    private void Track(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers,
        Vector2 display, long now, Overview map, bool terrain)
    {
        var refresh = this.IndexSnapshot(maps, markers, map, terrain);
        if (refresh || now >= this.nextRetry)
        {
            if (this.SampleView(atlas, display, map, refresh))
            {
                this.lastGood = now;
                this.nextRetry = 0;
            }
            else this.nextRetry = now + 100;
        }

        if (now - this.lastGood > 500) map.Lost();
    }

    // The host reuses the list but replaces the nodes. Marker resolution and
    // terrain updates must continue even when a frame cannot be calibrated.
    internal bool IndexSnapshot(IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers,
        Overview map, bool terrain)
    {
        var refresh = !ReferenceEquals(maps.FirstOrDefault(), this.head) || maps.Count != this.count;
        if (refresh)
        {
            this.nearby.Clear();
            this.anchors.Clear();
            map.Estimate = null;
            this.byIndex.Clear();
            this.byAddress.Clear();
            foreach (var node in maps)
            {
                var key = Key(node);
                if (terrain) map.Add(key, node.BiomeId, node.IsMistNode);
                if (!node.IsMistNode) this.byIndex[node.Index] = key;
                if (node.Address != 0) this.byAddress[node.Address] = node;
            }

            this.head = maps.FirstOrDefault();
            this.count = maps.Count;
        }

        foreach (var marker in markers)
        {
            if (!this.byIndex.TryGetValue(marker.MapNodeIndex, out var key)) continue;
            map.Locate(key);
            break;
        }

        return refresh;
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

    private bool SampleView(UiElementBase atlas, Vector2 display, Overview map, bool refresh)
    {
        if (this.head == null) return false;
        Span<Sample> samples = stackalloc Sample[20];
        if (!refresh && !this.resample && this.anchors.Count > 0)
        {
            var n = 0;
            foreach (var node in this.anchors)
            {
                if (Center(atlas.FindChildByAddress(node.Index, node.Address)) is not { } point ||
                    !InRange(point, display, 1)) continue;
                Append(samples, ref n, new(Key(node).Point, point));
            }

            if (n >= 3 && map.Track(samples[..n], display, false)) return true;
        }

        // Match the current widget order by address, even if every saved
        // child index has shifted since the last node snapshot.
        this.nearby.Clear();
        var total = atlas.TotalChildrens;
        if (total is <= 0 or > 30000)
        {
            map.Estimate = null;
            return false;
        }
        for (var i = 0; i < total; i++)
        {
            var child = atlas[i];
            if (child != null && this.byAddress.ContainsKey(child.Address) && Center(child) is { } point)
                this.AddWidget(child.Address, point, display);
        }

        this.resample = !this.FitNearby(map, display, refresh);
        return !this.resample;
    }

    internal void AddWidget(nint address, Vector2 point, Vector2 display)
    {
        if (this.byAddress.TryGetValue(address, out var node) && InRange(point, display, 2))
            this.nearby.Add((node, point, Vector2.DistanceSquared(point, display * .5f)));
    }

    private static bool InRange(Vector2 p, Vector2 display, int margin) =>
        p.X >= -margin * display.X && p.X <= (1 + margin) * display.X &&
        p.Y >= -margin * display.Y && p.Y <= (1 + margin) * display.Y;

    private static bool Append(Span<Sample> samples, ref int count, Sample next)
    {
        for (var j = 0; j < count; j++)
            if (samples[j].Grid == next.Grid || samples[j].Screen == next.Screen) return false;
        samples[count++] = next;
        return true;
    }

    // Spread anchors across the screen. Sampling every Nth child used to
    // repeatedly select the same row or overlapping fog placeholders.
    internal bool FitNearby(Overview map, Vector2 display, bool refresh)
    {
        this.nearby.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        Span<Sample> samples = stackalloc Sample[20];
        Span<int> slots = stackalloc int[20];
        map.Estimate = null;
        for (var pass = 0; pass < 3; pass++)
        {
            this.anchors.Clear();
            slots.Fill(-1);
            var n = 0;
            var margin = pass == 0 ? 0 : pass == 1 ? 1 : 2;
            for (var i = 0; i < this.nearby.Count; i++)
            {
                var (node, point, _) = this.nearby[i];
                if (pass < 2 && node.IsMistNode || !InRange(point, display, margin)) continue;
                var uv = (point / display + new Vector2(margin)) / (2 * margin + 1);
                var slot = Math.Min(4, (int)(5 * uv.X)) + 5 * Math.Min(3, (int)(4 * uv.Y));
                if (slots[slot] == -1) slots[slot] = i;
            }

            // Fill remaining slots from nearest unique widgets.
            for (var k = -slots.Length; k < this.nearby.Count && n < samples.Length; k++)
            {
                var i = k < 0 ? slots[k + slots.Length] : k;
                if (i < 0) continue;
                var (node, point, _) = this.nearby[i];
                if (pass < 2 && node.IsMistNode || !InRange(point, display, margin)) continue;
                if (Append(samples, ref n, new(Key(node).Point, point))) this.anchors.Add(node);
            }

            if (pass == 0) map.Estimate = Overview.NearestVisible(samples[..n], display);
            if (n < 3 && !(n == 2 && pass == 0 && map.HasAxes)) continue;
            if (!map.Track(samples[..n], display, refresh, pass == 0))
            {
                // Never count multiple fits of one GH snapshot as new evidence.
                if (map.Start.HasValue) refresh = false;
                continue;
            }
            map.Estimate = null;
            return true;
        }

        return false;
    }
}
