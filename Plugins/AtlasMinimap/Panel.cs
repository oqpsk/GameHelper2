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
    private readonly HashSet<(int, int)> pixels = new();

    public void Draw(ImDrawListPtr draw, Overview map, AtlasMinimapSettings options, Vector2 display, string origin, string view)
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
        var middle = (lo + hi) / 2;
        var ratios = (hi - lo - new Vector2(18 * scale)) / (map.Max - map.Min);
        var factor = Math.Min(ratios.X, ratios.Y);
        var translation = middle - (map.Max + map.Min) * (.5f * factor);
        Vector2 Project(Vector2 world) => translation + world * factor;

        draw.PushClipRect(lo, hi, true);
        try
        {
            for (var i = 1; i < 6; i++)
            {
                var x = lo.X + (hi.X - lo.X) * i / 6;
                draw.AddLine(new(x, lo.Y), new(x, hi.Y), 0x226c594b);
                if (i > 3) continue;
                var y = lo.Y + (hi.Y - lo.Y) * i / 4;
                draw.AddLine(new(lo.X, y), new(hi.X, y), 0x226c594b);
            }

            if (options.Links)
            {
                var budget = 3000;
                foreach (var (a, b) in map.Links)
                {
                    if (!map.Nodes.TryGetValue(a, out var left) || !map.Nodes.TryGetValue(b, out var right)) continue;
                    var complete = left.State == AtlasMapNodeState.CompletedBase && right.State == AtlasMapNodeState.CompletedBase;
                    draw.AddLine(Project(left.World), Project(right.World), complete ? 0xbab4a567 : 0x886c5d4b, Math.Max(1, scale));
                    if (--budget == 0) break;
                }
            }

            this.pixels.Clear();
            foreach (var dot in map.Nodes.Values)
            {
                var p = Project(dot.World);
                if (!this.pixels.Add(((int)(p.X / 3), (int)(p.Y / 3)))) continue;
                var color = dot.State switch
                {
                    AtlasMapNodeState.CompletedBase => 0xffccbb7bu,
                    AtlasMapNodeState.AccessibleNow => 0xfff9f0dbu,
                    _ => 0xff847464u,
                };
                var radius = new Vector2(Math.Clamp((map.Nodes.Count > 600 ? 1.3f : 2.1f) * scale, 1, 4));
                draw.AddRectFilled(p - radius, p + radius, color);
                if (this.pixels.Count >= 5000) break;
            }

            var focus = Project(map.Center);
            var half = map.HalfView * factor;
            var low = Vector2.Max(lo + new Vector2(2), focus - half);
            var high = Vector2.Min(hi - new Vector2(2), focus + half);
            draw.AddRectFilled(low, high, 0x1e65ceff);
            draw.AddRect(low, high, Ink, 1, ImDrawFlags.None, 4 * scale);
            draw.AddRect(low, high, Gold, 1, ImDrawFlags.None, 2 * scale);
            draw.AddCircleFilled(focus, 2 * scale, Gold);
            var marker = Project(map.Player ?? map.Start);
            var delta = marker - focus;
            if (Math.Abs(delta.X) > half.X || Math.Abs(delta.Y) > half.Y)
            {
                // The arrow points home, not in the direction the mouse should drag.
                var dir = Vector2.Normalize(delta);
                var side = new Vector2(-dir.Y, dir.X);
                var tip = focus + dir * Math.Min(delta.Length() * .5f, 14 * scale);
                draw.AddTriangleFilled(tip, tip - (dir * 7 + side * 4) * scale,
                    tip - (dir * 7 - side * 4) * scale, map.Player.HasValue ? Cyan : Grey);
            }

            Marker(draw, marker, scale, map.Player.HasValue);
        }
        finally
        {
            draw.PopClipRect();
        }

        var yLine = end.Y - 32 * scale;
        draw.AddLine(new(lo.X, yLine), new(hi.X, yLine), 0x8879694a);
        var leftLabel = pos + new Vector2(19, 200) * scale;
        var rightLabel = leftLabel + new Vector2(width * .5f, 0);
        Marker(draw, leftLabel, scale * .8f, map.Player.HasValue);
        draw.AddRect(rightLabel - new Vector2(7, 5) * scale, rightLabel + new Vector2(7, 5) * scale, Gold, 1, ImDrawFlags.None, 2 * scale);
        var fontSize = Math.Min(16 * scale, ImGui.GetFontSize() * 114 * scale /
            Math.Max(1, Math.Max(ImGui.CalcTextSize(origin).X, ImGui.CalcTextSize(view).X)));
        var textOffset = new Vector2(15 * scale, -fontSize / 2);
        draw.AddText(ImGui.GetFont(), fontSize, leftLabel + textOffset, 0xfff9f0db, origin);
        draw.AddText(ImGui.GetFont(), fontSize, rightLabel + textOffset, 0xfff9f0db, view);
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
