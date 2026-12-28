// <copyright file="DirectGuide.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using System.Numerics;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

// Exactly one segment. Keep the true off-screen target so clipping preserves direction.
internal readonly record struct DirectGuide(Vector2 Start, Vector2 End)
{
    public static DirectGuide? Create(Vector2 screen, Vector2? current, Vector2 target)
    {
        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y) || screen.X <= 0 || screen.Y <= 0)
            return null;

        var origin = current is { } p && p.X > 0 && p.X < screen.X && p.Y > 0 && p.Y < screen.Y
            ? p : screen * .5f;
        return new DirectGuide(origin, target);
    }
}

// Bridge short gaps while the Atlas rebuilds widgets. Never reuse a point for another target.
internal sealed class GuideHold
{
    private Grid? grid;
    private Vector2 point;
    private long timestamp;

    public void Clear() => this.grid = null;

    public Vector2? Resolve(Grid target, Vector2? center, long now)
    {
        if (center is { } valid && float.IsFinite(valid.X) && float.IsFinite(valid.Y))
        {
            this.grid = target;
            this.timestamp = now;
            this.point = valid;
            return valid;
        }

        if (target.Equals(this.grid) && now - this.timestamp <= 180) return this.point;
        this.Clear();
        return null;
    }
}
