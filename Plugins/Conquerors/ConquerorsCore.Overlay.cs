// <copyright file="ConquerorsCore.Overlay.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Conquerors
{
    using System.Numerics;
    using ImGuiNET;

    public sealed partial class ConquerorsCore
    {
        private static readonly Vector4 Gold = new(1f, 0.82f, 0.34f, 1f);
        private static readonly Vector4 Green = new(0.47f, 1f, 0.59f, 1f);
        private static readonly Vector4 Red = new(1f, 0.53f, 0.46f, 1f);
        private static readonly Vector4 Neutral = new(0.88f, 0.9f, 0.95f, 1f);
        private static readonly Vector4 BasePowerGray = new(0.65f, 0.65f, 0.65f, 1f);
        private static uint Color(Vector4 color) => ImGui.ColorConvertFloat4ToU32(color);

        private string Row(bool front) => front ? this.PluginText.T("row.front", "Front") : this.PluginText.T("row.back", "Back");

        private void DrawStrategy()
        {
            var mode = (int)this.Settings.Strategy;
            string[] choices = [
                this.PluginText.T("strategy.minimum", "Minimum"),
                this.PluginText.T("strategy.balanced", "Balanced"),
                this.PluginText.T("strategy.maximum", "Maximum"),
                this.PluginText.T("strategy.shift", "Shift (beta 2.1)"),
                this.PluginText.T("strategy.edge", "Edge tanks")];
            ImGui.SetNextItemWidth(ImGui.GetFontSize() * 10);
            if (ImGui.Combo(this.PluginText.Label("strategy.mode", "Strategy", "powerMode"), ref mode, choices, choices.Length))
                this.Settings.Strategy = (PowerStrategy)mode;
            if (this.Settings.Strategy == PowerStrategy.EdgeTanks)
            {
                ImGui.SameLine();
                int side = (int)this.Settings.Side;
                string[] sides = [this.PluginText.T("edge.auto", "Auto"), this.PluginText.T("edge.left", "Left"), this.PluginText.T("edge.right", "Right")];
                ImGui.SetNextItemWidth(ImGui.GetFontSize() * 7);
                if (ImGui.Combo(this.PluginText.Label("edge.side", "Lane", "tankLane"), ref side, sides, sides.Length))
                    this.Settings.Side = (EdgeSide)side;
            }
            if (this.Settings.Strategy == PowerStrategy.Shift)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(ImGui.GetFontSize() * 8);
                ImGui.SliderInt(this.PluginText.Label("strategy.margin", "Extra budget", "shiftMargin"),
                    ref this.Settings.ShiftMargin, 0, 20, "%d%%", ImGuiSliderFlags.AlwaysClamp);
            }
            if (this.Settings.Strategy == PowerStrategy.Balanced)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(ImGui.GetFontSize() * 10);
                ImGui.SliderInt(this.PluginText.Label("strategy.margin", "Extra budget", "powerMargin"),
                    ref this.Settings.MarginPercent, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
            }
        }

        private void DrawSummary(Battle current)
        {
            var font = ImGui.GetFontSize();
            var screen = ImGui.GetIO().DisplaySize;
            ImGui.SetNextWindowPos(new Vector2(16, 24), ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowSize(new Vector2(Math.Min(screen.X * 0.65f, font * 52), 0), ImGuiCond.Always);
            ImGui.SetNextWindowBgAlpha(0.91f);
            var open = ImGui.Begin(this.PluginText.Title("window.title", "Conquerors · Battle planner", "ConquerorsPlanner"),
                ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoResize);
            try
            {
                if (!open) return;
                if (this.target == null)
                {
                    ImGui.TextWrapped(this.PluginText.T("hint.battle", "Select a battle on the world map to see a suggested army."));
                    return;
                }

                this.DrawStrategy();
                if (ImGui.TreeNode(this.PluginText.Label("power.adjust", "Correct required power", "correctPower")))
                {
                    ImGui.SetNextItemWidth(font * 7);
                    ImGui.InputInt("##manualPower", ref this.inputPower, 0, 0);
                    ImGui.SameLine();
                    var apply = ImGui.SmallButton(this.PluginText.T("power.apply", "Apply") + "##applyPower");
                    ImGui.SameLine();
                    var auto = ImGui.SmallButton(this.PluginText.T("power.auto", "Auto") + "##autoPower");
                    ImGui.SameLine();
                    ImGui.TextDisabled(this.PluginText.F("power.read", "Detected {0:N0}", this.observed?.RequiredPower ?? 0));
                    ImGui.TreePop();
                    if (auto || (apply && this.inputPower > 0))
                    {
                        this.manualPower = auto ? 0 : this.inputPower;
                        this.UpdatePlan(current);
                    }
                }
                if (this.manualPower > 0)
                    ImGui.TextColored(Gold, this.PluginText.F("power.override", "Manual requirement: {0:N0}", this.manualPower));
                if (this.Settings.Strategy is PowerStrategy.Shift or PowerStrategy.EdgeTanks && this.target.RequiredPower > 0)
                {
                    if (ImGui.SmallButton(this.PluginText.T("shift.refresh", "Recalculate") + "##shift"))
                    {
                        this.plan = null;
                        this.pending = null;
                        this.shiftFailed = false;
                        this.UpdatePlan(current);
                    }
                    ImGui.SameLine();
                    ImGui.TextWrapped(this.controllerMode
                        ? this.PluginText.T("controller.tip", "Plan frozen. Match the counts in your army. Recalculate after inventory changes.")
                        : this.PluginText.T("shift.tip", "Plan frozen. Shift + click to set counts. Recalculate after inventory changes."));
                }
                if (this.plan == null || this.plannedOptions.Strategy != this.Settings.Strategy || this.plannedOptions.Side != this.Settings.Side)
                {
                    ImGui.TextWrapped(this.shiftFailed ? this.PluginText.T("shift.error", "Calculation failed. Retry or change strategy.") :
                        this.PluginText.T("shift.busy", "Planning..."));
                    return;
                }

                var lockLabel = this.pinned ? this.PluginText.T("button.unlock", "Unlock") :
                    this.PluginText.T("button.lock", "Lock enemy");
                if (ImGui.SmallButton(lockLabel + "###pin"))
                {
                    this.pinned = !this.pinned;
                    this.UpdatePlan(current);
                    if (this.plan == null) return;
                }

                var target = this.target;
                var plan = this.plan;
                ImGui.SameLine();
                ImGui.TextColored(Red, this.PluginText.F("summary.enemy", "{0}  ·  Power {1:N0}", target.Name, target.Power));
                if (this.pinned || current.Enemy == null)
                {
                    ImGui.SameLine();
                    ImGui.TextDisabled(this.pinned ? this.PluginText.T("status.locked", "Locked") :
                        this.PluginText.T("status.previous", "Last selected"));
                }

                var layout = target.Layout;
                this.DrawFormation("enemy", target.Slots, null, layout);
                ImGui.TextUnformatted(this.PluginText.F("summary.grid", "Formation 2 × {0}", layout.Columns));
                if (layout.SiegeColumn is int column)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(Gold, this.PluginText.F("summary.siege", "Back {0} reserved for siege", column));
                }

                var actual = current.Army.Where((_, i) => layout.CanPlace(i)).Sum(card => (long)(card.Stack?.Power ?? 0));
                ImGui.TextUnformatted(this.PluginText.F("summary.usable", "Usable power {0:N0}", actual));
                if (target.RequiredPower > 0)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(actual >= target.RequiredPower ? Green : Red,
                        this.PluginText.F("summary.required", "Required {0:N0}", target.RequiredPower));
                }

                if (this.plannedOptions.Strategy == PowerStrategy.EdgeTanks && plan.Power == 0)
                {
                    if (target.RequiredPower <= 0)
                        ImGui.TextColored(Red, this.PluginText.T("edge.unknown", "Enter the required power above to plan two stacks."));
                    else if (this.Settings.Side != EdgeSide.Auto && !layout.CanPlace(this.Settings.Side == EdgeSide.Left ? 4 : layout.Columns + 3))
                        ImGui.TextColored(Gold, this.PluginText.T("edge.blocked", "Siege occupies this lane. Choose Auto or the other side."));
                    else
                        ImGui.TextColored(Gold, this.PluginText.T("edge.need", "Open your army. Two available cards are required."));
                    return;
                }
                ImGui.SameLine();
                ImGui.TextColored(Gold, this.PluginText.F("summary.suggested", "Suggested {0:N0}", plan.Power));
                var delta = plan.Power - target.RequiredPower;
                if (target.RequiredPower <= 0)
                    ImGui.TextDisabled(this.PluginText.T("strategy.unknown", "No power threshold available. Using Maximum."));
                else if (delta < 0)
                    ImGui.TextColored(Red, this.PluginText.F("strategy.short", "Short by {0:N0} power", -delta));
                else
                {
                    ImGui.SameLine();
                    ImGui.TextColored(delta == 0 ? Green : Gold, $"(+{delta:N0} / {delta * 100.0 / target.RequiredPower:0.##}%)");
                    if (this.plannedOptions.Strategy is PowerStrategy.Balanced or PowerStrategy.Shift &&
                        delta * 100 > (long)target.RequiredPower * this.plannedOptions.Margin)
                        ImGui.TextDisabled(this.PluginText.T("strategy.over", "No fit found within budget. Showing the closest qualifying army found."));
                }
                if (plan.Limited)
                    ImGui.TextDisabled(this.PluginText.T("strategy.limited", "Search limit reached. A lower qualifying total may exist."));
                if (plan.Slots.Take(4).Any(s => s?.Type.BackLine == true))
                    ImGui.TextColored(Gold, this.PluginText.T("strategy.front", "Rear full. Front-row ranged troops needed for this power target."));
                this.DrawFormation("suggested", plan.Slots, current.Army, layout);
                if (!current.RosterLoaded)
                {
                    ImGui.TextWrapped(this.PluginText.T("hint.roster", "Open your army to include reserve troops."));
                }

                if (this.Settings.ShowMatchups && plan.EffectivePower.Count > 0)
                {
                    var best = plan.EffectivePower.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.Type.Name)
                        .Take(3).Select(pair => $"{pair.Key.Type.Name} {pair.Value:N0}");
                    ImGui.TextWrapped(this.PluginText.F("summary.best", "Top effective power · {0}", string.Join("   ", best)));
                }
            }
            finally
            {
                ImGui.End();
            }
        }

        private void DrawFormation(string id, Stack?[] slots, Card[]? current, FormationLayout layout)
        {
            if (!ImGui.BeginTable(id, layout.Columns + 1, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner |
                ImGuiTableFlags.SizingStretchSame)) return;
            ImGui.TableSetupColumn("##row", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFontSize() * 3.3f);
            for (var i = 0; i < 8; i++)
            {
                if (!layout.InGrid(i)) continue;
                if (i % 4 == 0)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextDisabled(this.Row(i == 0));
                }

                ImGui.TableNextColumn();
                if (current != null && layout.IsSiegeSlot(i))
                {
                    ImGui.TextColored(Gold, this.PluginText.T("slot.siege", "Siege"));
                    continue;
                }

                if (slots[i] is not { } stack)
                {
                    ImGui.TextDisabled("—");
                    continue;
                }

                var correct = current != null && current[i].Stack == stack;
                var color = current == null ? Neutral : correct ? Green : Gold;
                ImGui.PushStyleColor(ImGuiCol.Text, color);
                ImGui.TextWrapped($"{stack.Type.Name} ×{stack.Count}");
                ImGui.PopStyleColor();
            }

            ImGui.EndTable();
        }

        private void DrawCards(Battle current, Plan plan, FormationLayout layout)
        {
            var draw = ImGui.GetForegroundDrawList();
            for (var i = 0; i < 8; i++)
            {
                var card = current.Army[i];
                var box = card.Bounds;
                if (box == default) continue;

                // Show where to move this stack even if its current slot must be cleared for siege.
                if (card.Stack is { } stack)
                {
                    var destination = plan.Slots[i] == stack ? i : Array.IndexOf(plan.Slots, stack);
                    if (destination >= 0)
                    {
                        this.DrawStack(draw, box, plan, stack, destination, placed: destination == i);
                        continue;
                    }
                }

                if (!layout.CanPlace(i))
                {
                    var label = layout.IsSiegeSlot(i) ? this.PluginText.T("slot.siege", "Siege") :
                        this.PluginText.T("slot.unavailable", "Unavailable");
                    Badge(draw, box, label, layout.InGrid(i) ? Gold : Neutral, false);
                    continue;
                }

                if (plan.Slots[i] is not { } desired)
                {
                    if (card.Stack != null)
                        Badge(draw, box, this.PluginText.T("slot.empty", "Leave empty"), Gold, false);
                    continue;
                }
                draw.AddRect(box.Min, box.Max, Color(Gold), 2f, ImDrawFlags.None, 2.5f);
                var desiredLabel = this.plannedOptions.Strategy is not (PowerStrategy.Shift or PowerStrategy.EdgeTanks) ? desired.Type.Name :
                    !this.controllerMode && card.Stack?.Type.Id == desired.Type.Id ? $"Shift ×{desired.Count}" : $"{desired.Type.Name} ×{desired.Count}";
                Badge(draw, box, desiredLabel, Gold, false);
            }

            if (current.ReserveClip is not { } clip) return;
            draw.PushClipRect(clip.Min, clip.Max, true);
            foreach (var card in current.Reserves)
            {
                var box = card.Bounds;
                if (card.Stack is not { } stack || box.Max.Y <= clip.Min.Y || box.Min.Y >= clip.Max.Y) continue;
                var slot = this.plannedOptions.Strategy is PowerStrategy.Shift or PowerStrategy.EdgeTanks
                    ? Array.FindIndex(plan.Slots, s => s != null && s.Type.Id == stack.Type.Id && s.Count <= stack.Count &&
                        !current.Army.Any(c => c.Stack == s))
                    : Array.IndexOf(plan.Slots, stack);
                this.DrawStack(draw, box, plan, stack, slot);
            }

            draw.PopClipRect();
        }

        private void DrawStack(ImDrawListPtr draw, Rect box, Plan plan, Stack stack, int destination, bool placed = false)
        {
            if (this.Settings.ShowMatchups) PowerBadge(draw, box, plan, stack);
            if (destination < 0) return;

            draw.AddRect(box.Min, box.Max, Color(placed ? Green : Gold), 2f, ImDrawFlags.None, 2.5f);
            if (!placed)
                Badge(draw, box, $"{this.Row(destination < 4)} {destination % 4 + 1}", Gold, true);
        }

        private static void PowerBadge(ImDrawListPtr draw, Rect box, Plan plan, Stack stack)
        {
            if (!plan.EffectivePower.TryGetValue(stack, out var power)) return;
            var effective = Math.Round(power);
            var color = effective > stack.Power ? Green : effective < stack.Power ? Red : Vector4.One;
            Badge(draw, box, $"{effective:N0}", color, false, $"{stack.Power:N0}");
        }

        private static void Badge(ImDrawListPtr draw, Rect box, string label, Vector4 color, bool right, string? basePower = null)
        {
            var width = box.Max.X - box.Min.X;
            if (width < 10) return;
            var size = Math.Clamp(width / 8.5f, 10f, 24f);
            // Leave room for the destination badge in the opposite corner.
            var maxWidth = basePower == null ? width - 10 : Math.Max(1f, width * 0.45f - 8);
            var scale = size / ImGui.GetFontSize();
            var split = label.IndexOf(' ');
            if (basePower == null && !right && split > 0 && ImGui.CalcTextSize(label).X * scale > maxWidth)
                label = label[..split] + "\n" + label[(split + 1)..];
            var top = ImGui.CalcTextSize(label);
            var bottom = basePower == null ? Vector2.Zero : ImGui.CalcTextSize(basePower);
            var bounds = new Vector2(Math.Max(top.X, bottom.X), top.Y + bottom.Y);
            scale = Math.Min(scale, maxWidth / Math.Max(1f, bounds.X));
            var extent = bounds * scale + new Vector2(6f, 4f);
            var pos = box.Min + new Vector2(right ? width - extent.X - 2f : 2f, 2f);
            draw.AddRectFilled(pos, pos + extent, 0xE51A1310u, 2f);
            var origin = pos + new Vector2(3f, 2f);
            var fontSize = ImGui.GetFontSize() * scale;
            draw.AddText(ImGui.GetFont(), fontSize, origin + new Vector2((bounds.X - top.X) * scale, 0), Color(color), label);
            if (basePower != null)
                draw.AddText(ImGui.GetFont(), fontSize, origin + new Vector2(bounds.X - bottom.X, top.Y) * scale,
                    Color(BasePowerGray), basePower);
        }
    }
}
