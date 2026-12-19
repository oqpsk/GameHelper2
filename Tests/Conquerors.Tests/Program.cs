using Conquerors;
using Stack = Conquerors.Stack;

int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    checks++;
}

static Stack Make(int power, string trait = "Melee") =>
    new(new Troop($"{power}-{trait}", trait, power, new() { trait }), 1);
static Enemy Target(int needed, int columns = 4, int? siege = null) =>
    new("Test", [Make(100), null, null, null, null, null, null, null], needed)
        { Layout = new FormationLayout(columns, siege) };

Stack[] sample = [Make(1072), Make(1480), Make(912), Make(376), Make(5886, "Ranged"),
                  Make(4212), Make(3420, "Ranged"), Make(5174, "ThrownWeapon")];
var result = FormationPlanner.Suggest(sample, Target(7032, 4, 3));
Check(result.Power == 7140 && result.Slots.Count(x => x != null) == 4, "minimum example");
Check(result.Slots[6] == null, "Back 3");
Console.WriteLine($"Required 7032, recommended {result.Power}, excess {result.Power - 7032}");
Check(new ConquerorsSettings().Strategy == PowerStrategy.Minimum, "default");
Check(FormationPlanner.Suggest([], Target(50)).Power == 0, "empty");
Check(FormationPlanner.Suggest([Make(40),Make(50)],Target(100)).Power==90,"shortfall");
Check(FormationPlanner.Suggest([Make(50),Make(50)],Target(100)).Power==100,"duplicate stacks");
Check(FormationPlanner.Suggest([Make(99),Make(15)],Target(100), PowerStrategy.Balanced,5).Power==114,"no fit");
Check(FormationPlanner.Suggest([Make(100),Make(10),Make(50)],Target(100), PowerStrategy.Balanced,10).Power==110,"budget");
Check(FormationPlanner.Suggest([Make(100),Make(10),Make(50)],Target(0)).Power==160,"missing threshold");
Check(FormationPlanner.Suggest([Make(100),Make(10),Make(50)],Target(100),PowerStrategy.Maximum).Power==160,"maximum");
foreach (var mode in Enum.GetValues<PowerStrategy>())
{
    Stack[] army=[Make(60,"Ranged"),Make(40,"ThrownWeapon"),Make(51)];
    var plan=FormationPlanner.Suggest(army,Target(100,2,2),mode,30);
    Check(plan.Power==111 && plan.Slots[4]?.Power==60 && plan.Slots[5]==null,"protect back line");
    var forced=FormationPlanner.Suggest(army,Target(140,2,2),mode);
    Check(forced.Slots.Take(4).Count(s=>s?.Type.BackLine==true)==1,"forced overflow");
}

// Independent exhaustive oracle for small rosters. Minimize exposed stacks, then total.
var rng = new Random(3721);
for (int n=0;n<240;n++)
{
    var army=Enumerable.Range(0,rng.Next(1,12)).Select(i=>Make(rng.Next(1,61),
        new[]{"Melee","Ranged","ThrownWeapon","Unleashed"}[rng.Next(4)])).ToArray();
    var enemy=Target(rng.Next(1,300),rng.Next(2,5),n%3==0?2:null);
    var legal=Enumerable.Range(0,8).Where(enemy.Layout.CanPlace).ToArray();
    var rear=legal.Count(i=>i>=4);
    var minimum=Math.Min(enemy.RequiredPower,army.OrderByDescending(s=>s.Power).Take(legal.Length).Sum(s=>s.Power));
    var expected=(int.MaxValue,int.MaxValue);
    for(int mask=0;mask<(1<<army.Length);mask++)
    {
        int total=0,ranged=0,used=0;
        for(int i=0;i<army.Length;i++) if((mask & (1<<i))!=0)
        {
            total+=army[i].Power;
            if(army[i].Type.BackLine) ranged++;
            used++;
        }
        if(used>legal.Length || total<minimum) continue;
        var key=(Math.Max(0,ranged-rear),total);
        if(key.CompareTo(expected)<0) expected=key;
    }
    foreach(var mode in Enum.GetValues<PowerStrategy>())
    {
        var plan=FormationPlanner.Suggest(army,enemy,mode,20);
        Check(!plan.Limited && plan.Power>=minimum && plan.Slots.Where((s,i)=>s!=null && !legal.Contains(i)).Count()==0,$"legal {n}");
        Check(plan.Slots.Take(4).Count(s=>s?.Type.BackLine==true)==expected.Item1,$"front {n}");
        if(mode==PowerStrategy.Minimum) Check(plan.Power==expected.Item2,$"minimum {n}");
        if(mode==PowerStrategy.Balanced) Check(plan.Power<=Math.Max(expected.Item2,minimum*120/100),$"budget {n}");
    }
}
var reserves = Enumerable.Range(0, 256).Select(i => Make(3000 + i * 2, i % 3 == 0 ? "Ranged" : "Melee")).ToArray();
var large = FormationPlanner.Suggest(reserves, Target(17001, 4, 3));
Check(large.Power >= 17001 && large.Slots[6] == null && (large.Limited || large.Power == 17002), "bounded large roster");
Console.WriteLine($"Passed {checks} Conquerors checks.");
