// <copyright file="RecruitTrackerCore.Window.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker
{
    using System.Globalization;
    using System.Numerics;
    using GameHelper.Utils;
    using ImGuiNET;
    using Grid = GameOffsets.Natives.StdTuple2D<int>;

    /// <content>The list window.</content>
    public sealed partial class RecruitTrackerCore
    {
        private Grid? selected;
        private string filter = string.Empty;

        private enum Column
        {
            Star,
            Soldier,
            Power,
            Outposts,
            Units,
            MapsAway,
        }

        private static void Cell(string text)
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(text);
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        // Units available in the open outposts of a group; null when none is open.
        private static int? Units(List<Outpost> group) =>
            group.Any(o => o.IsLoaded && o.Units != null) ? group.Sum(o => o.IsLoaded ? o.Units ?? 0 : 0) : null;

        private static (Column Column, bool Descending) SortOrder()
        {
            var specs = ImGui.TableGetSortSpecs();
            unsafe
            {
                return specs.NativePtr == null || specs.SpecsCount == 0
                    ? (Column.MapsAway, false)
                    : ((Column)specs.Specs.ColumnIndex, specs.Specs.SortDirection == ImGuiSortDirection.Descending);
            }
        }

        // A small button on the atlas; drag its edge to move it, and ImGui remembers where.
        private void DrawToggle()
        {
            ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X * 0.5f, 8f), ImGuiCond.FirstUseEver, new Vector2(0.5f, 0f));
            ImGui.SetNextWindowBgAlpha(0.88f);
            const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize |
                                           ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
            if (ImGui.Begin("##RecruitTrackerToggle", flags))
            {
                var open = this.Settings.ShowWindow;
                if (open) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive]);
                if (ImGui.Button($"{this.T("window.button", "Recruits")}###Toggle")) this.Settings.ShowWindow = !open;
                if (open) ImGui.PopStyleColor();
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.T(open ? "window.button_close" : "window.button_open", open ? "Close the outposts window" : "Open the outposts window"));
            }

            ImGui.End();
        }

        private void ScaleBy(int delta)
        {
            this.Settings.ScalePercent = Math.Clamp(this.Settings.ScalePercent + delta, 80, 250);
            this.SaveSettings();
        }

        private static void ContinueRow(float required)
        {
            if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + required <
                ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X)
                ImGui.SameLine();
        }

        private void DrawWindow(float zoom)
        {
            var screen = ImGui.GetIO().DisplaySize;
            var limit = Vector2.Max(new Vector2(240, 140), screen - new Vector2(32, 100));
            ImGui.SetNextWindowSizeConstraints(Vector2.Min(limit, new Vector2(530, 290) * zoom), limit);
            ImGui.SetNextWindowSize(Vector2.Min(limit, new Vector2(640, 420) * zoom), ImGuiCond.FirstUseEver);
            if (!ImGui.Begin(this.PluginText.Title("window.title", "Recruitment outposts", "RecruitTrackerWindow"), ref this.Settings.ShowWindow))
            {
                ImGui.End();
                return;
            }

            var position = ImGui.GetWindowPos();
            var clamped = Vector2.Clamp(position, Vector2.Zero, Vector2.Max(Vector2.Zero, screen - ImGui.GetWindowSize()));
            if (position != clamped) ImGui.SetWindowPos(clamped);
            ImGui.SetNextItemWidth(MathF.Min(200f * zoom, ImGui.GetContentRegionAvail().X * .38f));
            ImGui.InputTextWithHint("##filter", this.T("window.filter", "Soldier or tag (beast, ranged)"), ref this.filter, 64);
            ContinueRow(ImGui.GetFontSize() * 8);
            ImGui.Checkbox(this.PluginText.Label("window.starred_only", "Starred only", "StarredOnly"), ref this.Settings.StarredOnly);
            ContinueRow(ImGui.GetFontSize() * 10);
            ImGui.Checkbox(this.PluginText.Label("window.hide_completed", "Hide completed", "HideCompletedWindow"), ref this.Settings.HideCompleted);
            ContinueRow(ImGui.GetFontSize() * 8);
            ImGui.Checkbox(this.PluginText.Label("window.hide_empty", "Hide 0 units", "HideEmptyWindow"), ref this.Settings.HideEmpty);
            this.TierCheckbox("Basic", Tier.Basic, ref this.Settings.ShowBasic);
            ImGui.SameLine();
            this.TierCheckbox("Veteran", Tier.Veteran, ref this.Settings.ShowVeteran);
            ImGui.SameLine();
            this.TierCheckbox("Elite", Tier.Elite, ref this.Settings.ShowElite);
            ContinueRow(ImGui.GetFontSize() * 15);
            var faction = this.MyFaction();
            var label = this.T("window.my_faction", "Only my faction");
            ImGui.BeginDisabled(faction == 0);
            ImGui.Checkbox(faction == 0 ? $"{label}###MyFactionOnly" : $"{label} ({this.table!.Factions[faction]})###MyFactionOnly", ref this.Settings.MyFactionOnly);
            ImGui.EndDisabled();
            if (faction == 0 && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(this.T("window.faction_unknown", "Your faction wasn't found. Choose it in the plugin's settings."));
            if (ImGui.SmallButton("-##smaller")) this.ScaleBy(-10);
            ImGui.SameLine();
            ImGui.TextUnformatted($"{Math.Clamp(this.Settings.ScalePercent, 80, 250)}%");
            ImGui.SameLine();
            if (ImGui.SmallButton("+##larger")) this.ScaleBy(10);
            if (this.selected != null)
            {
                ContinueRow(ImGui.GetFontSize() * 8);
                if (ImGui.Button(this.PluginText.Label("window.clear_route", "Clear route", "ClearRoute"))) this.ClearRoute();
            }

            var status = this.StatusText();
            ContinueRow(ImGui.CalcTextSize(status).X);
            ImGui.TextDisabled(status);
            const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Sortable;
            if (ImGui.BeginTable("##recruits3", 6, flags))
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                ImGui.TableSetupColumn("##star", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort);
                ImGui.TableSetupColumn(this.T("window.soldier", "Soldier"), ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(this.T("window.power", "Power"), ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.PreferSortDescending);
                ImGui.TableSetupColumn(this.T("window.outposts", "Outposts"), ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.PreferSortDescending);
                ImGui.TableSetupColumn(this.T("window.units", "Units"), ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.PreferSortDescending);
                ImGui.TableSetupColumn(this.T("window.maps_away", "Maps away"), ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.DefaultSort);
                ImGui.TableHeadersRow();
                foreach (var group in this.Groups()) this.DrawGroup(group);
                ImGui.EndTable();
            }

            ImGui.End();
        }

        private void TierCheckbox(string name, Tier tier, ref bool value)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, this.TierColor(tier));
            ImGui.Checkbox(this.PluginText.Label("tier." + name.ToLowerInvariant(), name, "Tier" + name), ref value);
            ImGui.PopStyleColor();
        }

        private List<List<Outpost>> Groups()
        {
            var query = this.filter.Trim();
            var groups = this.tracker.Outposts
                .Where(o => this.Shown(o) && (!this.Settings.StarredOnly || this.IsStarred(o.Recruit)))
                .Where(o => query.Length == 0 || o.Recruit.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            o.Recruit.Tags.Any(t => t.StartsWith(query, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(o => o.Recruit.Name)
                .Select(g => g.OrderBy(o => o.MapsAway ?? int.MaxValue).ThenBy(o => o.Estimated).ThenBy(o => o.IsCompleted)
                    .ThenBy(o => o.Grid.X).ThenBy(o => o.Grid.Y).ToList())
                .ToList();

            var (column, descending) = SortOrder();
            groups.Sort((a, b) =>
            {
                // Starred soldiers always come first.
                var star = this.IsStarred(b[0].Recruit).CompareTo(this.IsStarred(a[0].Recruit));
                if (star != 0) return star;
                var result = column switch
                {
                    Column.Power => a[0].Recruit.Power.CompareTo(b[0].Recruit.Power),
                    Column.Outposts => a.Count.CompareTo(b.Count),
                    Column.Units => (Units(a) ?? -1).CompareTo(Units(b) ?? -1),
                    Column.MapsAway => (a[0].MapsAway ?? int.MaxValue).CompareTo(b[0].MapsAway ?? int.MaxValue),
                    _ => 0,
                };
                if (result == 0) result = string.Compare(a[0].Recruit.Name, b[0].Recruit.Name, StringComparison.CurrentCultureIgnoreCase);
                return descending ? -result : result;
            });
            return groups;
        }

        private void DrawGroup(List<Outpost> group)
        {
            var recruit = group[0].Recruit;
            ImGui.PushID(recruit.Name);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var starSize = ImGui.GetTextLineHeight();
            var starAt = ImGui.GetCursorScreenPos() + new Vector2(starSize * 0.5f);
            if (ImGui.InvisibleButton("##star", new Vector2(starSize)))
            {
                if (!this.Settings.Starred.Remove(recruit.Name)) this.Settings.Starred.Add(recruit.Name);
                this.SaveSettings();
            }

            var starColor = this.IsStarred(recruit) ? this.Settings.StarColor : new Vector4(0.4f, 0.4f, 0.4f, ImGui.IsItemHovered() ? 1f : 0.6f);
            DrawStar(ImGui.GetWindowDrawList(), starAt, starSize * 0.48f, ImGuiHelper.Color(starColor));
            ImGui.TableNextColumn();
            var expanded = ImGui.TreeNodeEx(recruit.Name, ImGuiTreeNodeFlags.SpanAvailWidth);
            if (recruit.Tags.Count > 0 && ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.TextUnformatted(string.Join(", ", recruit.Tags));
                ImGui.EndTooltip();
            }

            foreach (var tier in new[] { Tier.Veteran, Tier.Elite })
            {
                var count = group.Count(o => o.Recruit.Tier == tier);
                if (count == 0) continue;
                ImGui.SameLine();
                ImGui.PushStyleColor(ImGuiCol.Text, this.TierColor(tier));
                ImGui.TextUnformatted($"{count} {tier}");
                ImGui.PopStyleColor();
            }

            Cell(Number(recruit.Power));
            Cell(Number(group.Count));
            Cell(Units(group) is { } units ? Number(units) : string.Empty);
            this.DistanceCell(group[0]);
            if (expanded)
            {
                foreach (var outpost in group) this.DrawOutpost(outpost);
                ImGui.TreePop();
            }

            ImGui.PopID();
        }

        private void DrawOutpost(Outpost o)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            var isSelected = this.selected is { } grid && grid.Equals(o.Grid);
            var tier = o.Recruit.Tier == Tier.Basic ? string.Empty : $"{o.Recruit.Tier}  ";
            ImGui.BeginDisabled(o.IsCompleted || o.Units == 0);
            ImGui.PushStyleColor(ImGuiCol.Text, this.TierColor(o.Recruit.Tier));
            if (ImGui.Selectable($"{tier}({o.Grid.X}, {o.Grid.Y})###{o.Grid.X}_{o.Grid.Y}", isSelected, ImGuiSelectableFlags.SpanAllColumns))
            {
                this.ClearRoute();
                if (!isSelected)
                {
                    this.selected = o.Grid;
                    TrackerUI.AtlasNavigation.Pin(this.character, Source, new(o.Grid.X, o.Grid.Y), ImGuiHelper.Color(this.Settings.RouteColor));
                }
            }
            ImGui.PopStyleColor();
            ImGui.EndDisabled();
            Cell(string.Empty);
            Cell(string.Empty);
            Cell(o.IsLoaded && o.Units is { } units ? Number(units) : string.Empty);
            this.DistanceCell(o);
        }

        internal static string DistanceText(Outpost o, string completed, string open) => o switch
        {
            { IsCompleted: true } => completed,
            { MapsAway: 0, Estimated: false } => open,
            { MapsAway: { } maps } => (o.Estimated ? "~" : string.Empty) + Number(maps),
            _ => "-",
        };

        private void DistanceCell(Outpost o)
        {
            Cell(DistanceText(o, this.T("window.completed", "completed"), this.T("window.open", "open")));
            if (o.IsCompleted || !ImGui.IsItemHovered()) return;
            if (o.Estimated)
                ImGui.SetTooltip(this.T("window.estimated", "Based on saved routes. Updates when the area loads."));
            else if (!o.MapsAway.HasValue)
                ImGui.SetTooltip(this.T("window.unknown", "No route recorded yet. Pan over the connecting maps once."));
        }
    }
}
