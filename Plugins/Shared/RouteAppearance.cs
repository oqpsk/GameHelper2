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
