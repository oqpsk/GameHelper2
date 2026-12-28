// <copyright file="Program.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

using System.Numerics;
using AtlasMinimap;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using ImGuiNET;
using MapPanel = AtlasMinimap.Panel;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("Passed " + message);
}

var display = new Vector2(1920, 1080);
var map = new Overview();
map.Reset(display);
map.Add(new(2, 1), new(-1000, -600), AtlasMapNodeState.CompletedBase);
map.Add(new(1, 1), new(3800, 2400), AtlasMapNodeState.AccessibleNow);
map.Connect(new(1, 1), new(2, 1));
map.Connect(new(2, 1), new(1, 1));
Check(map.Links.Count == 1 && map.Start == display / 2 && map.Player == null, "initial anchor and symmetric links");
map.Locate(new(2, 1));
map.Locate(new(0, 0));
var before = (map.Min, map.Max, map.Player);
var shift = new Vector2(-420, 300);
Sample[] samples = [new(Vector2.Zero, shift), new(new(300, 200), new Vector2(600, 400) + shift),
    new(new(-300, 600), new Vector2(-600, 1200) + shift), new(new(5000, 1000), new(211, 995))];
Check(map.Follow(samples, display) && map.Center == (display / 2 - shift) / 2 &&
    map.HalfView == display / 4 && (map.Min, map.Max, map.Player) == before &&
    map.Player == new Vector2(-1000, -600), "zoom and pan hold the player and reject a stale widget");
map.Add(new(3, 4), new Vector2(200, 300) + shift, AtlasMapNodeState.None);
Check(map.Nodes[new(3, 4)].World == new Vector2(100, 150), "new nodes join the original frame");
var focus = map.Center;
Check(!map.Follow(samples[..1], display) && !map.Follow([samples[0], samples[0]], display)
    && !map.Follow([samples[0], new(new(100, 0), new(float.NaN, 0))], display)
    && map.Center == focus, "dropouts and invalid geometry never move the viewport");

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var context = ImGui.CreateContext();
try
{
    var io = ImGui.GetIO();
    io.DisplaySize = display;
    io.Fonts.AddFontDefault();
    io.Fonts.Build();
    var panel = new MapPanel();
    foreach (var scale in new[] { 65, 100, 200 })
    {
        ImGui.NewFrame();
        panel.Draw(ImGui.GetBackgroundDrawList(), map, new() { ScalePercent = scale }, display, "Your map", "Viewport");
        ImGui.Render();
        var count = ImGui.GetDrawData().TotalVtxCount;
        Check(count > 100 && count < 65000, $"ImGui minimap at {scale}% with {count} vertices");
        if (scale == 65)
        {
            for (var i = 0; i < 8000; i++)
            {
                map.Add(new(i, 9), new Vector2((i % 100) * 75, i / 100 * 60), AtlasMapNodeState.None);
                if (i > 0) map.Connect(new(i, 9), new(i - 1, 9));
            }
        }
        if (scale == 100) map.Reset(display);
    }
}
finally
{
    ImGui.DestroyContext(context);
}

Check(map.Nodes.Count == 0 && map.Links.Count == 0 && map.Player == null, "no map retained across sessions");
