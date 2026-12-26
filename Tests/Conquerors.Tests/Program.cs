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
var result = FormationPlanner.Suggest(sample, Target(7032, 4, 3), PowerStrategy.Minimum);
Check(result.Power == 7140 && result.Slots.Count(x => x != null) == 4, "minimum example");
Check(result.Slots[6] == null, "Back 3");
Console.WriteLine($"Required 7032, recommended {result.Power}, excess {result.Power - 7032}");
Check(new ConquerorsSettings() is { Strategy: PowerStrategy.EdgeTanks, Side: EdgeSide.Auto }, "edge default");
var profile = new ConquerorsSettings { Strategy = PowerStrategy.Shift, ShiftMargin = 12 };
profile.UpgradeStrategy();
Check(profile is { Strategy: PowerStrategy.EdgeTanks, Side: EdgeSide.Auto, ShiftMargin: 12 }, "upgrade old settings");
profile.Strategy = PowerStrategy.Minimum;
profile.UpgradeStrategy();
Check(profile.Strategy == PowerStrategy.Minimum, "persist explicit strategy after upgrade");
Check(FormationPlanner.Suggest([], Target(50), PowerStrategy.Minimum).Power == 0, "empty");
Check(FormationPlanner.Suggest([Make(40),Make(50)],Target(100), PowerStrategy.Minimum).Power==90,"shortfall");
Check(FormationPlanner.Suggest([Make(50),Make(50)],Target(100), PowerStrategy.Minimum).Power==100,"duplicate stacks");
Check(FormationPlanner.Suggest([Make(99),Make(15)],Target(100), PowerStrategy.Balanced,5).Power==114,"no fit");
Check(FormationPlanner.Suggest([Make(100),Make(10),Make(50)],Target(100), PowerStrategy.Balanced,10).Power==110,"budget");
Check(FormationPlanner.Suggest([Make(100),Make(10),Make(50)],Target(0), PowerStrategy.Minimum).Power==160,"missing threshold");
Check(FormationPlanner.Suggest([Make(100),Make(10),Make(50)],Target(100),PowerStrategy.Maximum).Power==160,"maximum");
foreach (var mode in Enum.GetValues<PowerStrategy>().Where(m => m != PowerStrategy.EdgeTanks))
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
    foreach(var mode in Enum.GetValues<PowerStrategy>().Where(m => m != PowerStrategy.EdgeTanks))
    {
        var plan=FormationPlanner.Suggest(army,enemy,mode,20);
        Check(!plan.Limited && plan.Power>=minimum && plan.Slots.Where((s,i)=>s!=null && !legal.Contains(i)).Count()==0,$"legal {n}");
        Check(plan.Slots.Take(4).Count(s=>s?.Type.BackLine==true)==expected.Item1,$"front {n}");
        if(mode==PowerStrategy.Minimum) Check(plan.Power==expected.Item2,$"minimum {n}");
        if(mode==PowerStrategy.Balanced) Check(plan.Power<=Math.Max(expected.Item2,minimum*120/100),$"budget {n}");
    }
}
var reserves = Enumerable.Range(0, 256).Select(i => Make(3000 + i * 2, i % 3 == 0 ? "Ranged" : "Melee")).ToArray();
var large = FormationPlanner.Suggest(reserves, Target(17001, 4, 3), PowerStrategy.Minimum);
Check(large.Power >= 17001 && large.Slots[6] == null && (large.Limited || large.Power == 17002), "bounded large roster");
static Stack Card(int power,int count,string trait = "Melee") => Make(power,trait) with { Count = count };
var three = new[] { Card(12,275), Card(9,154), Card(6,141) };
var tuned = FormationPlanner.Suggest(three, Target(5324), PowerStrategy.Shift);
Console.WriteLine($"Shift sample: {tuned.Power} ({string.Join(", ",tuned.Slots.OfType<Stack>().Select(s=>$"{s.Count}x{s.Type.Power}"))})");
Check(tuned.Power == 5325, "integer rounding");
var mixed = three.Concat(new[] { Card(7,220), Card(5,300,"Ranged"), Card(6,250,"ThrownWeapon"),
    Card(7,250,"Ranged"), Card(8,210,"Ranged") }).ToArray();
foreach (var siege in new int?[] { null, 2, 3 })
{
    var target = Target(5324,4,siege);
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var shift = FormationPlanner.Suggest(mixed,target,PowerStrategy.Shift);
    Console.WriteLine($"Siege {siege ?? 0}, {shift.Power}, {watch.ElapsedMilliseconds}ms, {string.Join(" ",shift.Slots.Select(s=>s?.Count ?? 0))}");
    Check(shift.Power == 5324 && shift.Slots.OfType<Stack>().Count() == (siege == null ? 8 : 7), "full split grid");
    Check(shift.Slots.Take(4).All(s=>s?.Type.BackLine == false), "front protected");
    Check(shift.Slots.Skip(4).All(s=>s==null || s.Type.BackLine), "rear roles");
    Check(shift.Slots.Where((s,i)=>!target.Layout.CanPlace(i) && s!=null).Count()==0,"reserved slot");
    Check(shift.Slots.OfType<Stack>().All(s=>s.Count>0 && s.Count<=mixed.Single(c=>c.Type==s.Type).Count),"inventory");
}
var boost = new Stack(new Troop("boost","boost",5,new(){"Ranged","BuffsAllies"}),500);
var synergy = FormationPlanner.Suggest([Card(5,500),Card(5,500),boost], Target(1500,2),PowerStrategy.Shift);
int buffSlot = Array.FindIndex(synergy.Slots,s=>s?.Type==boost.Type);
Check(buffSlot>=4 && synergy.Slots[buffSlot-4]?.Count>synergy.Slots[(buffSlot-4)^1]?.Count, "buffed lane gets more troops");
var counter = new Stack(new Troop("counter","counter",5,new(){"Melee","EffectiveBeasts"}),500);
var beasts = Target(1500,2) with { Slots = [Make(100,"Beast"),null,null,null,null,null,null,null] };
var strong = FormationPlanner.Suggest([Card(5,500),counter],beasts,PowerStrategy.Shift);
Check(strong.Slots.OfType<Stack>().Single(s=>s.Type==counter.Type).Count>150,"counter gets more troops");
Check(FormationPlanner.Suggest(mixed,Target(1),PowerStrategy.Shift).Power==5, "tiny threshold");
Check(FormationPlanner.Suggest(three,Target(10000),PowerStrategy.Shift).Power==5532, "inventory ceiling");
Check(FormationPlanner.Suggest([],Target(100),PowerStrategy.Shift).Power==0, "empty shift");
// Screenshot counts and total. Costs, traits and available cards are synthetic.
var fort = Target(3529,4,3) with { Slots = [
    Card(6,103),Card(6,81),Card(6,123),Card(7,157),
    Card(6,97),Card(7,139,"Ranged"),Card(7,162,"Ranged"),Card(16,55,"Ranged")] };
Check(fort.Power==6510 && new ConquerorsSettings().ShiftMargin==5,"fortress inputs");
var clock = System.Diagnostics.Stopwatch.StartNew();
var siegePlan = FormationPlanner.Suggest(mixed,fort,PowerStrategy.Shift,5);
Console.WriteLine($"Fortress: {siegePlan.Power} in {clock.ElapsedMilliseconds}ms, {string.Join(" ",siegePlan.Slots.Select(s=>s?.Count ?? 0))}");
Check(siegePlan.Slots[6]==null && siegePlan.Power is >=3529 and <=3705,"fortress budget");
Check(siegePlan.Slots.Take(4).All(x=>x?.Type.BackLine!=true),"rear protected");
Check(siegePlan.Slots.SequenceEqual(FormationPlanner.Suggest(mixed,fort,PowerStrategy.Shift,5).Slots),"repeatability");
foreach (var column in new int?[]{null,2,3})
foreach (var need in new[]{1,37,3529,5300,50000})
{
    var mission = Target(need,4,column);
    var plan = FormationPlanner.Suggest(mixed,mission,PowerStrategy.Shift,5);
    var baseline = FormationPlanner.Suggest(mixed,mission,PowerStrategy.Shift,0);
    Check(plan.Power>=Math.Min(need,baseline.Power) && plan.Power<=Math.Max(need*105/100,baseline.Power),"margin limits");
    Check(plan.Slots.Where((s,i)=>s!=null && !mission.Layout.CanPlace(i)).Count()==0,"no blocked slot");
    Check(plan.Slots.OfType<Stack>().All(s=>s.Count>0 && s.Count<=mixed.Single(c=>c.Type==s.Type).Count),"split caps");
    Check(plan.Slots.OfType<Stack>().Select(s=>s.Type).Distinct().Count()==plan.Slots.OfType<Stack>().Count(),"no duplicated card");
}
// Edge mode has a hard two-card limit. Compare independently against every split.
static Plan Edge(Stack[] inventory, Enemy battle, EdgeSide side = EdgeSide.Auto) =>
    FormationPlanner.Suggest(inventory, battle, PowerStrategy.EdgeTanks, 5, side);
Stack tank(string id, int life, params string[] traits) =>
    new(new Troop(id,id,10,new(traits) { "Melee" }) { Life = life }, 200);
var oak = tank("oak",1300);
var iron = tank("iron",1150);
var healer = tank("aura",1110,"BuffAlliedLife");
var glass = tank("glass",130);
var padReserve = new[] { Card(11,463),Card(6,1709),Card(5,1542),Card(8,264),Card(11,934),
    Card(40,577),Card(6,697),Card(6,818),Card(6,519),Card(1,2788) };
var padTarget = new Enemy("Arid Reservoir", [Card(7,49),Card(31,9),Card(13,18),Card(6,29),
    Card(5,38),Card(21,10),Card(5,38),Card(7,29)],1215) { Layout = new(4,3) };
var padPair = FormationPlanner.Suggest(padReserve, padTarget);
Check(padPair.Power == 1215 && padPair.Slots.Count(s=>s!=null)==2 && padPair.Slots[6]==null &&
    (padPair.Slots[0]!=null && padPair.Slots[4]!=null || padPair.Slots[3]!=null && padPair.Slots[7]!=null),
    "controller default reaches 1215 with two edge stacks and siege");
var pair = Edge([oak,iron,healer,glass],Target(1840));
Check(pair.Power == 1840 && pair.Slots[3] != null && pair.Slots[7] != null,"avoid enemy-heavy left lane");
Check(pair.Slots.Any(s => s?.Type==oak.Type) && pair.Slots.Any(s => s?.Type==healer.Type),"prefer allied life synergy");
Console.WriteLine($"Edge pair: {pair.Slots[3]?.Type.Id} x{pair.Slots[3]?.Count}, {pair.Slots[7]?.Type.Id} x{pair.Slots[7]?.Count} at {pair.Power}");
Check(Edge([oak,iron],Target(1840),EdgeSide.Left).Slots[0]!=null,"force left");
Check(Edge([oak,iron],Target(1840,3,3)).Slots[0]!=null,"siege forces left");
Check(Edge([oak,iron],Target(1840,3,3),EdgeSide.Right).Power==0,"locked siege lane");
Check(Edge([oak,iron],Target(1840,2),EdgeSide.Right).Slots[5]!=null,"short grid");
Check(Edge([oak,iron],Target(0)).Power==0 && Edge([iron],Target(10)).Power==0,"no unsafe fallback");
Check(Edge([oak,iron,healer],Target(5000)).Power==4000,"shortfall with no third card");
Check(Edge([Card(9,40),Card(40,37)],Target(1840),EdgeSide.Right).Power==1840,"40 plus 37 example");
Check(Edge([Card(10,100),Card(10,100)],Target(111)).Power==120,"duplicate physical cards and overshoot");
Check(Edge([Card(10,100,"Ranged"), Card(10,100)],Target(110)).Slots.Take(4).All(s=>s?.Type.BackLine!=true),"melee in front");
var exposed = Edge([Card(3,1,"Ranged"),Card(7,1,"ThrownWeapon"),Card(8,1)],Target(10));
Check(exposed.Power==11 && exposed.Slots.Take(4).All(s=>s?.Type.BackLine!=true), "prefer melee over exact ranged pair");
Check(Edge([Card(3,1,"Ranged"),Card(7,1,"ThrownWeapon"),Card(1,1)],Target(10)).Power==10,"forced exposure");
for (int trial = 0; trial < 400; trial++)
{
    var stock=Enumerable.Range(0,rng.Next(2,10)).Select(i=>Card(rng.Next(1,100),rng.Next(1,18))).ToArray();
    var need=rng.Next(1,2400);
    var bestTotal=int.MaxValue;
    var fallback=0;
    for (int i=0;i<stock.Length;i++)
    for (int j=i+1;j<stock.Length;j++)
    for (int x=1;x<=stock[i].Count;x++)
    for (int y=1;y<=stock[j].Count;y++)
    {
        int sum=x*stock[i].Type.Power+y*stock[j].Type.Power;
        if (sum>=need) bestTotal=Math.Min(bestTotal,sum);
        fallback=Math.Max(fallback,sum);
    }
    var mission=Target(need,rng.Next(2,5),trial%3==0?2:null);
    var picked=Edge(stock,mission);
    Check(picked.Power==(bestTotal==int.MaxValue?fallback:bestTotal),$"exact power {trial}");
    var occupied=Enumerable.Range(0,8).Where(i=>picked.Slots[i]!=null).ToArray();
    Check(occupied.Length==2 && (occupied[0]==0 || occupied[0]==mission.Layout.Columns-1)
        && occupied[1]==occupied[0]+4 && mission.Layout.CanPlace(occupied[1]),"two edge slots");
    Check(picked.Slots.OfType<Stack>().All(s=>s.Count>0 && stock.Any(c=>c.Type==s.Type && s.Count<=c.Count)),"bounded amounts");
}
Console.WriteLine($"Passed {checks} Conquerors checks.");
