// <copyright file="HideoutTrackerCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace HideoutTracker;

using System.Numerics;
using GameHelper;
using GameHelper.Plugin;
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
    private readonly Dictionary<Grid, AtlasMapNode> visible = new();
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
        this.rewards.Reset();
        this.visible.Clear();
        this.first = null;
        this.groups = [];
    }

    public override void DrawSettings()
    {
        ImGui.TextWrapped(this.PluginText.T("help", "Open Hideouts on the Atlas to list current rewards. Select a player for a route."));
        TrackerUI.RouteAppearance.Edit(this.PluginText, ref this.Settings.RouteColor, ref this.Settings.RouteWidth);
        ImGui.SliderInt(this.PluginText.Label("scale", "UI scale", "Scale"), ref this.Settings.ScalePercent,
            80, 250, "%d%%", ImGuiSliderFlags.AlwaysClamp);
    }

    public override void DrawUI()
    {
        var state = Core.States.InGameStateObject;
        var ui = state.GameUi;
        if (Core.States.GameCurrentState != GameStateTypes.InGameState || ui.Address == 0 ||
            ui.Atlas.Address == 0 || !ui.Atlas.IsVisible)
        {
            if (this.first != null) this.Clear();
            return;
        }

        this.DrawWindows(ui.AtlasMaps);
        if (this.rewards.Selected != null) this.DrawRoute(ui.Atlas);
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
            if (!this.open)
            {
                if (this.first != null) this.Clear();
                return;
            }

            // GH replaces the immutable nodes on refresh, but reuses the containing list.
            var head = maps.FirstOrDefault();
            if (!ReferenceEquals(head, this.first))
            {
                this.first = head;
                this.visible.Clear();
                foreach (var map in maps) this.visible[map.GridPosition] = map;
                this.rewards.Update(maps.Select(m => new MapCell(m.GridPosition, m.MapId,
                    m.State, m.PlayerHideout, m.ConnectedGridPositions)));
                this.dirty = true;
            }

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
        this.dirty |= ImGui.InputTextWithHint("##find", this.PluginText.T("search", "Reward or player"), ref this.filter, 128);
        ImGui.SameLine();
        this.dirty |= ImGui.Checkbox(this.PluginText.Label("favorites", "Favorites only", "stars"), ref this.onlyStars);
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

        if (this.dirty)
        {
            this.groups = this.rewards.Groups(this.filter, this.Settings.Favorites, this.onlyStars).ToArray();
            if (this.rewards.Selected is { } target && !this.groups.Any(g => g.Any(s => s.Grid.Equals(target))))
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
            ImGui.TableSetupColumn(this.PluginText.T("away", "Maps away"), ImGuiTableColumnFlags.WidthFixed, ImGui.GetFontSize() * 5.5f);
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
        ImGui.PushID((int)top.Key);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        this.DrawStar(top.Key);
        ImGui.TableNextColumn();
        var expanded = ImGui.TreeNodeEx(top.Name + "###reward", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.NoTreePushOnOpen);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(group.Length.ToString());
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(this.Distance(top));
        if (expanded)
        {
            foreach (var spot in group)
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(1);
                var grid = spot.Grid;
                if (ImGui.Selectable($"  {spot.Owner}  ({grid.X}, {grid.Y})###spot{grid.X},{grid.Y}",
                    grid.Equals(this.rewards.Selected), ImGuiSelectableFlags.SpanAllColumns))
                    this.rewards.Select(grid);
                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(this.Distance(spot));
            }
        }

        ImGui.PopID();
    }

    private string Distance(RewardSpot spot) => spot.Distance == int.MaxValue ? this.PluginText.T("unknown", "No path")
        : spot.Distance.ToString();

    private void DrawStar(short key)
    {
        var stars = this.Settings.Favorites;
        var size = ImGui.GetTextLineHeight();
        var center = ImGui.GetCursorScreenPos() + new Vector2(size / 2);
        if (ImGui.InvisibleButton("##favorite", new Vector2(size)))
        {
            if (!stars.Add(key)) stars.Remove(key);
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

    private void DrawRoute(UiElementBase atlas)
    {
        var draw = ImGui.GetBackgroundDrawList();
        var route = new TrackerUI.RouteAppearance(this.Settings.RouteColor, this.Settings.RouteWidth);
        var display = ImGui.GetIO().DisplaySize;
        var radius = Math.Clamp(display.Y / 60, 16, 36);
        Vector2? last = null;
        foreach (var grid in this.rewards.Route())
        {
            if (!this.visible.TryGetValue(grid, out var map) || map.Index < 0 || map.Index >= atlas.TotalChildrens) break;
            var widget = atlas[map.Index];
            if (widget == null || widget.Address != map.Address) break;
            var center = widget.Position + widget.Size * .5f;
            if (last is { } from)
            {
                route.Line(draw, from, center);
            }
            else
            {
                route.Ring(draw, center, radius);
            }

            last = center;
        }

        if (last is not { } start) return;
        if (start.X > 0 && start.Y > 0 && start.X < display.X && start.Y < display.Y)
        {
            route.Ring(draw, start, radius * .68f);
            return;
        }

        // A single edge arrow points to an off-screen start without drawing across the map.
        var half = display / 2;
        var direction = Vector2.Normalize(start - half);
        var edge = half - new Vector2(22);
        var tip = half + direction * MathF.Min(edge.X / MathF.Max(.001f, MathF.Abs(direction.X)),
            edge.Y / MathF.Max(.001f, MathF.Abs(direction.Y)));
        route.Arrow(draw, tip, direction);
    }
}
