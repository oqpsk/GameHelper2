using System.Numerics;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using HideoutTracker;
using Grid = GameOffsets.Natives.StdTuple2D<int>;
using static GameHelper.RemoteObjects.States.InGameStateObjects.AtlasMapNodeState;

int checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    checks++;
}

static Grid At(int x) => new(x, -4);
static MapCell Node(int x, AtlasMapNodeState state, params int[] edges) =>
    new(At(x), "Map", state, null, edges.Select(At).ToArray());
static MapCell Spot(int x, short key = 1, string owner = "hero#1234", string reward = "混沌石") =>
    new(At(x), "PlayerAtlasHideout", None, new(owner, key, reward), []);

var index = new RewardIndex();
var stars = new HashSet<short> { 2 };
RewardSpot[][] List(string query = "", bool only = false) => index.Groups(query, stars, only).ToArray();
MapCell[] area = [Node(1, AccessibleNow, 2), Node(2, None, 3), Spot(3),
    Node(4, AccessibleNow, 3), Spot(5, 1, "乙") with { State = AccessibleNow },
    Spot(6, 2, "丙", "神聖石"), Spot(7) with { Id = "PlayerAtlasHideoutInert" },
    Spot(8) with { State = CompletedBase }, Spot(9) with { Hideout = new("?", null, "") },
    Spot(10, reward: "  "), Node(11, None), Spot(12) with { Hideout = null }];

index.Update(area);
Check(index.Count == 6, "include all player hideout records, exclude inert and non-hideout");
Check(List()[0][0].Key == 2 && List("", true).Single().Length == 1, "star sorting and filtering");
Check(List("混沌").Single().Length == 4, "group by reward including inferred name");
Check(List(" HERO#12 ").Single().Any(s => s.Grid.Equals(At(3))), "owner search");
Check(List("乙")[0][0].Distance == 0, "immediate distance on first snapshot");
Check(List("?").Single().Single().Key == null, "no key is different from reward zero");
index.Update(area);
Check(index.Count == 6, "refresh without duplicates");
Check(List("混")[0].Take(2).Select(s => s.Distance).SequenceEqual([0, 1]), "nearest linked first");
index.Select(At(3));
Check(index.Target?.Distance == 1, "select a linked target");
index.Select(At(3));
Check(index.Target == null, "click again clears");
index.Select(At(6));
Check(index.Target == null && List("丙").Length == 1, "list disconnected reward without drawing");
index.Select(At(5));
index.Update([Spot(5, 1, "different") with { State = AccessibleNow }]);
Check(index.Selected == null && index.Count == 1, "changed owner clears selection");
index.Select(At(3));
Check(index.Selected == null && List("hero").Length == 0, "no remembered rows");
index.Update([Node(1, AccessibleNow, 2, 4), Node(2, None, 3) with { Id = "MapUniqueReactor_04" },
    Node(4, None, 1, 5), Node(5, None, 4, 3), Spot(3)]);
index.Select(At(3));
Check(index.Target?.Distance == 3, "cycles and reactor exclusion");
index.Update([Node(1, AccessibleNow, 2), Spot(3)]);
Check(index.Target == null && index.Count == 1, "no stale line after loss of connectivity");
index.Update([Node(1, AccessibleNow, 2), Node(2, None, 3) with { Mist = true }, Spot(3)]);
index.Select(At(3));
Check(index.Target == null, "cannot cross fog to reach unexplored region");
index.Update([Spot(9) with { Mist = true, State = AccessibleNow }]);
index.Select(At(9));
Check(index.Target == null && index.Count == 1, "mist marker cannot start a route");
index.Update([Spot(3) with { State = AccessibleNow, Hideout = new("", null, ""), Index = 18 }]);
index.Select(At(3));
Check(index.Target?.Index == 18, "unknown reward visible before nearby hover");
index.Update([Spot(3) with { State = AccessibleNow, Index = 71 }, Node(3, None) with { Index = 72 }]);
Check(index.Target?.Index == 71 && index.Target.Name == "混沌石", "keep selection as reward arrives and ignore overlapping widget");
index.Update([Spot(3, 2) with { State = AccessibleNow }]);
Check(index.Selected == null, "changed reward clears selection");
index.Select(At(3));
index.Update([Spot(3, 2) with { State = CompletedBase }]);
Check(index.Count == 1 && index.Selected == null && List()[0][0].Completed, "mark completed without guidance");
index.Update([Spot(8), Spot(8), Spot(10)]);
Check(index.Count == 2, "deduplicate by grid");
index.Update([Spot(1, 0, "A", "name"), Spot(2, 0, "B", "other"), Spot(3, 0, "C", "")]);
Check(List("C")[0][0].Name == "", "conflicting key never fabricates reward");
index.Update([Spot(1, 0, "A", "")]);
Check(List()[0][0].Name == "", "no cross-region name cache");
index.Update([Spot(2) with { Hideout = new("Owner", null, "Divine Orb") }]);
Check(List("Divine").Single().Single().Key == null, "reward names without keys remain searchable");
index.Update([]);
Check(index.Count == 0 && index.Selected == null, "empty snapshot clears list and selection");
var display = new Vector2(1920, 1080);
var here = new Vector2(320, 270);
var there = new Vector2(2700, -200);
Check(DirectGuide.Create(display, here, there) == new DirectGuide(here, there), "one direct segment to offscreen target");
Check(DirectGuide.Create(display, null, there)?.Start == display / 2, "missing current marker uses RT center");
Check(DirectGuide.Create(display, there, here)?.Start == display / 2, "offscreen current marker uses RT center");
Check(DirectGuide.Create(display, here, new(float.NaN, 0)) == null, "invalid widget coordinates ignored");
var oldSettings = Newtonsoft.Json.JsonConvert.DeserializeObject<HideoutSettings>("{}")!;
Check(oldSettings.ScalePercent == 140 && oldSettings.RouteWidth == 6, "old settings get new defaults");
oldSettings.ScalePercent = 190;
oldSettings.RouteWidth = 10;
oldSettings.RouteColor = new(.2f, .5f, 1f, .7f);
oldSettings.Favorites.Add(13);
var copy = Newtonsoft.Json.JsonConvert.DeserializeObject<HideoutSettings>(
    Newtonsoft.Json.JsonConvert.SerializeObject(oldSettings))!;
Check(copy.ScalePercent == 190 && copy.RouteWidth == 10 && copy.RouteColor == oldSettings.RouteColor &&
    copy.Favorites.Contains(13), "persist styling alongside favorites");
var recruits = Newtonsoft.Json.JsonConvert.DeserializeObject<RecruitTracker.RecruitTrackerSettings>(
    """{"StarColor":{"X":1,"Y":0.8,"Z":0.2,"W":1},"Starred":["Soldier"]}""")!;
Check(recruits.RouteColor != recruits.StarColor && recruits.Starred.Contains("Soldier"), "separate recruit route and existing stars");
recruits.RouteColor = new(1, 0, 0, 1);
recruits.RouteWidth = 11;
var restored = Newtonsoft.Json.JsonConvert.DeserializeObject<RecruitTracker.RecruitTrackerSettings>(
    Newtonsoft.Json.JsonConvert.SerializeObject(recruits))!;
Check(restored.RouteWidth == 11 && restored.RouteColor == recruits.RouteColor && restored.StarColor == recruits.StarColor,
    "persist recruit route without changing star color");
Console.WriteLine($"Passed {checks} tracker checks.");
