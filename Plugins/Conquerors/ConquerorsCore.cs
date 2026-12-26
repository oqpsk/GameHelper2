// <copyright file="ConquerorsCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Conquerors
{
    using ClickableTransparentOverlay;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using ImGuiNET;
    using Newtonsoft.Json;

    public sealed class ConquerorsSettings : IPSettings
    {
        public bool AnnotateCards = true;
        public bool ShowMatchups = true;
        public PowerStrategy Strategy = PowerStrategy.EdgeTanks;
        public int StrategyVersion;
        public int MarginPercent = 0;
        public int ShiftMargin = 5;
        public EdgeSide Side = EdgeSide.Auto;

        internal void UpgradeStrategy()
        {
            // Older profiles always serialized the previous strategy, even when left at its default.
            if (this.StrategyVersion < 1 || !Enum.IsDefined(this.Strategy))
            {
                this.Strategy = PowerStrategy.EdgeTanks;
                this.Side = EdgeSide.Auto;
            }

            this.StrategyVersion = Math.Max(this.StrategyVersion, 1);
            if (!Enum.IsDefined(this.Side)) this.Side = EdgeSide.Auto;
        }
    }

    /// <summary>Read-only formation suggestions while browsing Conquerors missions.</summary>
    public sealed partial class ConquerorsCore : PCore<ConquerorsSettings>
    {
        private readonly BattleReader reader = new();
        private string SettingsPath => Path.Join(this.DllDirectory, "config", "settings.txt");
        private nint mapAddress;
        private bool controllerMode;
        private nint playerAddress;
        private long nextRead;
        private Battle? battle;
        private Enemy? target;
        private Enemy? observed;
        private int manualPower;
        private int inputPower;
        private bool pinned;
        private Plan? plan;
        private bool fullRoster;
        private Task<Plan>? pending;
        private bool shiftFailed;
        private (PowerStrategy Strategy, int Margin, EdgeSide Side) plannedOptions;
        private Stack[] roster = [];
        private (string Path, int Size)? expandedFont;

        public override void OnEnable(bool isGameOpened)
        {
            this.Reset();
            if (File.Exists(this.SettingsPath))
            {
                this.Settings = JsonConvert.DeserializeObject<ConquerorsSettings>(File.ReadAllText(this.SettingsPath)) ?? new();
                this.Settings.ShiftMargin = Math.Clamp(this.Settings.ShiftMargin, 0, 20);
                this.Settings.MarginPercent = Math.Clamp(this.Settings.MarginPercent, 0, 100);
            }

            this.Settings.UpgradeStrategy();
        }

        public override void OnDisable() => this.Reset();

        public override void SaveSettings()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this.SettingsPath)!);
            File.WriteAllText(this.SettingsPath, JsonConvert.SerializeObject(this.Settings, Formatting.Indented));
        }

        public override void DrawSettings()
        {
            this.DrawStrategy();
            ImGui.TextWrapped(this.PluginText.T("strategy.help",
                "Minimum uses the least qualifying power. Balanced favors combat within the extra budget. Maximum favors combat without a cap. Ranged troops stay behind unless needed to qualify."));
            ImGui.TextWrapped(this.PluginText.T("settings.help",
                "Select a battle on the world map, then open your army. Lock the enemy to keep planning against it while browsing other missions."));
            ImGui.Checkbox(this.PluginText.Label("settings.cards", "Mark army and reserve cards", "cards"),
                ref this.Settings.AnnotateCards);
            ImGui.Checkbox(this.PluginText.Label("settings.ratings", "Show effective and base power", "ratings"),
                ref this.Settings.ShowMatchups);
            ImGui.TextWrapped(this.PluginText.T("settings.estimate",
                "The top number estimates the stack's contribution, including bonuses to allies. Green means above base power, red below and white equal. Base power appears in gray underneath. Other reserves show their best slot."));

            ImGui.Spacing();
            ImGui.TextColored(ImGui.GetStyle().Colors[(int)ImGuiCol.CheckMark], this.PluginText.T("settings.about.title", "About"));
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.PushTextWrapPos();
            ImGui.TextColored(new System.Numerics.Vector4(1f, 1f, 0f, 1f), this.PluginText.T("settings.about.credit",
                "Most of the Conquerors UI was recreated from Arsenic's plugin for OriathHub."));
            ImGui.PopTextWrapPos();
        }

        private void Reset()
        {
            this.reader.Clear();
            this.mapAddress = this.playerAddress = 0;
            this.pinned = false;
            this.battle = null;
            this.target = this.observed = null;
            this.manualPower = this.inputPower = 0;
            this.plan = null;
            this.pending = null;
            this.shiftFailed = this.fullRoster = false;
            this.roster = [];
            this.nextRead = 0;
        }

        private void UpdatePlan(Battle current)
        {
            if (!this.pinned && current.Enemy is { } enemy)
            {
                if (this.observed?.Name != enemy.Name || !this.observed.Slots.SequenceEqual(enemy.Slots) ||
                    this.observed.Layout != enemy.Layout)
                    this.manualPower = this.inputPower = 0;
                this.observed = enemy;
            }
            if (this.observed is { } raw)
            {
                var effective = this.manualPower > 0 ? raw with { RequiredPower = this.manualPower } : raw;
                if (this.target?.Name != effective.Name || !this.target.Slots.SequenceEqual(effective.Slots) ||
                    this.target.RequiredPower != effective.RequiredPower || this.target.Layout != effective.Layout)
                {
                    this.target = effective;
                    this.plan = null;
                    this.pending = null;
                    this.shiftFailed = this.fullRoster = false;
                }
            }

            if (this.target == null) return;
            // Moving a stack between the army and reserve must not change the search order.
            var stacks = current.Army.Concat(current.Reserves).Select(card => card.Stack).OfType<Stack>()
                .OrderBy(s => s.Type.Id, StringComparer.Ordinal).ThenByDescending(s => s.Count).ToArray();
            var options = (this.Settings.Strategy, MarginPercent: this.Settings.Strategy == PowerStrategy.Shift ? this.Settings.ShiftMargin : this.Settings.MarginPercent, this.Settings.Side);
            // Keep the recommendation stable while Shift transfers soldiers to reserves.
            // Only pure snapshot data crosses the thread boundary.
            if (options.Strategy is PowerStrategy.Shift or PowerStrategy.EdgeTanks && this.target.RequiredPower > 0)
            {
                if (this.plannedOptions != options || (!this.fullRoster && current.RosterLoaded) ||
                    (this.roster.Length == 0 && stacks.Length != 0))
                {
                    this.pending = null;
                    this.plan = null;
                    this.shiftFailed = false;
                }
                if (this.pending is { IsCompleted: true } job)
                {
                    this.pending = null;
                    if (job.IsCompletedSuccessfully) this.plan = job.Result;
                    else { _ = job.Exception; this.shiftFailed = true; }
                }
                if (this.plan == null && this.pending == null && !this.shiftFailed)
                {
                    this.roster = stacks;
                    this.fullRoster = current.RosterLoaded;
                    this.plannedOptions = options;
                    var snapshot = this.target;
                    this.EnsureNameGlyphs(snapshot);
                    this.pending = Task.Run(() => FormationPlanner.Suggest(stacks, snapshot, options.Strategy, options.MarginPercent, options.Side));
                }
                return;
            }
            this.pending = null;
            if (this.plan == null || this.plannedOptions != options || !this.roster.SequenceEqual(stacks))
            {
                this.roster = stacks;
                this.plan = FormationPlanner.Suggest(stacks, this.target, options.Strategy, options.MarginPercent, options.Side);
                this.plannedOptions = options;
                this.EnsureNameGlyphs(this.target);
            }
        }

        // Game-localized names can contain characters missing from the common Chinese atlas.
        // ReplaceFont queues the rebuild between frames and leaves the saved settings alone.
        private void EnsureNameGlyphs(Enemy enemy)
        {
            var settings = Core.GHSettings;
            if (settings.UniversalFont || settings.FontLanguage != FontGlyphRangeType.ChineseSimplifiedCommon ||
                !string.IsNullOrEmpty(settings.FontCustomGlyphRange) ||
                this.expandedFont == (settings.FontPathName, settings.FontSize))
                return;

            var font = ImGui.GetFont();
            if (MissingChineseGlyph(font, enemy.Name) ||
                enemy.Slots.Any(s => s != null && MissingChineseGlyph(font, s.Type.Name)) ||
                this.roster.Any(s => MissingChineseGlyph(font, s.Type.Name)))
            {
                if (Core.Overlay.ReplaceFont(settings.FontPathName, settings.FontSize, FontGlyphRangeType.ChineseFull))
                    this.expandedFont = (settings.FontPathName, settings.FontSize);
            }
        }

        private static bool MissingChineseGlyph(ImFontPtr font, string text)
        {
            var lookup = font.IndexLookup;
            foreach (var c in text)
                if (c is >= '\u4e00' and <= '\u9fff' && (c >= lookup.Size || lookup[c] == ushort.MaxValue))
                    return true;
            return false;
        }

        public override void DrawUI()
        {
            var state = Core.States.InGameStateObject;
            var ui = state.GameUi;
            var controller = Core.GHSettings.EnableControllerMode;
            if (Core.States.GameCurrentState != GameStateTypes.InGameState || ui.Address == 0)
            {
                if (this.mapAddress != 0) this.Reset();
                return;
            }

            var player = state.CurrentAreaInstance.Player.Address;
            var now = Environment.TickCount64;
            if (this.controllerMode != controller || this.playerAddress != player)
            {
                this.Reset();
                this.controllerMode = controller;
                this.playerAddress = player;
            }

            // Controller tabs can be rebuilt without a zone change. Resolve them
            // at the same cadence as the cards, including when no menu is open.
            var keyboardMap = controller ? null : ui.WorldMapContainer;
            if (!controller && keyboardMap?.IsVisible != true)
            {
                if (this.mapAddress != 0) this.Reset();
                return;
            }

            if (now >= this.nextRead)
            {
                var root = controller ? ui.GetPanelAt(ui.Address) : null;
                var map = controller ? BattleReader.ControllerMap(root) : keyboardMap;
                if (map == null)
                {
                    if (this.mapAddress != 0) this.Reset();
                    this.nextRead = now + 90;
                    this.playerAddress = player;
                    return;
                }

                if (this.mapAddress != map.Address)
                {
                    this.Reset();
                    this.mapAddress = map.Address;
                    this.playerAddress = player;
                }

                this.nextRead = now + 90;
                this.battle = controller
                    ? this.reader.ReadController(root!, map, this.pinned)
                    : this.reader.Read(ui, map, this.pinned);
                if (this.battle != null) this.UpdatePlan(this.battle);
            }

            if (this.battle is not { } current || (!current.Editing && current.Enemy == null && !this.pinned))
                return;

            if (this.Settings.AnnotateCards && current.Editing && this.plan != null && this.target != null &&
                (this.plannedOptions.Strategy != PowerStrategy.EdgeTanks || this.plan.Power > 0))
                this.DrawCards(current, this.plan, this.target.Layout);
            this.DrawSummary(current);
        }
    }
}
