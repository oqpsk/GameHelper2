// <copyright file="Panel.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Numerics;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using ImGuiNET;

internal sealed class Panel
{
    private const uint Gold = 0xff65ceff;
    private const uint Cyan = 0xffd9fa47;
    private const uint Grey = 0xffd4c6b9;
    private const uint Ink = 0xff18120a;
    private readonly TerrainLayer terrain = new();

    public void Draw(ImDrawListPtr draw, Overview map, AtlasMinimapSettings options, Vector2 display, string origin, string view,
        (string Source, Vector2 Grid, uint Color)? pin = null, string? distance = null)
    {
        var scale = Math.Clamp(display.Y / 1440, .9f, 1.65f) * Math.Clamp(options.ScalePercent, 65, 200) / 100f;
        var width = MathF.Min(MathF.Min(display.X * .65f, display.Y * .88f), 320 * scale);
        scale = width / 320;
        var size = new Vector2(width, 216 * scale);
        var offset = new Vector2(Math.Clamp(options.Horizontal, 0, 100), Math.Clamp(options.Vertical, 0, 100)) / 100;
        var pos = (display - size) * offset;
        var end = pos + size;
        var alpha = (uint)(Math.Clamp(options.Opacity, 30, 100) * 255 / 100) << 24;
        draw.AddRectFilled(pos, end, alpha | 0x001a1108, 9 * scale);
        draw.AddRect(pos, end, 0x9979694a, 9 * scale);
        var lo = pos + new Vector2(9 * scale);
        var hi = end - new Vector2(9, 38) * scale;
        var area = hi - lo;
        this.terrain.Build(map, options.ShowRim, options.Biomes);
        Vector2 Project(Vector2 world) => this.terrain.ToPanel(world, lo, area);

        var target = pin is { } p ? Project(map.Basis.Project(p.Grid)) : (Vector2?)null;
        var color = (pin?.Color ?? 0) | 0xff000000;
        draw.PushClipRect(lo, hi, true);
        try
        {
            this.terrain.Draw(draw, lo, area, 0xff000000);
            var home = map.Player is { } grid ? map.Basis.Project(grid) : map.Start;
            var marker = home.HasValue ? Project(home.Value) : (Vector2?)null;
            if (target is { } goal)
            {
                var start = marker ?? Project(map.Center);
                var padding = new Vector2(8 * scale);
                var tip = Vector2.Clamp(goal, lo + padding, hi - padding);
                if (map.Player.HasValue)
                {
                    draw.AddLine(start, tip, Ink, 3.6f * scale);
                    draw.AddLine(start, tip, color, 1.7f * scale);
                }
            }

            if (marker is { } m && m.X >= lo.X && m.X <= hi.X && m.Y >= lo.Y && m.Y <= hi.Y)
                Marker(draw, m, scale, map.Player.HasValue);

            if (map.Tracking)
            {
                var focus = Vector2.Clamp(Project(map.Center), lo + new Vector2(3), hi - new Vector2(3));
                var half = this.terrain.Scale(map.HalfView) * area;
                Viewport(draw, focus, half, lo, hi, scale);
                if ((target ?? marker) is { } destination)
                {
                    var delta = destination - focus;
                    if ((Math.Abs(delta.X) > half.X || Math.Abs(delta.Y) > half.Y) && delta.Length() > 32 * scale)
                    {
                        var dir = Vector2.Normalize(delta);
                        var side = new Vector2(-dir.Y, dir.X);
                        var tip = focus + dir * 11 * scale;
                        draw.AddTriangleFilled(tip, tip - (dir * 9 + side * 5) * scale,
                            tip - (dir * 9 - side * 5) * scale, target.HasValue ? color : map.Player.HasValue ? Cyan : Grey);
                    }
                }
            }
            else if (map.Estimate is { } nearby)
            {
                var inset = new Vector2(10 * scale);
                var spot = Vector2.Clamp(Project(map.Basis.Project(nearby)), lo + inset, hi - inset);
                draw.AddCircle(spot, 9 * scale, Ink, 24, 4 * scale);
                draw.AddCircle(spot, 9 * scale, Gold, 24, 2 * scale);
            }

            if (target is { } point)
            {
                var margin = new Vector2(8 * scale);
                Diamond(draw, Vector2.Clamp(point, lo + margin, hi - margin), color, scale);
            }
        }
        finally
        {
            draw.PopClipRect();
        }

        var yLine = end.Y - 32 * scale;
        draw.AddLine(new(lo.X, yLine), new(hi.X, yLine), 0x8879694a);
        var leftLabel = pos + new Vector2(19, 200) * scale;
        var rightLabel = leftLabel + new Vector2(width * .5f, 0);
        if (map.Start.HasValue || map.Player.HasValue) Marker(draw, leftLabel, scale * .8f, map.Player.HasValue);
        if (target.HasValue)
        {
            Diamond(draw, rightLabel, color, scale * .85f);
            view = distance ?? $"({pin!.Value.Grid.X:0}, {pin.Value.Grid.Y:0})";
        }
        else if (map.Tracking) draw.AddRect(rightLabel - new Vector2(7, 5) * scale, rightLabel + new Vector2(7, 5) * scale, Gold, 1, ImDrawFlags.None, 2 * scale);
        else if (map.Estimate.HasValue) draw.AddCircle(rightLabel, 6 * scale, Gold, 20, 2 * scale);
        var fontSize = Math.Min(16 * scale, ImGui.GetFontSize() * 114 * scale /
            Math.Max(1, Math.Max(ImGui.CalcTextSize(origin).X, ImGui.CalcTextSize(view).X)));
        var textOffset = new Vector2(15 * scale, -fontSize / 2);
        if (map.Start.HasValue || map.Player.HasValue) draw.AddText(ImGui.GetFont(), fontSize, leftLabel + textOffset, 0xfff9f0db, origin);
        draw.AddText(ImGui.GetFont(), fontSize, rightLabel + textOffset, map.Tracking || target.HasValue ? 0xfff9f0db : Gold, view);
    }

    private static void Diamond(ImDrawListPtr draw, Vector2 point, uint color, float scale)
    {
        var dx = new Vector2(7 * scale, 0);
        var dy = new Vector2(0, 7 * scale);
        draw.AddQuadFilled(point - dx, point - dy, point + dx, point + dy, color);
        draw.AddQuad(point - dx, point - dy, point + dx, point + dy, Ink, 2 * scale);
        draw.AddCircleFilled(point, 2.4f * scale, Ink, 12);
    }

    private static void Viewport(ImDrawListPtr draw, Vector2 focus, Vector2 half, Vector2 lo, Vector2 hi, float scale)
    {
        var margin = new Vector2(2 * scale);
        var a = Vector2.Max(lo + margin, focus - half);
        var b = Vector2.Min(hi - margin, focus + half);
        if (half.X >= 14 * scale && half.Y >= 10 * scale)
        {
            draw.AddRectFilled(a, b, 0x1865ceff);
            draw.AddRect(a, b, Ink, 1, ImDrawFlags.None, 4 * scale);
            draw.AddRect(a, b, Gold, 1, ImDrawFlags.None, 2 * scale);
            return;
        }

        // For a tiny field of view show a locator, not an exaggerated rectangle.
        var radius = new Vector2(15, 11) * scale;
        var center = Vector2.Clamp(focus, lo + radius + margin, hi - radius - margin);
        for (var i = 0; i < 4; i++)
        {
            var sign = new Vector2((i & 1) == 0 ? 1 : -1, (i & 2) == 0 ? 1 : -1);
            var p = center + sign * radius;
            var x = p - new Vector2(sign.X * 7 * scale, 0);
            var y = p - new Vector2(0, sign.Y * 6 * scale);
            draw.AddLine(p, x, Ink, 4 * scale);
            draw.AddLine(p, y, Ink, 4 * scale);
            draw.AddLine(p, x, Gold, 2 * scale);
            draw.AddLine(p, y, Gold, 2 * scale);
        }

        draw.AddCircleFilled(focus, 1.6f * scale, Gold);
    }

    private static void Marker(ImDrawListPtr draw, Vector2 center, float scale, bool player)
    {
        draw.AddCircleFilled(center, 8 * scale, Ink, 20);
        if (player)
        {
            draw.AddCircle(center, 6 * scale, Cyan, 20, 2 * scale);
            draw.AddCircleFilled(center, 2.5f * scale, Cyan, 12);
        }
        else
        {
            var x = new Vector2(6 * scale, 0);
            var y = new Vector2(0, 6 * scale);
            draw.AddQuad(center - x, center - y, center + x, center + y, Grey, 2 * scale);
        }
    }
}
