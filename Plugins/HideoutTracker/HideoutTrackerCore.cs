// <copyright file="HideoutTrackerCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using System.Numerics;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteObjects.Components;
using TrackerUI;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.Utils;
using ImGuiNET;
using Newtonsoft.Json;
using Grid = GameOffsets.Natives.StdTuple2D<int>;

public sealed class HideoutSettings : IPSettings
{
    public HashSet<short> Favorites = new();
    public Vector4 RouteColor = new(1f, .12f, .75f, 1f);
    public int RouteWidth = 6;
    public int ScalePercent = 140;
}

public sealed class HideoutTrackerCore : PCore<HideoutSettings>
{
    private readonly RewardIndex rewards = new();
    private readonly Dictionary<int, AtlasMapNode> nodes = new();
    private readonly GuideHold guideHold = new();
    private const string Source = "HideoutTracker";
    private readonly AtlasNavigation navigation = new();
    private string character = string.Empty;
    private long lastPanelFrame;
    private string SettingsFile => Path.Join(this.DllDirectory, "config", "settings.txt");
    private bool open;
    private bool onlyStars;
    private string filter = string.Empty;
    private AtlasMapNode? first;
    private bool dirty = true;
    private RewardSpot[][] groups = [];

    public override void OnEnable(bool isGameOpened)
    {
        if (File.Exists(this.SettingsFile))
            this.Settings = JsonConvert.DeserializeObject<HideoutSettings>(File.ReadAllText(this.SettingsFile)) ?? new();
        this.Settings.Favorites ??= new();
    }

    public override void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this.SettingsFile)!);
        File.WriteAllText(this.SettingsFile, JsonConvert.SerializeObject(this.Settings));
    }

    public override void OnDisable()
    {
        this.open = false;
        this.Clear();
    }

    private void Clear()
    {
        this.rewards.Select(null);
        this.rewards.Flush();
        this.dirty = true;
        this.guideHold.Clear();
        AtlasNavigation.Clear(Source);
        this.navigation.Reset();
        this.nodes.Clear();
        this.first = null;
        this.groups = [];
    }

    public override void DrawSettings()
    {
        ImGui.TextWrapped(this.PluginText.T("help", "Select a linked hideout for a direct line from your current map. If the marker is off screen, the line starts at screen center."));
        TrackerUI.RouteAppearance.Edit(this.PluginText, ref this.Settings.RouteColor, ref this.Settings.RouteWidth);
        ImGui.SliderInt(this.PluginText.Label("scale", "UI scale", "Scale"), ref this.Settings.ScalePercent,
            80, 250, "%d%%", ImGuiSliderFlags.AlwaysClamp);
    }

    public override void DrawUI()
    {
        var state = Core.States.InGameStateObject;
        var ui = state.GameUi;
        var now = Environment.TickCount64;
        var inGame = Core.States.GameCurrentState == GameStateTypes.InGameState;
        if (!inGame || ui.Address == 0 || ui.Atlas.Address == 0 || !ui.Atlas.IsVisible)
        {
            // A transient panel rebuild should not count as closing the Atlas. Never draw over gameplay.
            if ((!inGame || now - this.lastPanelFrame > 300) && (this.first != null || this.rewards.Selected.HasValue))
                this.Clear();
            return;
        }

        if (!state.CurrentAreaInstance.Player.TryGetComponent<Player>(out var info) ||
            string.IsNullOrWhiteSpace(info.Name)) return;
        if (this.character != info.Name)
        {
            this.Clear();
            this.character = info.Name;
            this.rewards.Open(this.character);
        }

        if (this.rewards.Selected.HasValue && AtlasNavigation.Superseded(this.character, Source))
            this.rewards.Select(null);
        this.lastPanelFrame = now;
        this.DrawWindows(ui.AtlasMaps);
        if (this.rewards.Selected is { } grid) this.DrawRoute(ui.Atlas, ui.AtlasMaps, ui.AtlasMarkers, grid);
        else
        {
            AtlasNavigation.Clear(Source);
            this.guideHold.Clear();
        }
    }

    private void DrawWindows(IReadOnlyList<AtlasMapNode> maps)
    {
        // Scope the scale to this plugin, including its title and toggle. PopFont rebinds the shared font.
        var font = ImGui.GetFont();
        var original = font.Scale;
        var scale = Math.Clamp(this.Settings.ScalePercent, 80, 250) / 100f;
        font.Scale = original * scale;
        ImGui.PushFont(font);
        try
        {
            this.DrawToggle();
            // GH replaces the immutable nodes on refresh, but reuses the containing list.
            var head = maps.FirstOrDefault();
            if (!ReferenceEquals(head, this.first) || maps.Count != this.nodes.Count)
            {
                this.first = head;
                this.nodes.Clear();
                foreach (var map in maps) this.nodes[map.Index] = map;
                this.rewards.Update(maps.Select(m => new MapCell(m.GridPosition, m.MapId,
                    m.State, m.PlayerHideout, m.ConnectedGridPositions, m.Index, m.IsMistNode)));
                this.dirty = true;
            }

            // Observe the Atlas even when the list is collapsed.
            if (!this.open) return;
            this.DrawList(scale);
            if (!this.open) this.Clear();
        }
        finally
        {
            font.Scale = original;
            ImGui.PopFont();
        }
    }

    private void DrawToggle()
    {
        // Leave the center of the top edge for RecruitTracker.
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X * 0.5f + 110, 8), ImGuiCond.FirstUseEver);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin("##HideoutTrackerToggle", flags) &&
            ImGui.Button(this.PluginText.Label("button", "Hideouts", "toggle")))
        {
            this.open = !this.open;
            this.rewards.Select(null);
            if (!this.open) this.rewards.Flush();
        }

        ImGui.End();
    }

    private void DrawList(float scale)
    {
        var screen = ImGui.GetIO().DisplaySize;
        var limit = Vector2.Max(new Vector2(240, 140), screen - new Vector2(32, 100));
        var minimum = Vector2.Min(limit, new Vector2(400, 230) * scale);
        ImGui.SetNextWindowSize(Vector2.Min(limit, new Vector2(485, 360) * scale), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X - 28, 110), ImGuiCond.FirstUseEver, new Vector2(1, 0));
        ImGui.SetNextWindowSizeConstraints(minimum, limit);
        if (!ImGui.Begin(this.PluginText.Title("title", "Hideout rewards", "HideoutTrackerList"), ref this.open,
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing) || !this.open)
        {
            ImGui.End();
            return;
        }

        var position = ImGui.GetWindowPos();
        var clamped = Vector2.Clamp(position, Vector2.Zero, Vector2.Max(Vector2.Zero, screen - ImGui.GetWindowSize()));
        if (position != clamped) ImGui.SetWindowPos(clamped);
        ImGui.SetNextItemWidth(Math.Max(100, ImGui.GetContentRegionAvail().X * 0.58f));
        var filtersChanged = ImGui.InputTextWithHint("##find", this.PluginText.T("search", "Reward or player"), ref this.filter, 128);
        ImGui.SameLine();
        filtersChanged |= ImGui.Checkbox(this.PluginText.Label("favorites", "Favorites only", "stars"), ref this.onlyStars);
        ImGui.TextDisabled(this.PluginText.F("current", "{0} hideouts", this.rewards.Count));
        ImGui.SameLine();
        if (ImGui.SmallButton("-##smaller")) this.ScaleBy(-10);
        ImGui.SameLine();
        ImGui.TextUnformatted($"{Math.Clamp(this.Settings.ScalePercent, 80, 250)}%");
        ImGui.SameLine();
        if (ImGui.SmallButton("+##larger")) this.ScaleBy(10);
        if (this.rewards.Selected != null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(this.PluginText.Label("clear", "Clear route", "clear"))) this.rewards.Select(null);
        }

        if (this.dirty || filtersChanged)
        {
            this.groups = this.rewards.Groups(this.filter, this.Settings.Favorites, this.onlyStars).ToArray();
            if (filtersChanged && this.rewards.Selected is { } target && !this.groups.Any(g => g.Any(s => s.Grid.Equals(target))))
                this.rewards.Select(null);
            this.dirty = false;
        }

        if (this.groups.Length == 0)
            ImGui.TextWrapped(this.rewards.Count == 0
                ? this.PluginText.T("empty", "No hideout rewards in the current Atlas data.")
                : this.PluginText.T("none", "No matches. Check the search and favorites filter."));
        else if (ImGui.BeginTable("##rewards", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("##star", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
            ImGui.TableSetupColumn(this.PluginText.T("reward", "Reward / player"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn(this.PluginText.T("count", "Count"), ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn(this.PluginText.T("away", "Steps"), ImGuiTableColumnFlags.WidthFixed, ImGui.GetFontSize() * 5.5f);
            ImGui.TableHeadersRow();
            foreach (var group in this.groups) this.DrawGroup(group);
            ImGui.EndTable();
        }

        ImGui.End();
    }

    private void ScaleBy(int delta)
    {
        this.Settings.ScalePercent = Math.Clamp(this.Settings.ScalePercent + delta, 80, 250);
        this.SaveSettings();
    }

    private void DrawGroup(RewardSpot[] group)
    {
        var top = group[0];
        var reward = top.Name.Length > 0 ? top.Name : this.PluginText.T("pending", "Pending");
        ImGui.PushID($"{top.Key}:{top.Name}");
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        if (top.Key is short key) this.DrawStar(key);
        ImGui.TableNextColumn();
        var expanded = ImGui.TreeNodeEx(reward + "###reward", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.NoTreePushOnOpen);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(group.Length.ToString());
        ImGui.TableNextColumn();
        this.DistanceCell(top);
        if (expanded)
        {
            foreach (var spot in group)
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(1);
                var grid = spot.Grid;
                ImGui.BeginDisabled(!spot.CanGuide);
                var owner = spot.Owner.Length > 0 ? spot.Owner : "?";
                if (ImGui.Selectable($"  {owner}  ({grid.X}, {grid.Y})###spot{grid.X},{grid.Y}",
                    grid.Equals(this.rewards.Selected), ImGuiSelectableFlags.SpanAllColumns))
                    this.rewards.Select(grid);
                ImGui.EndDisabled();
                ImGui.TableSetColumnIndex(3);
                this.DistanceCell(spot);
            }
        }

        ImGui.PopID();
    }

    private void DistanceCell(RewardSpot spot)
    {
        if (spot.Distance == int.MaxValue)
        {
            ImGui.TextUnformatted(this.PluginText.T("unknown", "No link"));
            return;
        }

        ImGui.TextUnformatted((spot.Estimated || spot.Mist ? "~" : string.Empty) + spot.Distance);
        if (spot.Mist && ImGui.IsItemHovered())
            ImGui.SetTooltip(this.PluginText.T("fog", "Last known distance. Guidance is paused in fog."));
        else if (spot.Estimated && ImGui.IsItemHovered())
            ImGui.SetTooltip(this.PluginText.T("estimated", "Based on saved routes. Updates when the area loads."));
    }

    private void DrawStar(short key)
    {
        var stars = this.Settings.Favorites;
        var size = ImGui.GetTextLineHeight();
        var center = ImGui.GetCursorScreenPos() + new Vector2(size / 2);
        if (ImGui.InvisibleButton("##favorite", new Vector2(size)))
        {
            if (!stars.Add(key))
            {
                stars.Remove(key);
                if (this.onlyStars && this.rewards.Target?.Key == key) this.rewards.Select(null);
            }
            this.dirty = true;
            this.SaveSettings();
        }

        var color = ImGuiHelper.Color(stars.Contains(key) || ImGui.IsItemHovered()
            ? new Vector4(1f, .8f, .24f, 1f) : new Vector4(.48f, .5f, .55f, 1f));
        var draw = ImGui.GetWindowDrawList();
        Vector2 Point(int i) => center + new Vector2(MathF.Sin(i * MathF.PI / 5), -MathF.Cos(i * MathF.PI / 5))
            * size * (i % 2 == 0 ? .49f : .22f);
        for (var i = 0; i < 10; i++) draw.AddTriangleFilled(center, Point(i), Point(i + 1), color);
    }

    private static Vector2? Center(UiElementBase atlas, int index, nint address)
    {
        var widget = atlas.FindChildByAddress(index, address);
        if (widget == null) return null;
        var size = widget.Size;
        if (!(size.X > 0 && size.Y > 0)) return null;
        var point = widget.Position + size * .5f;
        return float.IsFinite(point.X) && float.IsFinite(point.Y) ? point : null;
    }

    private void DrawRoute(UiElementBase atlas, IReadOnlyList<AtlasMapNode> maps, IReadOnlyList<PlayerMarker> markers, Grid grid)
    {
        var target = this.rewards.Target;
        if (target is not { CanGuide: true })
        {
            AtlasNavigation.Clear(Source);
            this.guideHold.Clear();
            return;
        }

        // A confirmed selection can outlive the currently loaded part of the graph.
        var point = new Vector2(grid.X, grid.Y);
        AtlasNavigation.Pin(this.character, Source, point, ImGuiHelper.Color(this.Settings.RouteColor));
        Vector2? widget = null;
        if (target != null && this.nodes.TryGetValue(target.Index, out var node) && !node.IsMistNode &&
            node.GridPosition.Equals(grid)) widget = Center(atlas, node.Index, node.Address);
        var display = ImGui.GetIO().DisplaySize;
        var projected = this.navigation.Guide(this.character, atlas, maps, markers, display, point, widget);
        var end = this.guideHold.Resolve(grid, projected?.To, Environment.TickCount64);
        if (end == null || DirectGuide.Create(display, projected?.From, end.Value) is not { } guide) return;
        var draw = ImGui.GetBackgroundDrawList();
        var route = new RouteAppearance(this.Settings.RouteColor, this.Settings.RouteWidth);
        route.GuideLine(draw, guide.Start, guide.End, display);
        if (guide.End.X >= 0 && guide.End.Y >= 0 && guide.End.X <= display.X && guide.End.Y <= display.Y)
            route.Ring(draw, guide.End, Math.Clamp(display.Y / 60, 16, 36));
    }
}
