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
Check(index.Count == 3, "active rewards only");
Check(List()[0][0].Key == 2 && List("", true).Single().Length == 1, "star sorting and filtering");
Check(List("混沌").Single().Length == 2, "group by reward");
Check(List(" HERO#12 ").Single().Single().Grid.Equals(At(3)), "owner search");
Check(List("乙")[0][0].Distance == 0, "immediate distance on first snapshot");
index.Update(area);
Check(List("石").Length == 2 && index.Count == 3, "refresh without duplicates");
Check(List("混")[0].Select(s => s.Distance).SequenceEqual([0, 1]), "nearest first");
index.Select(At(3));
Check(index.Route().SequenceEqual([At(3), At(4)]), "nearest accessible start");
index.Select(At(3));
Check(!index.Route().Any(), "click again clears");
index.Select(At(6));
Check(index.Route().SequenceEqual([At(6)]), "unreachable marker only");
index.Update([Spot(6, 2, "different", "神聖石")]);
Check(index.Selected == null && index.Count == 1, "changed owner clears selection");
index.Select(At(3));
Check(index.Selected == null && List("hero").Length == 0, "no remembered rows");
index.Update([Spot(3), Node(5, None), Node(6, CompletedBase)]);
Check(index.Count == 1 && List()[0][0].Grid.Equals(At(3)), "replace, retire, reload");
index.Select(At(3));
index.Update([]);
Check(index.Selected == null && index.Count == 0, "pan clears route");
index.Update([Spot(8)]);
Check(index.Count == 1 && List()[0][0].Grid.Equals(At(8)), "independent snapshots");
index.Reset();
Check(index.Count == 0, "clear snapshot");
index.Update([Node(1, AccessibleNow, 2, 4), Node(2, None, 3) with { Id = "MapUniqueReactor_04" },
    Node(4, None, 1, 5), Node(5, None, 4, 3), Spot(3)]);
index.Select(At(3));
Check(index.Route().SequenceEqual([At(3), At(5), At(4), At(1)]), "cycles and reactor exclusion");
index.Update([Node(1, AccessibleNow, 2), Spot(3)]);
Check(index.Route().SequenceEqual([At(3)]), "no stale route across regions");
index.Update([Spot(3)]);
Check(index.Selected != null, "preserve same live selection");
index.Update([Spot(3, 2)]);
Check(index.Selected == null, "changed reward clears selection");
index.Select(At(3));
index.Update([Spot(3, 2) with { State = CompletedBase }]);
Check(index.Count == 0 && index.Selected == null, "completion removes live reward");
index.Update([Spot(8), Spot(8), Spot(10)]);
Check(index.Count == 2, "deduplicate by grid");
index.Update([Spot(99)]);
Check(index.Count == 1 && List()[0].Single().Grid.Equals(At(99)), "same filter with a new region");
index.Select(At(99));
index.Reset();
Check(index.Count == 0 && index.Selected == null, "closing clears list and selection");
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
