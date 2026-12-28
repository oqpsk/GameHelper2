// <copyright file="RecruitTrackerCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker
{
    using System.Globalization;
    using System.Numerics;
    using System.Runtime.InteropServices;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameHelper.RemoteObjects.UiElement;
    using GameHelper.Utils;
    using ImGuiNET;
    using Newtonsoft.Json;

    /// <summary>
    ///     Lists the atlas Recruitment Outposts by soldier type, labels them on the atlas and draws a
    ///     route to the selected one. Display only: it never clicks, types or sends anything to the game.
    ///     The window is in RecruitTrackerCore.Window.cs.
    /// </summary>
    public sealed partial class RecruitTrackerCore : PCore<RecruitTrackerSettings>
    {
        private static readonly TimeSpan ErrorPause = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan TableRetry = TimeSpan.FromSeconds(10);
        private readonly OutpostTracker tracker = new();
        private Task<(RecruitTable? Table, string Error)>? tableTask;
        private RecruitTable? table;
        private (uint Pid, nint FileRoot) tableSource;
        private string tableError = string.Empty;
        private int detectedFaction;
        private string character = string.Empty;
        private string lastError = string.Empty;
        private DateTime pausedUntil = DateTime.MinValue;
        private DateTime nextRefresh = DateTime.MinValue;
        private DateTime nextTableTry = DateTime.MinValue;

        private string SettingPathname => Path.Join(this.DllDirectory, "config", "settings.txt");

        /// <inheritdoc />
        public override void OnEnable(bool isGameOpened)
        {
            if (File.Exists(this.SettingPathname))
            {
                var content = File.ReadAllText(this.SettingPathname);
                this.Settings = JsonConvert.DeserializeObject<RecruitTrackerSettings>(content) ?? new RecruitTrackerSettings();
            }
        }

        /// <inheritdoc />
        public override void OnDisable()
        {
            this.tracker.Clear();
            this.character = string.Empty;
            this.table = null;
            this.tableTask = null;
            this.tableSource = default;
            this.selected = null;
        }

        /// <inheritdoc />
        public override void SaveSettings()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this.SettingPathname)!);
            File.WriteAllText(this.SettingPathname, JsonConvert.SerializeObject(this.Settings, Formatting.Indented));
        }

        /// <inheritdoc />
        public override void DrawSettings()
        {
            ImGui.TextWrapped(this.T("plugin.description", string.Empty));
            ImGui.Checkbox(this.PluginText.Label("settings.show_window", "Show the window while the atlas is open", "ShowWindow"), ref this.Settings.ShowWindow);
            ImGui.Checkbox(this.PluginText.Label("settings.show_button", "Show a button that opens and closes the window", "ShowButton"), ref this.Settings.ShowButton);
            ImGui.Checkbox(this.PluginText.Label("settings.show_labels", "Show soldier names on the atlas", "ShowLabels"), ref this.Settings.ShowLabels);
            ImGui.Indent();
            ImGui.BeginDisabled(!this.Settings.ShowLabels);
            ImGui.Checkbox(this.PluginText.Label("settings.label_starred", "Only for starred soldiers", "LabelStarred"), ref this.Settings.LabelStarredOnly);
            ImGui.SliderInt(this.PluginText.Label("settings.label_offset", "Label height offset", "LabelOffset"), ref this.Settings.LabelOffsetY, -80, 80);
            ImGui.EndDisabled();
            ImGui.Unindent();
            ImGui.Checkbox(this.PluginText.Label("settings.hide_completed", "Hide completed outposts", "HideCompleted"), ref this.Settings.HideCompleted);
            this.DrawFactionChoice();
            ImGui.Checkbox(this.PluginText.Label("settings.hide_empty", "Hide bugged outposts with 0 units", "HideEmpty"), ref this.Settings.HideEmpty);
            TrackerUI.RouteAppearance.Edit(this.PluginText, ref this.Settings.RouteColor, ref this.Settings.RouteWidth);
            ImGui.ColorEdit4(this.PluginText.Label("settings.star_color", "Star color", "StarColor"), ref this.Settings.StarColor);
            ImGui.ColorEdit4(this.PluginText.Label("settings.veteran_color", "Veteran colour", "VeteranColor"), ref this.Settings.VeteranColor);
            ImGui.ColorEdit4(this.PluginText.Label("settings.elite_color", "Elite colour", "EliteColor"), ref this.Settings.EliteColor);
            ImGui.TextUnformatted($"{this.T("settings.status", "Status")}: {this.StatusText()}");
            if (this.lastError.Length > 0) ImGui.TextWrapped($"Last error: {this.lastError.Replace("%", "%%", StringComparison.Ordinal)}");
        }

        /// <inheritdoc />
        public override void DrawUI()
        {
            var now = DateTime.UtcNow;
            if (now < this.pausedUntil) return;
            try
            {
                var ui = Core.States.InGameStateObject.GameUi;
                var atlas = ui.Atlas;
                if (atlas.Address == IntPtr.Zero || !atlas.IsVisible || ui.RightPanel.IsVisible) return;
                if (!IsGameOrOverlayFocused()) return;

                this.LoadTable(now);
                if (this.table != null && now >= this.nextRefresh)
                {
                    this.nextRefresh = now + RefreshInterval;
                    this.SwitchCharacter();
                    this.detectedFaction = DetectFaction();
                    this.tracker.Update(ui.AtlasMaps, this.table);
                }

                this.DrawAtlas(atlas, ui.AtlasMaps);
            }
            catch (Exception ex)
            {
                // Never let a layout change break the overlay: pause this plugin and log once.
                this.lastError = ex.Message;
                this.pausedUntil = now + ErrorPause;
                Console.WriteLine($"[RecruitTracker] paused for {ErrorPause.TotalSeconds:0} s after an error: {ex}");
                return;
            }

            // Outside the try: an exception halfway would leave ImGui's window stack unbalanced anyway.
            if (this.Settings.ShowButton) this.DrawToggle();
            if (this.Settings.ShowWindow) this.DrawWindow();
        }

        /// <summary>The overlay counts too: clicking one of its windows takes the focus from the game.</summary>
        private static bool IsGameOrOverlayFocused()
        {
            if (Core.Process.Foreground) return true;
            _ = GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
            return pid == (uint)Environment.ProcessId;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        private static Vector2 Center(UiElementBase element) => element.Position + (element.Size * 0.5f);

        // Drawn by hand: the overlay's font has no star character.
        private static void DrawStar(ImDrawListPtr draw, Vector2 center, float radius, uint color)
        {
            Vector2 Point(int i, float r) => center + (new Vector2(MathF.Sin(i * MathF.PI / 5f), -MathF.Cos(i * MathF.PI / 5f)) * r);
            for (var i = 0; i < 10; i += 2)
            {
                draw.AddTriangleFilled(Point(i, radius), Point(i + 1, radius * 0.45f), Point(i + 9, radius * 0.45f), color);
                draw.AddTriangleFilled(center, Point(i + 1, radius * 0.45f), Point(i + 9, radius * 0.45f), color);
            }
        }

        private static bool OnScreen(Vector2 p, Vector2 display) => p.X >= 0 && p.Y >= 0 && p.X <= display.X && p.Y <= display.Y;

        private string T(string key, string fallback) => this.PluginText.T(key, fallback);

        private string StatusText() =>
            this.table != null ? this.tracker.Status :
            this.tableError.Length > 0 ? this.tableError :
            this.T("window.loading", "Open the atlas to load the outposts.");

        /// <summary>Finds the recruit table once per game start, on a background thread.</summary>
        private void LoadTable(DateTime now)
        {
            var source = ((uint)Core.Process.Pid, (nint)Core.CurrentAreaLoadedFiles.Address);
            if (source != this.tableSource)
            {
                this.tableSource = source;
                this.table = null;
                this.tableTask = null;
                this.nextTableTry = DateTime.MinValue;
            }

            if (this.tableTask is { IsCompleted: true } done)
            {
                this.tableTask = null;
                this.nextTableTry = now + TableRetry;
                if (done.IsFaulted) this.tableError = done.Exception!.GetBaseException().Message;
                else (this.table, this.tableError) = done.Result;
            }

            if (this.table != null || this.tableTask != null || now < this.nextTableTry) return;
            this.tableTask = Task.Run(() =>
            {
                var loaded = RecruitTable.TryLoad(source.Item2, out var error);
                return (loaded, error);
            });
        }

        private void SwitchCharacter()
        {
            if (!Core.States.InGameStateObject.CurrentAreaInstance.Player.TryGetComponent<Player>(out var player) ||
                player.Name.Length == 0 || player.Name == this.character)
                return;

            this.tracker.Clear();
            this.selected = null;
            this.character = player.Name;
        }

        /// <summary>Gets the player's faction as a row of <see cref="RecruitTable.Factions" />; 0 when unknown.</summary>
        private int MyFaction()
        {
            if (this.table is not { Factions.Count: > 0 } t) return 0;
            for (var i = 1; i < t.Factions.Count; i++)
            {
                if (t.Factions[i] == this.Settings.FactionOverride) return i;
            }

            return this.detectedFaction < t.Factions.Count ? this.detectedFaction : 0;
        }

        // The castle data starts with the chosen faction's row number. The server data and the castle panel
        // both point to it; after a patch moves either offset they no longer agree, and the faction is unknown.
        private static int DetectFaction()
        {
            var state = Core.States.InGameStateObject;
            return Core.Process.TryRead<nint>(state.CurrentAreaInstance.ServerDataObject.Address + 0x28C8, out var holder) &&
                   Core.Process.TryRead<nint>(holder + 0x1B8, out var castle) && castle != 0 &&
                   Core.Process.TryRead<nint>(state.GameUi.Address + 0x9F8, out var panel) &&
                   Core.Process.TryRead<nint>(panel + 0x360, out var shown) && shown == castle &&
                   Core.Process.TryRead<byte>(castle, out var faction)
                ? faction
                : 0;
        }

        private void DrawFactionChoice()
        {
            if (this.table is not { Factions.Count: > 0 } t) return;
            var automatic = this.T("settings.faction_auto", "Automatic");
            var detected = this.detectedFaction > 0 && this.detectedFaction < t.Factions.Count
                ? t.Factions[this.detectedFaction]
                : this.T("settings.faction_unknown", "not found");
            var current = this.Settings.FactionOverride.Length > 0 ? this.Settings.FactionOverride : $"{automatic} ({detected})";
            if (!ImGui.BeginCombo(this.PluginText.Label("settings.faction", "My faction", "MyFaction"), current)) return;
            if (ImGui.Selectable($"{automatic} ({detected})", this.Settings.FactionOverride.Length == 0)) this.Settings.FactionOverride = string.Empty;
            for (var i = 1; i < t.Factions.Count; i++)
            {
                if (this.table.Rows.Any(r => r.Faction == i) && ImGui.Selectable(t.Factions[i], this.Settings.FactionOverride == t.Factions[i]))
                    this.Settings.FactionOverride = t.Factions[i];
            }

            ImGui.EndCombo();
        }

        private bool Shown(Outpost o) => (!this.Settings.HideCompleted || !o.IsCompleted) &&
            (!this.Settings.HideEmpty || o.Units != 0) &&
            (!this.Settings.MyFactionOnly || this.MyFaction() is 0 || o.Recruit.Faction == this.MyFaction()) && o.Recruit.Tier switch
        {
            Tier.Veteran => this.Settings.ShowVeteran,
            Tier.Elite => this.Settings.ShowElite,
            _ => this.Settings.ShowBasic,
        };

        private Vector4 TierColor(Tier tier) => tier switch
        {
            Tier.Veteran => this.Settings.VeteranColor,
            Tier.Elite => this.Settings.EliteColor,
            _ => new Vector4(0.85f, 0.85f, 0.85f, 1f),
        };

        private bool IsStarred(Recruit r) => this.Settings.Starred.Contains(r.Name);

        private void DrawAtlas(UiElementBase atlas, IReadOnlyList<AtlasMapNode> nodes)
        {
            var draw = ImGui.GetBackgroundDrawList();
            var display = ImGui.GetIO().DisplaySize;
            var scale = MathF.Max(0.5f, display.Y / 1440f);
            var target = this.selected is { } grid
                ? this.tracker.Outposts.FirstOrDefault(o => o.Grid.Equals(grid) && o.IsLoaded)
                : null;
            if (target != null) this.DrawRoute(draw, atlas, nodes, target, display, scale);
            if (!this.Settings.ShowLabels) return;

            foreach (var o in this.tracker.Outposts)
            {
                var starred = this.IsStarred(o.Recruit);
                if (!o.IsLoaded || (o != target && (!this.Shown(o) || (this.Settings.LabelStarredOnly && !starred)))) continue;
                if (atlas[o.Index] is not { } element) continue;
                var center = Center(element);
                if (!OnScreen(center, display)) continue;

                var text = o.Units is { } units ? $"{o.Recruit.FullName}: {units}" : o.Recruit.FullName;
                var size = ImGui.CalcTextSize(text);
                var pos = new Vector2(center.X - (size.X * 0.5f), center.Y + (this.Settings.LabelOffsetY * scale));
                var pad = new Vector2(4, 2) * scale;
                var color = ImGuiHelper.Color(this.TierColor(o.Recruit.Tier));
                var border = o == target ? ImGuiHelper.Color(this.Settings.RouteColor) :
                    starred ? ImGuiHelper.Color(this.Settings.StarColor) : color;
                var corner = starred ? pos - pad - new Vector2(size.Y, 0) : pos - pad;
                draw.AddRectFilled(corner, pos + size + pad, ImGuiHelper.Color(new Vector4(0.05f, 0.05f, 0.05f, 0.85f)), 3f);
                if (starred || o == target || o.Recruit.Tier != Tier.Basic) draw.AddRect(corner, pos + size + pad, border, 3f);
                if (starred) DrawStar(draw, pos + new Vector2(size.Y * -0.5f, size.Y * 0.5f), size.Y * 0.42f, ImGuiHelper.Color(this.Settings.StarColor));
                draw.AddText(pos, color, text);
            }
        }

        private void DrawRoute(
            ImDrawListPtr draw,
            UiElementBase atlas,
            IReadOnlyList<AtlasMapNode> nodes,
            Outpost target,
            Vector2 display,
            float scale)
        {
            var indexes = new Dictionary<GameOffsets.Natives.StdTuple2D<int>, int>();
            foreach (var node in nodes) indexes[node.GridPosition] = node.Index;
            var points = (target.Path ?? [target.Grid])
                .Select(g => indexes.TryGetValue(g, out var i) && atlas[i] is { } element ? Center(element) : (Vector2?)null)
                .ToList();

            var route = new TrackerUI.RouteAppearance(this.Settings.RouteColor, this.Settings.RouteWidth);
            for (var i = 1; i < points.Count; i++)
            {
                if (points[i - 1] is not { } from || points[i] is not { } to) continue;
                route.Line(draw, from, to);
            }

            if (points[0] is { } start)
            {
                // Point to the first map of the route when it is off screen.
                if (!OnScreen(start, display)) route.Line(draw, display * 0.5f, start);
                route.Ring(draw, start, 18f * scale);
            }

            if (points[^1] is { } end) route.Ring(draw, end, 26f * scale);
        }
    }
}
