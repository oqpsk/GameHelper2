namespace Conquerors
{
    internal sealed partial class FormationPlanner
    {
        // Each card can be deployed once with an integer count in [1, inventory].
        // Work only on snapshots, never on live UI objects.
        private Plan ShiftPlan(int margin)
        {
            if (this.minimum <= 0 || this.seedOrder.Length == 0)
                return new Plan(new Stack?[8], new());

            var seeds = new List<(int[] Ids, int[] Counts)>();
            long ceiling = this.minimum * (100 + Math.Clamp(margin, 0, 20)) / 100;
            var best = new int[8];
            var amounts = new int[8];
            var trial = new int[8];
            var bestPower = long.MaxValue;
            var bestScore = double.NegativeInfinity;
            var units = new Unit[8];
            var weights = new double[8];
            var counts = new int[8];
            var costs = new int[8];
            var caps = new int[8];
            var active = new int[8];

            void Evaluate()
            {
                long capacity = 0, floor = 0;
                int ranged = 0, used = 0;
                bool exposed = false, spare = false;
                foreach (var i in this.availableSlots)
                {
                    var id = trial[i];
                    var back = id >= 0 && this.stacks[id].Type.BackLine;
                    if (back) ranged++;
                    exposed |= i < 4 && back;
                    spare |= i >= 4 && !back;
                    units[i] = default;
                    counts[i] = 0;
                    if (id < 0) continue;
                    active[used++] = i;
                    units[i] = this.troops[id];
                    capacity += units[i].Power;
                    floor += costs[i] = this.stacks[id].Type.Power;
                    caps[i] = this.stacks[id].Count;
                }
                if (capacity < this.minimum || floor > bestPower || ranged > this.rangedLimit || exposed && spare) return;

                // For fixed matchups, maximize sum(efficiency * sqrt(power)) to spread
                // risk across lanes. The continuous optimum is proportional to efficiency².
                CombatModel.Score(units, this.enemy, weights);
                long left = this.minimum;
                double total = 0;
                for (int k = 0; k < used; k++)
                {
                    int i = active[k];
                    weights[i] = Math.Max(0.01, weights[i] * weights[i]);
                    total += weights[i];
                }
                // Water-fill capped stacks. Reserve at least one soldier per selected card.
                long free = Math.Max(0, left - floor);
                for (int k = 0; k < used; k++)
                {
                    int i = active[k];
                    if (counts[i] != 0 || free * weights[i] / total < (long)(caps[i] - 1) * costs[i]) continue;
                    counts[i] = caps[i];
                    free -= (long)(caps[i] - 1) * costs[i];
                    total -= weights[i];
                    k = -1;
                    weights[i] = 0;
                    if (total < 1e-8) break;
                }
                for (int k = 0; k < used; k++)
                {
                    int i = active[k];
                    if (counts[i] == 0)
                        counts[i] = Math.Clamp(1 + (int)(free * weights[i] / total / costs[i]), 1, caps[i]);
                    left -= (long)counts[i] * costs[i];
                }

                // Repair rounding with two integer variables. Include boundaries so a
                // legal solution is always available by growing cards greedily first.
                for (int k = 0; k < used && left > 0; k++)
                {
                    int i = active[k];
                    int add = (int)Math.Min(caps[i] - counts[i], (left + costs[i] - 1) / costs[i]);
                    counts[i] += add;
                    left -= (long)add * costs[i];
                }
                if (left > 0) return;
                int a = -1, b = -1, ca = 0, cb = 0;
                long excess = -left;
                double loss = double.MaxValue;
                for (int k = 0; k < used && left < 0; k++)
                for (int l = k + 1; l < used; l++)
                {
                    int i = active[k], j = active[l];
                    long needed = left + (long)counts[i] * costs[i] + (long)counts[j] * costs[j];
                    for (int x = Math.Max(1, counts[i] - 16); x <= Math.Min(caps[i], counts[i] + 16); x++)
                    {
                        long y = Math.Max(1, (needed - (long)x * costs[i] + costs[j] - 1) / costs[j]);
                        if (y > caps[j]) continue;
                        long over = (long)x * costs[i] + y * costs[j] - needed;
                        if (over > excess) continue;
                        double move = Math.Abs(x - counts[i]) * costs[i] + Math.Abs(y - counts[j]) * costs[j];
                        if (over == excess && move >= loss) continue;
                        excess = over;
                        loss = move;
                        a = i; b = j; ca = x; cb = (int)y;
                    }
                }
                if (a >= 0) { counts[a] = ca; counts[b] = cb; }
                long power = this.minimum + excess;
                if (power > Math.Max(ceiling, bestPower)) return;
                if (margin > 0 && seeds.Count < 32 && power <= ceiling && used == this.seedOrder.Length)
                    seeds.Add(((int[])trial.Clone(), (int[])counts.Clone()));
                if (power > bestPower) return;
                for (int k = 0; k < used; k++)
                {
                    int i = active[k];
                    units[i].Count = counts[i];
                    units[i].Power = costs[i] * counts[i];
                }
                CombatModel.Score(units, this.enemy, weights);
                double value = 0;
                for (int k = 0; k < used; k++)
                {
                    int i = active[k];
                    value += weights[i] * Math.Sqrt(units[i].Power);
                }
                if (power == bestPower && value <= bestScore + 1e-7) return;
                bestPower = power;
                bestScore = value;
                trial.CopyTo(best, 0);
                counts.CopyTo(amounts, 0);
            }

            // Seed with a guaranteed qualifying prefix, then sample diverse lineups.
            var random = new Random(5324);
            var ids = Enumerable.Range(0, this.stacks.Length).ToArray();
            var selection = new int[8];
            for (int start = 0; start < 64; start++)
            {
                int n = 0, ranged = 0;
                if (start > 0) random.Shuffle(ids);
                foreach (var id in ids)
                {
                    if (this.stacks[id].Type.BackLine && ++ranged > this.rangedLimit) continue;
                    selection[n++] = id;
                    this.Place(selection.AsSpan(0, n), trial);
                    Evaluate();
                    if (n == this.availableSlots.Length) break;
                }
            }

            var basis = new int[8];
            for (int pass = 0; pass < 6; pass++)
            {
                best.CopyTo(basis, 0);
                basis.CopyTo(trial, 0);
                foreach (int i in this.availableSlots)
                {
                    foreach (int j in this.availableSlots)
                    {
                        if (j <= i) continue;
                        (trial[i], trial[j]) = (trial[j], trial[i]);
                        Evaluate();
                        (trial[i], trial[j]) = (trial[j], trial[i]);
                    }
                    for (int index = -1; index < Math.Min(96, ids.Length); index++)
                    {
                        int id = index < 0 ? -1 : ids.Length <= 96 ? index : ids[index];
                        if (id >= 0 && Array.IndexOf(basis, id) >= 0) continue;
                        trial[i] = id;
                        Evaluate();
                    }
                    trial[i] = basis[i];
                }
                if (best.SequenceEqual(basis)) break;
            }

            if (margin > 0) this.Refine(best, amounts, Math.Max(ceiling, bestPower), seeds);
            var slots = best.Select((id, i) => id < 0 ? null : this.stacks[id] with { Count = amounts[i] }).ToArray();
            var deployed = slots.Select(Unit.From).ToArray();
            var score = CombatModel.Score(deployed, this.enemy);
            var effects = new Dictionary<Stack, double>();
            foreach (int i in this.availableSlots)
            {
                if (slots[i] is not { } stack) continue;
                var old = deployed[i];
                deployed[i] = default;
                effects[stack] = score - CombatModel.Score(deployed, this.enemy);
                deployed[i] = old;
            }
            return new Plan(slots, effects);
        }
    }
}
