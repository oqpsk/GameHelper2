// <copyright file="Overview.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Numerics;
using GameHelper.RemoteObjects.States.InGameStateObjects;

internal readonly record struct GridKey(int X, int Y);
internal readonly record struct Sample(Vector2 World, Vector2 Screen);
internal readonly record struct Dot(Vector2 World, AtlasMapNodeState State);
internal readonly record struct Camera(float Zoom, Vector2 Pan)
{
    public Vector2 World(Vector2 screen) => (screen - this.Pan) / this.Zoom;

    // Fit the live widgets to their original centers. Grid coordinates are identities,
    // not pixel positions. Atlas layouts can have irregular spacing.
    public static bool TryFit(ReadOnlySpan<Sample> samples, out Camera result)
    {
        result = default;
        var best = 0;
        var bestSpan = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            for (var j = i + 1; j < samples.Length; j++)
            {
                var delta = samples[j].World - samples[i].World;
                var span = delta.LengthSquared();
                if (span < 64) continue;
                var scale = Vector2.Dot(samples[j].Screen - samples[i].Screen, delta) / span;
                if (!float.IsFinite(scale) || scale is < .01f or > 100f) continue;
                var pan = samples[i].Screen - samples[i].World * scale;
                var count = 0;
                foreach (var p in samples)
                    if (Vector2.DistanceSquared(p.World * scale + pan, p.Screen) <= 36) count++;
                if (count < 2 || count <= samples.Length / 2 || count < best || (count == best && span <= bestSpan))
                    continue;
                best = count;
                bestSpan = span;
                result = new Camera(scale, pan);
            }
        }

        return best >= 2;
    }
}

internal sealed class Overview
{
    public readonly Dictionary<GridKey, Dot> Nodes = new();
    public readonly HashSet<(GridKey From, GridKey To)> Links = new();
    public Vector2? Player { get; private set; }
    public Vector2 Start { get; private set; }
    public Vector2 Center { get; private set; }
    public Vector2 HalfView { get; private set; }
    public Vector2 Min { get; private set; }
    public Vector2 Max { get; private set; }
    public Camera Camera { get; private set; } = new(1, Vector2.Zero);

    public void Reset(Vector2 display)
    {
        this.Nodes.Clear();
        this.Links.Clear();
        this.Player = null;
        this.Start = this.Center = this.HalfView = display / 2;
        this.Min = Vector2.Zero;
        this.Max = display;
        this.Camera = new Camera(1, Vector2.Zero);
    }

    public void Add(GridKey key, Vector2 screen, AtlasMapNodeState state)
    {
        var point = this.Camera.World(screen);
        this.Nodes[key] = new Dot(point, state);
        this.Min = Vector2.Min(this.Min, point);
        this.Max = Vector2.Max(this.Max, point);
    }

    public void Connect(GridKey a, GridKey b)
    {
        if (a == b) return;
        this.Links.Add(a.X < b.X || (a.X == b.X && a.Y < b.Y) ? (a, b) : (b, a));
    }

    public void Locate(GridKey key)
    {
        if (this.Nodes.TryGetValue(key, out var node)) this.Player = node.World;
    }

    public bool Follow(ReadOnlySpan<Sample> samples, Vector2 display)
    {
        if (!Camera.TryFit(samples, out var camera)) return false;
        this.Camera = camera;
        this.Center = camera.World(display / 2);
        this.HalfView = display / (2 * camera.Zoom);
        // Keep the overview still while panning inside it. Extend only when the
        // camera actually leaves the known area, not on each pixel of a drag.
        if (this.Center.X < this.Min.X || this.Center.Y < this.Min.Y ||
            this.Center.X > this.Max.X || this.Center.Y > this.Max.Y)
        {
            this.Min = Vector2.Min(this.Min, this.Center - this.HalfView);
            this.Max = Vector2.Max(this.Max, this.Center + this.HalfView);
        }

        return true;
    }
}
