// <copyright file="DirectGuide.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using System.Numerics;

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
