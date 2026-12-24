namespace Conquerors
{
    public enum EdgeSide { Auto, Left, Right }

    internal sealed partial class FormationPlanner
    {
        // Two distinct inventory cards, positive integral counts, front and back of one edge.
        // Prefer the closest legal power, then compare durability at that power.
        private Plan EdgePlan(Enemy target, EdgeSide side)
        {
            var slots = new Stack?[8];
            var result = new Plan(slots, new());
            if (target.RequiredPower <= 0 || this.stacks.Length < 2) return result;
            long goal = target.RequiredPower;
            long bestPower = 0;
            double bestScore = double.NegativeInfinity;
            int bestFront = -1, bestRear = -1, bestLane = -1, frontCount = 0, rearCount = 0;
            var last = target.Layout.Columns - 1;
            var right = side != EdgeSide.Left && target.Layout.CanPlace(last) && target.Layout.CanPlace(last + 4);
            var left = side != EdgeSide.Right && target.Layout.CanPlace(0) && target.Layout.CanPlace(4);
            if (!left && !right) return result;

            // Never expose a ranged card just to trim a few points of excess.
            var melee = Array.FindIndex(this.stacks, s => !s.Type.BackLine);
            bool protectFront = melee >= 0 && (long)this.stacks[melee].Power +
                this.stacks[melee == 0 ? 1 : 0].Power >= goal;
            int[] lanes = [last, 0];
            for (int i = 0; i < this.stacks.Length; i++)
            for (int j = i + 1; j < this.stacks.Length; j++)
            {
                var first = this.stacks[i];
                var second = this.stacks[j];
                if (protectFront && first.Type.BackLine && second.Type.BackLine) continue;
                if (first.Count < 1 || second.Count < 1) continue;
                long capacity = (long)first.Power + second.Power;
                if (capacity < Math.Min(goal, bestPower)) continue;
                int a = first.Type.Power, b = second.Type.Power;
                int gcd = Gcd(a, b);
                int stepX = b / gcd, stepY = a / gcd;
                long total = capacity;
                int x = first.Count, y = second.Count;
                if (capacity > goal)
                {
                    // For each residue of x, the smallest feasible x produces the
                    // least overshoot. Increasing x by b/gcd simply trades a/gcd y.
                    int lo = (int)Math.Max(1, (goal - second.Power + a - 1) / a);
                    int hi = Math.Min(first.Count, lo + stepX - 1);
                    for (int n = lo; n <= hi; n++)
                    {
                        int m = (int)Math.Max(1, (goal - (long)n * a + b - 1) / b);
                        long sum = (long)n * a + (long)m * b;
                        if (sum >= total) continue;
                        (total, x, y) = (sum, n, m);
                        if (sum == goal) break;
                    }
                }

                if (bestPower >= goal && (total < goal || total > bestPower)) continue;
                if (total != bestPower) { bestScore = double.NegativeInfinity; bestPower = total; }
                int low = -Math.Min((x - 1) / stepX, (second.Count - y) / stepY);
                int high = Math.Min((first.Count - x) / stepX, (y - 1) / stepY);
                foreach (var lane in lanes)
                {
                    if (lane == 0 ? !left : !right) continue;
                    for (int orientation = 0; orientation < 2; orientation++)
                    {
                        bool swap = orientation != 0;
                        int front = swap ? j : i, rear = swap ? i : j;
                        if (this.stacks[front].Type.BackLine && !this.stacks[rear].Type.BackLine) continue;
                        var (f, r) = this.Endurance(front, rear, lane);
                        // Maximize weighted HP plus the weaker stack's endurance.
                        // This piecewise-linear score peaks at an endpoint or the
                        // point where normalized front and rear durability meet.
                        double one = swap ? r / 0.40 : f / 0.60;
                        double two = swap ? f / 0.60 : r / 0.40;
                        double cross = (two * y - one * x) / (one * stepX + two * stepY);
                        int k = (int)Math.Floor(Math.Clamp(cross, low, high));
                        Check(low);
                        Check(high);
                        Check(k);
                        if (k < high) Check(k + 1);

                        void Check(int offset)
                        {
                            int nx = x + offset * stepX, ny = y - offset * stepY;
                            int nf = swap ? ny : nx, nr = swap ? nx : ny;
                            double hf = nf * f, hr = nr * r;
                            double score = 0.45 * (hf + hr) + 0.55 * Math.Min(hf / 0.60, hr / 0.40);
                            if (score <= bestScore) return;
                            bestScore = score;
                            bestFront = front;
                            bestRear = rear;
                            bestLane = lane;
                            frontCount = nf;
                            rearCount = nr;
                        }
                    }
                }
            }
            if (bestLane >= 0)
            {
                slots[bestLane] = this.stacks[bestFront] with { Count = frontCount };
                slots[bestLane + 4] = this.stacks[bestRear] with { Count = rearCount };
            }
            return result;
        }

        private static int Gcd(int a, int b)
        {
            while (b != 0) (a, b) = (b, a % b);
            return a;
        }

        // Per-soldier life after adjacency, healing, rebirth, blocking and enemy
        // damage modifiers. Use the existing combat model only for multipliers.
        private (double Front, double Rear) Endurance(int front, int rear, int lane)
        {
            Span<Unit> army = stackalloc Unit[8], allies = stackalloc Unit[8], enemies = stackalloc Unit[8];
            army.Clear();
            army[lane] = this.troops[front];
            army[lane + 4] = this.troops[rear];
            CombatModel.Prepare(army, this.enemy, allies);
            CombatModel.Prepare(this.enemy, army, enemies);
            return (this.Durability(front, lane, allies[lane], enemies),
                    this.Durability(rear, lane + 4, allies[lane + 4], enemies));
        }

        private double Durability(int id, int position, Unit defender, ReadOnlySpan<Unit> enemies)
        {
            var type = this.stacks[id].Type;
            double life = type.Life > 0 ? type.Life : type.Power * (type.Has("ThrownWeapon") ? 68 : type.BackLine ? 22 : 115);
            life *= defender.Health / this.troops[id].Health;
            double damage = 0, pressure = 0;
            for (int i = 0; i < 8; i++)
            {
                ref readonly var attacker = ref enemies[i];
                if (attacker.Power == 0) continue;
                double weight = attacker.Power * attacker.Attack;
                weight *= attacker.Has(Trait.TargetsBackLine) == (position >= 4) ? 1.5 : 1;
                pressure += weight;
                if (i % 4 == position % 4) weight *= 3;
                damage += weight * CombatModel.DamageFactor(attacker, defender);
            }
            return life / (pressure > 0 ? Math.Max(0.10, damage / pressure) : 1);
        }
    }
}
