// <copyright file="AtlasMinimapCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Numerics;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.Utils;
using ImGuiNET;
using Newtonsoft.Json;

public sealed class AtlasMinimapSettings : IPSettings
{
    public int ScalePercent = 100;
    public int Horizontal = 0;
    public int Vertical = 100;
    public int Opacity = 90;
    public bool ShowRim = true;
    public bool Biomes = true;
}

public sealed class AtlasMinimapCore : PCore<AtlasMinimapSettings>
{
    private readonly Overview map = new();
    private readonly TerrainCache cache = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameHelper2", "AtlasMinimap"));
    private bool confirmClear;
    private readonly List<AtlasMapNode> anchors = new();
    private readonly List<(AtlasMapNode Node, float Distance)> nearest = new();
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
        this.cache.Save(this.map);
        Directory.CreateDirectory(Path.GetDirectoryName(this.SettingsFile)!);
        File.WriteAllText(this.SettingsFile, JsonConvert.SerializeObject(this.Settings));
    }

    public override void OnDisable()
    {
        this.ClosePanel();
        this.cache.Switch(this.map, string.Empty);
        this.map.Reset();
    }

    private void ClosePanel()
    {
        this.cache.Save(this.map);
        this.confirmClear = false;
        this.head = null;
        this.anchors.Clear();
        this.nearest.Clear();
        this.byIndex.Clear();
        this.map.CloseView();
        this.lastGood = 0;
    }

    public override void DrawSettings()
    {
        ImGui.TextWrapped(this.PluginText.T("help", "Terrain colors approximate loaded regions. Slate marks fog. Gold follows the view. Cyan marks your map, or grey marks the initial view. Tiny frames use corner brackets."));
        ImGui.SliderInt(this.PluginText.Label("scale", "Size", "Scale"), ref this.Settings.ScalePercent, 65, 200, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderInt(this.PluginText.Label("x", "Horizontal position", "X"), ref this.Settings.Horizontal, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderInt(this.PluginText.Label("y", "Vertical position", "Y"), ref this.Settings.Vertical, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderInt(this.PluginText.Label("opacity", "Background opacity", "Alpha"), ref this.Settings.Opacity, 30, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.Checkbox(this.PluginText.Label("rim", "Show fog fringe", "Rim"), ref this.Settings.ShowRim);
        ImGui.Checkbox(this.PluginText.Label("biomes", "Terrain colors", "Biomes"), ref this.Settings.Biomes);
        ImGui.Separator();
        ImGui.TextWrapped(this.PluginText.T("cache.info", "Terrain is saved locally for each character. New regions are added as the Atlas loads them."));
        if (this.cache.Character.Length == 0)
        {
            ImGui.TextWrapped(this.PluginText.T("cache.wait", "Open the Atlas with a character to load its terrain."));
            return;
        }

        ImGui.TextUnformatted(this.PluginText.F("cache.count", "Saved terrain cells: {0:N0}", this.cache.SavedCount));
        if (this.cache.Failed) ImGui.TextWrapped(this.PluginText.T("cache.error", "Cache unavailable. Check local storage or clear damaged data."));
        if (!this.confirmClear)
        {
            this.confirmClear = ImGui.Button(this.PluginText.Label("cache.clear", "Clear terrain for this character", "ClearAtlas"));
            return;
        }

        ImGui.TextWrapped(this.PluginText.T("cache.warn", "Only currently loaded terrain will be available after clearing."));
        if (ImGui.Button(this.PluginText.Label("cache.confirm", "Confirm clear", "ConfirmClearAtlas")))
        {
            this.confirmClear = false;
            if (this.cache.ClearCurrent(this.map)) this.ClosePanel();
        }

        ImGui.SameLine();
        if (ImGui.Button(this.PluginText.Label("cache.cancel", "Cancel", "CancelClearAtlas")))
            this.confirmClear = false;
    }

    public override void DrawUI()
    {
        var now = Environment.TickCount64;
        var ui = Core.States.InGameStateObject.GameUi;
        var state = Core.States.GameCurrentState;
        var inGame = state == GameStateTypes.InGameState;
        if (!inGame || ui.Address == 0 || ui.Atlas.Address == 0 || !ui.Atlas.IsVisible)
        {
            if (this.head != null && (!inGame || now - this.lastPanel > 300)) this.ClosePanel();
            if (state is GameStateTypes.LoginState or GameStateTypes.SelectCharacterState or GameStateTypes.PreGameState)
            {
                this.cache.Switch(this.map, string.Empty);
                this.confirmClear = false;
            }
            return;
        }

        // Wait for the same character identity used by RecruitTracker. Never
        // write a loading screen or another character into the last profile.
        var player = Core.States.InGameStateObject.CurrentAreaInstance.Player;
        if (!player.TryGetComponent<Player>(out var info) || string.IsNullOrWhiteSpace(info.Name)) return;
        if (this.cache.Character != info.Name)
        {
            this.ClosePanel();
            this.cache.Switch(this.map, info.Name);
        }

        this.lastPanel = now;
        var display = ImGui.GetIO().DisplaySize;
        if (display.X < 320 || display.Y < 240) return;
        var maps = ui.AtlasMaps;
        if (maps.Count > 0)
        {
            if (this.Update(ui.Atlas, maps, display)) this.lastGood = now;
            foreach (var marker in ui.AtlasMarkers)
            {
                if (!this.byIndex.TryGetValue(marker.MapNodeIndex, out var key)) continue;
                this.map.Locate(key);
                break;
            }
        }

        if (this.map.Terrain.Count == 0) return;
        this.cache.Checkpoint(this.map, now);
        if (now - this.lastGood > 500) this.map.Lost();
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

    private bool Update(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, Vector2 display)
    {
        var refresh = !ReferenceEquals(maps[0], this.head) || this.count != maps.Count;
        if (refresh)
        {
            this.byIndex.Clear();
            foreach (var node in maps)
            {
                var key = Key(node);
                this.map.Add(key, node.BiomeId, node.IsMistNode);
                this.byIndex[node.Index] = key;
            }

            this.head = maps[0];
            this.count = maps.Count;
            // Reuse nearby live widgets while panning. Samples are for the
            // moving frame only. Hidden cells still contribute to geography.
            this.anchors.Clear();
            this.nearest.Clear();
            foreach (var node in maps)
            {
                var child = atlas[node.Index];
                if (child?.Address != node.Address || Center(child) is not { } point) continue;
                if (point.X < -display.X || point.X > 2 * display.X ||
                    point.Y < -display.Y || point.Y > 2 * display.Y) continue;
                this.nearest.Add((node, Vector2.DistanceSquared(point, display * .5f)));
            }

            this.nearest.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
            var step = Math.Max(1, Math.Min(160, this.nearest.Count) / 20);
            for (var i = 0; i < this.nearest.Count && this.anchors.Count < 20; i += step)
                this.anchors.Add(this.nearest[i].Node);
        }

        Span<Sample> samples = stackalloc Sample[20];
        var n = 0;
        foreach (var node in this.anchors)
        {
            if (Center(atlas.FindChildByAddress(node.Index, node.Address)) is not { } point) continue;
            var grid = Key(node).Point;
            var duplicate = false;
            for (var i = 0; i < n; i++)
                if (samples[i].Grid == grid || samples[i].Screen == point) { duplicate = true; break; }
            if (!duplicate) samples[n++] = new Sample(grid, point);
        }

        return this.map.Start.HasValue
            ? this.map.Follow(samples[..n], display)
            : this.map.Calibrate(samples[..n], display);
    }
}
