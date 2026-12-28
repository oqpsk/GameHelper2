// <copyright file="AtlasMinimapCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Numerics;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.Utils;
using ImGuiNET;
using Newtonsoft.Json;

public sealed class AtlasMinimapSettings : IPSettings
{
    public int ScalePercent = 100;
    public int Horizontal = 4;
    public int Vertical = 16;
    public int Opacity = 90;
    public bool Links = true;
}

public sealed class AtlasMinimapCore : PCore<AtlasMinimapSettings>
{
    private readonly Overview map = new();
    private readonly List<AtlasMapNode> active = new();
    private readonly Dictionary<int, GridKey> byIndex = new();
    private readonly Panel panel = new();
    private AtlasMapNode? head;
    private int count;
    private long lastPanel;
    private long lastGood;
    private string SettingsFile => Path.Join(this.DllDirectory, "config", "settings.txt");

    public override void OnEnable(bool isGameOpened)
    {
        if (File.Exists(this.SettingsFile))
            this.Settings = JsonConvert.DeserializeObject<AtlasMinimapSettings>(File.ReadAllText(this.SettingsFile)) ?? new();
    }

    public override void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this.SettingsFile)!);
        File.WriteAllText(this.SettingsFile, JsonConvert.SerializeObject(this.Settings));
    }

    public override void OnDisable() => this.Clear();

    private void Clear()
    {
        this.head = null;
        this.active.Clear();
        this.byIndex.Clear();
        this.map.Reset(Vector2.Zero);
        this.lastGood = 0;
    }

    public override void DrawSettings()
    {
        ImGui.TextWrapped(this.PluginText.T("help", "Open the Atlas to see loaded maps. The gold frame follows your view. The cyan ring marks your map, or a grey diamond marks the starting view if no player marker is available."));
        ImGui.SliderInt(this.PluginText.Label("scale", "Size", "Scale"), ref this.Settings.ScalePercent, 65, 200, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderInt(this.PluginText.Label("x", "Horizontal position", "X"), ref this.Settings.Horizontal, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderInt(this.PluginText.Label("y", "Vertical position", "Y"), ref this.Settings.Vertical, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderInt(this.PluginText.Label("opacity", "Background opacity", "Alpha"), ref this.Settings.Opacity, 30, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.Checkbox(this.PluginText.Label("links", "Show connections", "Links"), ref this.Settings.Links);
    }

    public override void DrawUI()
    {
        var now = Environment.TickCount64;
        var ui = Core.States.InGameStateObject.GameUi;
        var inGame = Core.States.GameCurrentState == GameStateTypes.InGameState;
        if (!inGame || ui.Address == 0 || ui.Atlas.Address == 0 || !ui.Atlas.IsVisible)
        {
            if (this.head != null && (!inGame || now - this.lastPanel > 300)) this.Clear();
            return;
        }

        this.lastPanel = now;
        var display = ImGui.GetIO().DisplaySize;
        if (display.X < 320 || display.Y < 240) return;
        var maps = ui.AtlasMaps;
        if (maps.Count > 0 && this.Update(ui.Atlas, maps, display, now))
        {
            this.lastGood = now;
            foreach (var marker in ui.AtlasMarkers)
            {
                if (!this.byIndex.TryGetValue(marker.MapNodeIndex, out var key)) continue;
                this.map.Locate(key);
                break;
            }
        }

        if (this.map.Nodes.Count < 2 || now - this.lastGood > 450) return;
        this.panel.Draw(ImGui.GetBackgroundDrawList(), this.map, this.Settings, display,
            this.map.Player.HasValue ? this.PluginText.T("player", "Your map") : this.PluginText.T("start", "Initial view"),
            this.PluginText.T("view", "Viewport"));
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

    private bool Update(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, Vector2 display, long now)
    {
        // GameHelper refreshes the elements in place. Rebuild indices only on a new snapshot.
        var refresh = !ReferenceEquals(maps[0], this.head) || this.count != maps.Count;
        if (refresh)
        {
            this.active.Clear();
            this.byIndex.Clear();
            foreach (var node in maps)
            {
                if (node.IsMistNode) continue;
                this.active.Add(node);
                this.byIndex[node.Index] = Key(node);
            }
        }

        if (this.active.Count < 2) return false;
        if (this.map.Nodes.Count > 1)
        {
            // Bound the work on ordinary frames even for an atlas with thousands of maps.
            Span<Sample> samples = stackalloc Sample[12];
            var n = 0;
            var attempts = 0;
            var stride = Math.Max(1, this.active.Count / samples.Length);
            for (var slot = 0; slot < stride && n < samples.Length && attempts < 32; slot++)
            {
                for (var i = slot; i < this.active.Count && n < samples.Length && attempts < 32; i += stride)
                {
                    var node = this.active[i];
                    if (!this.map.Nodes.TryGetValue(Key(node), out var dot)) continue;
                    attempts++;
                    if (Center(atlas.FindChildByAddress(node.Index, node.Address)) is { } center)
                        samples[n++] = new Sample(dot.World, center);
                }
            }

            if (!this.map.Follow(samples[..n], display))
            {
                // Don't stitch unrelated coordinate spaces when the entire region changes.
                if (now - this.lastGood < 450) return false;
                this.map.Reset(display);
                refresh = true;
            }
        }
        else
        {
            this.map.Reset(display);
            refresh = true;
        }

        if (!refresh) return true;
        this.head = maps[0];
        this.count = maps.Count;
        foreach (var node in this.active)
        {
            var key = Key(node);
            if (this.map.Nodes.TryGetValue(key, out var known))
            {
                if (known.State != node.State) this.map.Nodes[key] = known with { State = node.State };
            }
            else
            {
                var child = atlas[node.Index];
                if (child?.Address != node.Address || Center(child) is not { } center) continue;
                this.map.Add(key, center, node.State);
            }

            foreach (var neighbor in node.ConnectedGridPositions)
                this.map.Connect(key, new GridKey(neighbor.X, neighbor.Y));
        }

        return this.map.Nodes.Count > 1;
    }
}
