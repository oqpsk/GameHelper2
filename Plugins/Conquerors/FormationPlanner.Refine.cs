namespace Conquerors
{
    internal sealed partial class FormationPlanner
    {
        private void Refine(int[] best, int[] amounts, long limit, List<(int[] Ids, int[] Counts)> seeds)
        {
            var slots = new int[8];
            var counts = new int[8];
            var units = new Unit[8];
            double high = double.NegativeInfinity;
            var attempts = 0;
            void Test()
            {
                if (attempts >= 1200) return;
                long power = 0;
                int awkward = 0, ranged = 0;
                bool exposed = false, spare = false;
                foreach (var i in this.availableSlots)
                {
                    var id = slots[i];
                    var back = id >= 0 && this.stacks[id].Type.BackLine;
                    if (back) ranged++;
                    exposed |= i < 4 && back;
                    spare |= i >= 4 && !back;
                    units[i] = default;
                    if (id < 0) continue;
                    if (counts[i] < 1 || counts[i] > this.stacks[id].Count) return;
                    units[i] = this.troops[id];
                    units[i].Count = counts[i];
                    units[i].Power = counts[i] * this.stacks[id].Type.Power;
                    power += units[i].Power;
                    if (counts[i] % 5 != 0 && counts[i] != this.stacks[id].Count) awkward++;
                }
                if (power < this.minimum || power > limit || ranged > this.rangedLimit || exposed && spare) return;
                attempts++;
                // Prefer robust choices across diffuse and concentrated targeting.
                double broad = Attrition.Rate(units, this.enemy, 2);
                double focused = Attrition.Rate(units, this.enemy, 6);
                double value = 0.6 * Math.Min(broad, focused) + 0.2 * (broad + focused)
                    - 0.35 * (power - this.minimum) / this.minimum - 0.006 * awkward;
                if (value <= high + 1e-8) return;
                high = value;
                slots.CopyTo(best, 0);
                counts.CopyTo(amounts, 0);
            }

            // Try a rounded allocation with one flexible card to close the budget gap.
            void Round(long target)
            {
                long total = 0;
                foreach (int i in this.availableSlots)
                {
                    if (slots[i] < 0) continue;
                    var s = this.stacks[slots[i]];
                    counts[i] = Math.Min(s.Count, Math.Max(1, (counts[i] + 2) / 5 * 5));
                    total += counts[i] * (long)s.Type.Power;
                }
                Test();
                foreach (int i in this.availableSlots)
                {
                    if (slots[i] < 0) continue;
                    var s = this.stacks[slots[i]];
                    var old = counts[i];
                    long delta = (long)Math.Floor((target - total) / (double)s.Type.Power);
                    counts[i] = (int)Math.Clamp(old + delta, 1, s.Count);
                    Test();
                    counts[i] = old;
                }
            }

            best.CopyTo(slots, 0);
            amounts.CopyTo(counts, 0);
            Test();
            Round(limit);
            foreach (var seed in seeds)
            {
                seed.Ids.CopyTo(slots, 0);
                seed.Counts.CopyTo(counts, 0);
                Test();
                Round(limit);
            }
            var basis = new int[8];
            var original = new int[8];
            for (int pass = 0; pass < 5 && attempts < 1200; pass++)
            {
                var before = high;
                best.CopyTo(basis, 0);
                amounts.CopyTo(original, 0);
                basis.CopyTo(slots, 0);
                original.CopyTo(counts, 0);
                foreach (int i in this.availableSlots)
                {
                    if (basis[i] < 0) continue;
                    var cost = this.stacks[basis[i]].Type.Power;
                    foreach (int j in this.availableSlots)
                    {
                        if (i == j) continue;
                        (slots[i], slots[j]) = (slots[j], slots[i]);
                        (counts[i], counts[j]) = (counts[j], counts[i]);
                        Test();
                        (slots[i], slots[j]) = (slots[j], slots[i]);
                        (counts[i], counts[j]) = (counts[j], counts[i]);
                        if (basis[j] < 0) continue;
                        var to = this.stacks[basis[j]];
                        foreach (var take in new[] { 5, Math.Max(1, original[i] / 4), Math.Max(1, original[i] / 2) })
                        {
                            counts[i] = Math.Max(1, original[i] - take);
                            var add = (original[i] - counts[i]) * cost / to.Type.Power;
                            counts[j] = Math.Min(to.Count, original[j] + add);
                            Test();
                            counts[j] = Math.Min(to.Count, counts[j] + 1);
                            Test();
                            counts[i] = original[i];
                            counts[j] = original[j];
                        }
                    }
                    for (int id = 0; id < Math.Min(32, this.stacks.Length); id++)
                    {
                        if (Array.IndexOf(basis, id) >= 0) continue;
                        var card = this.stacks[id];
                        slots[i] = id;
                        counts[i] = Math.Clamp(original[i] * cost / card.Type.Power, 1, card.Count);
                        Test();
                        counts[i] = Math.Min(card.Count, counts[i] + 1);
                        Test();
                        slots[i] = basis[i];
                        counts[i] = original[i];
                    }
                }
                best.CopyTo(slots, 0);
                amounts.CopyTo(counts, 0);
                Round(limit);
                if (high == before) break;
            }
        }
    }
}
