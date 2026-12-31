// <copyright file="Overview.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Numerics;

internal readonly record struct GridKey(int X, int Y)
{
    public Vector2 Point => new(this.X, this.Y);
}

internal readonly record struct Sample(Vector2 Grid, Vector2 Screen);

// Estimate the camera from the current snapshot only. The stored terrain never
// depends on a widget's screen position, visibility, size or generation.
internal readonly record struct Camera(Vector2 X, Vector2 Y, Vector2 Pan)
{
    public Vector2 Project(Vector2 grid) => grid.X * this.X + grid.Y * this.Y + this.Pan;
    public float Scale => (this.X.Length() + this.Y.Length()) * .5f;
    public Vector2 Inverse(Vector2 screen)
    {
        var v = screen - this.Pan;
        return new Vector2(Cross(v, this.Y), Cross(this.X, v)) / Cross(this.X, this.Y);
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    // 2 * |det| / ||A||² is independent of pan, zoom and rotation. A floor
    // of 0.70 bounds the ratio between principal stretches to about 2.45.
    internal static bool WellConditioned(Vector2 x, Vector2 y)
    {
        var energy = x.LengthSquared() + y.LengthSquared();
        return float.IsFinite(energy) && energy > 0 && 2 * MathF.Abs(Cross(x, y)) >= .70f * energy;
    }

    public bool Similar(Camera other, float tolerance) =>
        Vector2.DistanceSquared(this.X, other.X) + Vector2.DistanceSquared(this.Y, other.Y) < tolerance * tolerance;

    public static bool TryFit(ReadOnlySpan<Sample> points, out Camera best)
    {
        best = default;
        var maxVotes = 0;
        var bestError = float.PositiveInfinity;
        // Atlas nodes are jittered within their cells. Prefer agreement over
        // long baselines, ignoring stale or untransformed widget coordinates.
        for (var i = 0; i < points.Length - 2; i++)
        for (var j = i + 1; j < points.Length - 1; j++)
        for (var k = j + 1; k < points.Length; k++)
        {
            var u = points[j].Grid - points[i].Grid;
            var v = points[k].Grid - points[i].Grid;
            var det = Cross(u, v);
            if (MathF.Abs(det) < .5f) continue;
            var a = points[j].Screen - points[i].Screen;
            var b = points[k].Screen - points[i].Screen;
            var x = (a * v.Y - b * u.Y) / det;
            var y = (b * u.X - a * v.X) / det;
            var scale = (x.Length() + y.Length()) * .5f;
            if (!(scale > .05f && scale < 10000 && WellConditioned(x, y))) continue;
            var model = new Camera(x, y, points[i].Screen - x * points[i].Grid.X - y * points[i].Grid.Y);
            var limit = MathF.Max(12, scale * 1.25f);
            var votes = 0;
            var error = 0f;
            foreach (var p in points)
            {
                var dist = Vector2.DistanceSquared(model.Project(p.Grid), p.Screen);
                if (!(dist <= limit * limit)) continue;
                votes++;
                error += dist;
            }

            if (votes < maxVotes || (votes == maxVotes && error >= bestError)) continue;
            best = model;
            maxVotes = votes;
            bestError = error;
        }

        return maxVotes >= 3 && maxVotes * 2 > points.Length;
    }
}

internal sealed class Overview
{
    private Camera? candidate;
    private int agreements;
    public readonly Dictionary<GridKey, byte> Terrain = new();
    public const byte Mist = 255;
    public Vector2? Player { get; private set; }
    public Vector2? Start { get; private set; }
    public Vector2 Center { get; private set; }
    public Vector2 HalfView { get; private set; }
    public int Revision { get; private set; }
    public int TerrainRevision { get; private set; }
    public Camera Basis { get; private set; } = new(Vector2.UnitX, Vector2.UnitY, Vector2.Zero);
    public float Zoom { get; private set; }
    public bool Tracking { get; private set; }
    public bool HasAxes { get; private set; }
    public Vector2? Estimate { get; set; }

    public void RestoreAxes(Vector2 x, Vector2 y)
    {
        if (this.HasAxes || !Camera.WellConditioned(x, y)) return;
        var axes = new Camera(x, y, Vector2.Zero);
        if (Math.Abs(axes.Scale - 1) > .01f) return;
        this.Basis = axes;
        this.HasAxes = true;
        this.Revision++;
    }

    // A visible cell can locate the region without claiming a viewport
    // size or publishing a guessed projection to either tracker.
    internal static Vector2? NearestVisible(ReadOnlySpan<Sample> points, Vector2 display)
    {
        var best = float.PositiveInfinity;
        Vector2? grid = null;
        foreach (var sample in points)
        {
            var p = sample.Screen;
            if (p.X <= 0 || p.X >= display.X || p.Y <= 0 || p.Y >= display.Y) continue;
            var d = Vector2.DistanceSquared(p, display * .5f);
            if (d >= best) continue;
            best = d;
            grid = sample.Grid;
        }

        return grid;
    }

    public void Reset()
    {
        this.Terrain.Clear();
        this.TerrainRevision++;
        this.CloseView();
    }

    public void CloseView()
    {
        this.candidate = null;
        this.Player = this.Start = this.Estimate = null;
        this.HasAxes = false;
        this.Tracking = false;
        this.Basis = new Camera(Vector2.UnitX, Vector2.UnitY, Vector2.Zero);
        this.Zoom = 0;
        this.Revision++;
    }

    public void Add(GridKey key, byte biome, bool mist)
    {
        if (key.X is < -524288 or > 524288 || key.Y is < -524288 or > 524288) return;
        if (this.Terrain.TryGetValue(key, out var old) && (mist || old == biome)) return;
        this.Terrain[key] = mist ? Mist : biome;
        this.TerrainRevision++;
        this.Revision++;
    }

    public void Locate(GridKey key) => this.Player = key.Point;

    // Recheck against independent widget snapshots, not every frame. A single
    // bad fit must never replace a working orientation or erase the map.
    public bool Track(ReadOnlySpan<Sample> points, Vector2 display, bool refresh, bool allowSparse = false)
    {
        if (!this.Start.HasValue)
        {
            if (this.HasAxes && points.Length >= 3 && this.Follow(points, display)) return true;
            if (this.Calibrate(points, display)) return true;
            return allowSparse && this.HasAxes && points.Length == 2 && this.Follow(points, display);
        }
        if (refresh && this.Calibrate(points, display)) return true;
        return this.Follow(points, display);
    }

    public bool Calibrate(ReadOnlySpan<Sample> points, Vector2 display)
    {
        if (!Camera.TryFit(points, out var camera))
        {
            this.candidate = null;
            return false;
        }

        var basis = new Camera(camera.X / camera.Scale, camera.Y / camera.Scale, Vector2.Zero);
        if (this.Start.HasValue)
        {
            if (basis.Similar(this.Basis, .15f) && this.Tracking)
            {
                this.candidate = null;
                return false;
            }

            if (this.candidate is not { } pending || !pending.Similar(basis, .09f))
            {
                this.candidate = basis;
                this.agreements = 1;
                return false;
            }

            if (++this.agreements < 3) return false;
        }

        // Commit only after the proposed transform also tracks the view.
        var old = this.Basis;
        var start = this.Start;
        this.Basis = basis;
        if (!this.Follow(points, display, camera.Scale))
        {
            this.Basis = old;
            this.candidate = null;
            return false;
        }

        if (start.HasValue) this.Start = basis.Project(old.Inverse(start.Value));
        this.candidate = null;
        this.Revision++;
        return true;
    }

    public bool Follow(ReadOnlySpan<Sample> points, Vector2 display, float initialZoom = 0)
    {
        if (points.Length < 2) return false;
        Span<float> slopes = stackalloc float[points.Length * (points.Length - 1) / 2];
        Span<float> xs = stackalloc float[points.Length];
        Span<float> ys = stackalloc float[points.Length];
        var n = 0;
        for (var i = 0; i < points.Length; i++)
        for (var j = i + 1; j < points.Length; j++)
        {
            var d = this.Basis.Project(points[j].Grid - points[i].Grid);
            var s = points[j].Screen - points[i].Screen;
            if (d.LengthSquared() < 1) continue;
            var z = Vector2.Dot(s, d) / d.LengthSquared();
            if (z > .05f && z < 10000 && (s - z * d).Length() <= z * 2.5f + 12) slopes[n++] = z;
        }

        if (n == 0) return false;
        slopes[..n].Sort();
        var zoom = initialZoom > 0 ? initialZoom : slopes[n / 2];
        if (initialZoom == 0 && this.Zoom > 0 && MathF.Abs(zoom / this.Zoom - 1) < .015f) zoom = this.Zoom;
        for (var i = 0; i < points.Length; i++)
        {
            var center = this.Basis.Project(points[i].Grid) + (display * .5f - points[i].Screen) / zoom;
            xs[i] = center.X;
            ys[i] = center.Y;
        }

        xs.Sort();
        ys.Sort();
        var estimate = new Vector2(xs[xs.Length / 2], ys[ys.Length / 2]);
        var votes = 0;
        foreach (var p in points)
        {
            var error = (this.Basis.Project(p.Grid) - estimate) * zoom + display * .5f - p.Screen;
            if (error.Length() <= zoom * 2 + 16) votes++;
        }

        if (votes <= points.Length / 2) return false;
        this.Zoom = zoom;
        this.HalfView = display / (2 * zoom);
        this.Center = estimate;
        this.Start ??= estimate;
        this.Tracking = true;
        this.HasAxes = true;
        this.Estimate = null;
        return true;
    }

    public void Lost() => this.Tracking = false;
}
