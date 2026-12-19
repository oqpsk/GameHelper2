namespace Conquerors
{
    internal sealed partial class FormationPlanner
    {
        // A stack is indivisible. Search subsets in descending power order, never permutations.
        // The sum of the next free-slot count is an upper bound for any extension.
        private Plan BudgetPlan(PowerStrategy strategy, int margin)
        {
            var count = this.stacks.Length;
            var capacity = this.availableSlots.Length;
            var prefix = new long[count + 1];
            for (var i = 0; i < count; i++) prefix[i + 1] = prefix[i] + this.stacks[i].Power;
            var selected = new int[capacity];
            var best = new int[8];
            var seed = 0;
            long lowest = 0;
            foreach (var index in this.seedOrder)
            {
                if (lowest >= this.minimum) break;
                selected[seed++] = index;
                lowest += this.stacks[index].Power;
            }
            this.Place(selected.AsSpan(0, seed), best);

            // Keep the overlay responsive on exceptionally large reserve lists. The initial
            // prefix always qualifies if qualification is possible. Report any unfinished search.
            var remaining = 150000;
            var limited = false;
            var visited = new HashSet<(int Start, int Used, int Ranged, long Sum)>();
            void Minimize(int start, int used, int ranged, long sum)
            {
                if (sum >= this.minimum)
                {
                    if (sum < lowest)
                    {
                        lowest = sum;
                        this.Place(selected.AsSpan(0, used), best);
                    }
                    return;
                }

                if (used == capacity || !visited.Add((start, used, ranged, sum))) return;
                for (var i = start; i < count && lowest > this.minimum && !limited; i++)
                {
                    if (--remaining < 0) { limited = true; return; }
                    if (sum + prefix[Math.Min(count, i + capacity - used)] - prefix[i] < this.minimum) break;
                    var back = this.stacks[i].Type.BackLine;
                    if (back && ranged >= this.rangedLimit) continue;
                    if (i > start && this.stacks[i].Power == this.stacks[i - 1].Power &&
                        back == this.stacks[i - 1].Type.BackLine) continue;
                    var next = sum + this.stacks[i].Power;
                    if (next >= lowest) continue;
                    selected[used] = i;
                    Minimize(i + 1, used + 1, ranged + (back ? 1 : 0), next);
                }
            }
            Minimize(0, 0, 0, 0);

            // Preserve the minimum or the allowed band through every swap and substitution.
            var ceiling = strategy == PowerStrategy.Balanced
                ? this.minimum * (100 + Math.Clamp(margin, 0, 100)) / 100 : this.minimum;
            this.maximum = Math.Max(lowest, ceiling);
            var rating = this.Score(best);
            var candidate = new int[8];
            var evaluations = 2000;
            remaining = 40000;
            void Rank(int start, int used, int ranged, long sum)
            {
                if (sum >= this.minimum)
                {
                    this.Place(selected.AsSpan(0, used), candidate);
                    var value = this.Score(candidate);
                    if (value > rating)
                    {
                        rating = value;
                        candidate.CopyTo(best, 0);
                    }
                    evaluations--;
                }

                if (used == capacity || sum >= this.maximum) return;
                for (var i = start; i < count && evaluations > 0 && remaining > 0; i++)
                {
                    remaining--;
                    if (sum + prefix[Math.Min(count, i + capacity - used)] - prefix[i] < this.minimum) break;
                    var next = sum + this.stacks[i].Power;
                    if (next > this.maximum) continue;
                    var nextRanged = ranged + (this.stacks[i].Type.BackLine ? 1 : 0);
                    if (nextRanged > this.rangedLimit) continue;
                    selected[used] = i;
                    Rank(i + 1, used + 1, nextRanged, next);
                }
            }
            Rank(0, 0, 0, 0);
            this.Improve(best, out _);
            return new Plan(best.Select(i => i < 0 ? null : this.stacks[i]).ToArray(),
                this.EstimatePower(best), limited);
        }
    }
}
