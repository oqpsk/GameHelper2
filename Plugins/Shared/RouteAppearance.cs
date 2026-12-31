// <copyright file="RouteAppearance.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace TrackerUI;

using System.Numerics;
using GameHelper.Localization;
using GameHelper.Utils;
using ImGuiNET;

// Compiled into each tracker. No shared settings or runtime plugin dependency.
internal readonly struct RouteAppearance(Vector4 tint, int pixels)
{
    private readonly uint color = ImGuiHelper.Color(tint);
    private readonly uint outline = ImGuiHelper.Color(new Vector4(0, 0, 0, .9f * tint.W));
    private readonly float width = Math.Clamp(pixels, 1, 14);

    internal static void Edit(PluginLocalization text, ref Vector4 color, ref int width)
    {
        ImGui.ColorEdit4(text.Label("route.color", "Route color", "RouteColor"), ref color);
        ImGui.SliderInt(text.Label("route.width", "Line width", "RouteWidth"), ref width, 1, 14, "%d px",
            ImGuiSliderFlags.AlwaysClamp);
    }

    internal void Line(ImDrawListPtr draw, Vector2 from, Vector2 to)
    {
        draw.AddLine(from, to, this.outline, this.width + 4);
        draw.AddLine(from, to, this.color, this.width);
    }

    // Place arrows on the visible part only, even if both endpoints are far outside the viewport.
    internal static int ArrowPositions(Vector2 from, Vector2 to, Vector2 screen, float width,
        Span<Vector2> tips, out Vector2 direction)
    {
        direction = default;
        var delta = to - from;
        var length = delta.Length();
        if (!float.IsFinite(length) || length < 1 || tips.IsEmpty) return 0;
        direction = delta / length;
        var lo = 0f;
        var hi = length;
        if (!Clip(from.X, direction.X, screen.X, ref lo, ref hi) ||
            !Clip(from.Y, direction.Y, screen.Y, ref lo, ref hi)) return 0;

        var arrow = 14 + width;
        var visible = hi - lo;
        if (visible < arrow + 16) return 0;
        var count = Math.Clamp((int)(visible / 145f) + 1, 1, Math.Min(9, tips.Length));
        var spacing = visible / count;
        for (var i = 0; i < count; i++)
            tips[i] = from + direction * (lo + (i + .5f) * spacing + arrow * .5f);
        return count;
    }

    private static bool Clip(float start, float direction, float extent, ref float lo, ref float hi)
    {
        if (extent <= 24) return false;
        if (MathF.Abs(direction) < 1e-7f) return start >= 0 && start <= extent;
        var a = (12 - start) / direction;
        var b = (extent - 12 - start) / direction;
        lo = MathF.Max(lo, MathF.Min(a, b));
        hi = MathF.Min(hi, MathF.Max(a, b));
        return hi > lo;
    }

    internal void GuideLine(ImDrawListPtr draw, Vector2 from, Vector2 to, Vector2 display)
    {
        if (!float.IsFinite(Vector2.DistanceSquared(from, to))) return;
        var delta = to - from;
        var length = delta.Length();
        if (length < 1) return;
        var unit = delta / length;
        var lo = 0f;
        var hi = length;
        if (!Clip(from.X, unit.X, display.X, ref lo, ref hi) ||
            !Clip(from.Y, unit.Y, display.Y, ref lo, ref hi)) return;
        this.Line(draw, from + lo * unit, from + hi * unit);
        Span<Vector2> tips = stackalloc Vector2[9];
        var count = ArrowPositions(from, to, display, this.width, tips, out var direction);
        for (var i = 0; i < count; i++) this.Arrow(draw, tips[i], direction);
    }

    internal void Ring(ImDrawListPtr draw, Vector2 point, float radius)
    {
        var stroke = MathF.Min(this.width, radius * .45f);
        draw.AddCircle(point, radius, this.outline, 40, stroke + 4);
        draw.AddCircle(point, radius, this.color, 40, stroke);
    }

    internal void Arrow(ImDrawListPtr draw, Vector2 tip, Vector2 direction)
    {
        var length = 14 + this.width;
        var tail = tip - direction * length;
        var side = new Vector2(-direction.Y, direction.X) * (length * .55f);
        draw.AddTriangleFilled(tip + direction * 4, tail - direction * 2 + side * 1.3f,
            tail - direction * 2 - side * 1.3f, this.outline);
        draw.AddTriangleFilled(tip, tail + side, tail - side, this.color);
    }
}
