namespace Conquerors
{
    // Relative power model, not a prediction of the game's clock or a win probability.
    // Simultaneous losses. Rebuild auras from the surviving cards each tick.
    internal static class Attrition
    {
        internal static double Rate(ReadOnlySpan<Unit> army, ReadOnlySpan<Unit> enemy, double focus)
        {
            Span<Unit> ours = stackalloc Unit[8], theirs = stackalloc Unit[8];
            Span<Unit> a = stackalloc Unit[8], b = stackalloc Unit[8];
            army.CopyTo(ours);
            enemy.CopyTo(theirs);
            double start = 0, opposition = 0, protection = 0;
            for (int i = 0; i < 8; i++) { start += ours[i].Power; opposition += theirs[i].Power; }
            if (start == 0 || opposition == 0) return 0;
            double own = start, other = opposition;
            for (int round = 0; round < 14 && own > 0 && other > 0; round++)
            {
                CombatModel.Prepare(ours, theirs, a);
                CombatModel.Prepare(theirs, ours, b);
                for (int col = 0; col < 4; col++)
                    if (a[col].Power > 0 && a[col + 4].Power > 0)
                        protection += a[col + 4].Power / start;
                other = Resolve(a, b, theirs, enemy, focus);
                own = Resolve(b, a, ours, army, focus);
            }
            return own / start - other / opposition + 0.07 * protection / 14;
        }

        private static double Resolve(ReadOnlySpan<Unit> attackers, ReadOnlySpan<Unit> defenders,
            Span<Unit> live, ReadOnlySpan<Unit> original, double focus)
        {
            Span<double> hits = stackalloc double[8];
            Span<double> weights = stackalloc double[8];
            hits.Clear();
            for (int i = 0; i < 8; i++)
            {
                ref readonly var u = ref attackers[i];
                if (u.Power == 0) continue;
                var ranged = u.Has(Trait.Ranged | Trait.ThrownWeapon);
                var reach = i < 4 ? (ranged ? 0.68 : 1) : (ranged || attackers[i-4].Power == 0 ? 1 : 0.55);
                double sum = 0;
                for (int j = 0; j < 8; j++)
                {
                    if (defenders[j].Power == 0) continue;
                    var lane = i % 4 == j % 4 ? focus : 1;
                    var target = u.Has(Trait.TargetsBackLine) ? (j >= 4 ? 4.0 : 1.0) :
                        j < 4 ? 1 : defenders[j-4].Power == 0 ? 0.85 : ranged ? 0.24 : 0.04;
                    sum += weights[j] = lane * target;
                }
                if (sum == 0) continue;
                double attack = 0.115 * u.Power * u.Attack * reach / sum;
                for (int j = 0; j < 8; j++)
                    if (defenders[j].Power > 0)
                        hits[j] += attack * weights[j] * CombatModel.DamageFactor(u, defenders[j]) / defenders[j].Health;
            }

            double remaining = 0;
            for (int j = 0; j < 8; j++)
            {
                if (live[j].Power == 0) continue;
                var power = (int)Math.Max(0, Math.Round(live[j].Power - hits[j]));
                if (power == 0) live[j] = default;
                else
                {
                    live[j].Power = power;
                    live[j].Count = (int)Math.Ceiling((double)original[j].Count * power / original[j].Power);
                    remaining += power;
                }
            }
            return remaining;
        }
    }
}
