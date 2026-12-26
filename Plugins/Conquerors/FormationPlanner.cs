// <copyright file="FormationPlanner.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Conquerors
{
    public enum PowerStrategy { Minimum, Balanced, Maximum, Shift, EdgeTanks }

    internal sealed record Plan(Stack?[] Slots, Dictionary<Stack, double> EffectivePower, bool Limited = false)
    {
        public long Power => this.Slots.Sum(s => (long)(s?.Power ?? 0));
    }

    /// <summary>Search whole formations so a support troop gets credit for its effects on other slots.</summary>
    internal sealed partial class FormationPlanner
    {
        private readonly Stack[] stacks;
        private readonly Unit[] troops;
        private readonly Unit[] enemy;
        private readonly int[] availableSlots;
        private readonly long minimum;
        private readonly int rangedLimit;
        private readonly int[] seedOrder = [];
        private long maximum = long.MaxValue;

        private FormationPlanner(Stack[] roster, Enemy target)
        {
            this.stacks = roster.OrderByDescending(s => s.Power).ToArray();
            this.troops = this.stacks.Select(Unit.From).ToArray();
            this.enemy = target.Slots.Select(Unit.From).ToArray();
            this.availableSlots = Enumerable.Range(0, 8).Where(target.Layout.CanPlace).ToArray();
            this.minimum = Math.Min(target.RequiredPower, this.stacks.Take(this.availableSlots.Length).Sum(s => (long)s.Power));
            // Find the smallest number of exposed ranged stacks needed to qualify.
            // The strongest legal prefix is the maximum attainable for each ranged cap.
            var rear = this.availableSlots.Count(i => i >= 4);
            for (var cap = rear; cap <= this.availableSlots.Length; cap++)
            {
                var ranged = 0;
                this.seedOrder = Enumerable.Range(0, this.stacks.Length)
                    .Where(i => !this.stacks[i].Type.BackLine || ++ranged <= cap)
                    .Take(this.availableSlots.Length).ToArray();
                if (this.seedOrder.Sum(i => (long)this.stacks[i].Power) >= this.minimum)
                {
                    this.rangedLimit = cap;
                    break;
                }
            }
        }

        public static Plan Suggest(Stack[] roster, Enemy target, PowerStrategy strategy = PowerStrategy.EdgeTanks, int margin = 0, EdgeSide side = EdgeSide.Auto)
        {
            var planner = new FormationPlanner(roster, target);
            if (strategy == PowerStrategy.EdgeTanks) return planner.EdgePlan(target, side);
            if (strategy == PowerStrategy.Shift && target.RequiredPower > 0) return planner.ShiftPlan(margin);
            if (strategy != PowerStrategy.Maximum && target.RequiredPower > 0)
                return planner.BudgetPlan(strategy, margin);
            var order = Enumerable.Range(0, roster.Length).ToArray();
            var best = planner.Search(planner.seedOrder, out var score);
            // A lone vampire can be a poor substitution even when several together win.
            if (order.Count(i => planner.troops[i].Has(Trait.Vampiric)) >= 2 &&
                order.Skip(planner.availableSlots.Length).Any(i => planner.troops[i].Has(Trait.Vampiric)))
            {
                var ranged = 0;
                var cluster = order.OrderByDescending(i => planner.troops[i].Has(Trait.Vampiric))
                    .Where(i => !planner.stacks[i].Type.BackLine || ++ranged <= planner.rangedLimit).ToArray();
                var alternative = planner.Search(cluster, out var otherScore);
                if (otherScore > score) best = alternative;
            }

            var slots = best.Select(i => i < 0 ? null : planner.stacks[i]).ToArray();
            return new Plan(slots, planner.EstimatePower(best));
        }

        private double Score(ReadOnlySpan<int> slots, bool requirePower = true)
        {
            Span<Unit> army = stackalloc Unit[8];
            long power = 0;
            bool rangedFront = false, backAvailable = false;
            int rangedCount = 0;
            for (var i = 0; i < 8; i++)
            {
                army[i] = slots[i] < 0 ? default : this.troops[slots[i]];
                power += army[i].Power;
            }

            if (requirePower)
            {
                if (power < this.minimum || power > this.maximum) return double.NegativeInfinity;
                foreach (var i in this.availableSlots)
                {
                    var ranged = slots[i] >= 0 && this.stacks[slots[i]].Type.BackLine;
                    if (ranged) rangedCount++;
                    rangedFront |= i < 4 && ranged;
                    backAvailable |= i >= 4 && !ranged;
                }
                if (rangedCount > this.rangedLimit || (rangedFront && backAvailable)) return double.NegativeInfinity;
            }
            return CombatModel.Score(army, this.enemy);
        }

        private void Place(ReadOnlySpan<int> order, Span<int> slots)
        {
            slots.Fill(-1);
            foreach (var id in order)
            {
                var back = this.stacks[id].Type.BackLine;
                var slot = -1;
                foreach (var i in this.availableSlots)
                {
                    if (slots[i] >= 0) continue;
                    if (slot < 0) slot = i;
                    if ((i >= 4) == back) { slot = i; break; }
                }
                if (slot >= 0) slots[slot] = id;
            }
        }

        private int[] Search(int[] order, out double score)
        {
            var slots = new int[8];
            this.Place(order.AsSpan(0, Math.Min(order.Length, this.availableSlots.Length)), slots);
            return this.Improve(slots, out score);
        }

        private int[] Improve(int[] slots, out double score)
        {
            score = this.Score(slots);
            if (double.IsNegativeInfinity(score)) return slots;
            Span<int> best = stackalloc int[8];
            // Bounded best-improvement search. Swaps also cover moving to an empty slot.
            for (var pass = 0; pass < 12; pass++)
            {
                var before = score;
                foreach (var i in this.availableSlots)
                {
                    var previous = slots[i];
                    if (this.maximum != long.MaxValue && previous >= 0)
                    {
                        slots[i] = -1;
                        this.Consider(slots, best, ref score);
                        slots[i] = previous;
                    }
                    foreach (var j in this.availableSlots)
                    {
                        if (j <= i) continue;
                        (slots[i], slots[j]) = (slots[j], slots[i]);
                        this.Consider(slots, best, ref score);
                        this.TryIsolation(slots, i, best, ref score);
                        this.TryIsolation(slots, j, best, ref score);
                        (slots[i], slots[j]) = (slots[j], slots[i]);
                    }

                    for (var id = 0; id < this.stacks.Length; id++)
                    {
                        if (Array.IndexOf(slots, id) >= 0) continue;
                        slots[i] = id;
                        this.Consider(slots, best, ref score);
                        this.TryIsolation(slots, i, best, ref score);
                        slots[i] = previous;
                    }

                    this.TryIsolation(slots, i, best, ref score);
                }

                if (score == before) break;
                best.CopyTo(slots);
            }

            return slots;
        }

        // Test the placement and the gaps together. Moving an Unleashed troop
        // by itself may be a downgrade even if isolating it in a corner wins.
        private void TryIsolation(ReadOnlySpan<int> slots, int i, Span<int> best, ref double score)
        {
            if (slots[i] < 0 || !this.troops[slots[i]].Has(Trait.Unleashed)) return;
            Span<int> isolated = stackalloc int[8];
            slots.CopyTo(isolated);
            isolated[i ^ 4] = -1;
            if (i % 4 > 0) isolated[i - 1] = -1;
            if (i % 4 < 3) isolated[i + 1] = -1;
            this.Consider(isolated, best, ref score);
        }

        private void Consider(ReadOnlySpan<int> slots, Span<int> best, ref double score)
        {
            var value = this.Score(slots);
            if (value <= score + 0.0001) return;
            score = value;
            slots.CopyTo(best);
        }

        // Compare each stack with an empty slot so its contribution includes
        // effects on allies. Unassigned reserves get their best substitute slot.
        private Dictionary<Stack, double> EstimatePower(int[] slots)
        {
            var power = new Dictionary<Stack, double>();
            Span<double> without = stackalloc double[8];
            foreach (var i in this.availableSlots)
            {
                var current = slots[i];
                slots[i] = -1;
                without[i] = this.Score(slots, requirePower: false);
                slots[i] = current;
            }

            for (var id = 0; id < this.stacks.Length; id++)
            {
                var placement = Array.IndexOf(slots, id);
                double value = 0;
                foreach (var i in this.availableSlots)
                {
                    if (placement >= 0 && placement != i) continue;
                    var current = slots[i];
                    slots[i] = id;
                    value = Math.Max(value, this.Score(slots, requirePower: false) - without[i]);
                    slots[i] = current;
                }

                power[this.stacks[id]] = value;
            }

            return power;
        }
    }
}
