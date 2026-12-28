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

index.Update("one", area, false);
Check(index.Count == 3 && index.LoadedCount == 3, "active rewards only");
Check(List()[0][0].Key == 2 && List("", true).Single().Length == 1, "star sorting and filtering");
Check(List("混沌").Single().Length == 2, "group by reward");
Check(List(" HERO#12 ").Single().Single().Grid.Equals(At(3)), "owner search");
Check(List("乙")[0][0].Distance == int.MaxValue, "skip graph when closed");
index.Update("one", area, true);
Check(List("石").Length == 2 && index.Count == 3, "refresh without duplicates");
Check(List("混")[0].Select(s => s.Distance).SequenceEqual([0, 1]), "nearest first");
index.Select(At(3));
Check(index.Route().SequenceEqual([At(3), At(4)]), "nearest accessible start");
index.Select(At(3));
Check(!index.Route().Any(), "click again clears");
index.Select(At(6));
Check(index.Route().SequenceEqual([At(6)]), "unreachable marker only");
index.Update("one", [Spot(6, 2, "different", "神聖石")], true);
Check(index.Selected == null && index.LoadedCount == 1 && index.Count == 3, "changed owner clears selection");
index.Select(At(3));
Check(index.Selected == null && !List("hero")[0][0].Loaded, "unloaded rows disabled");
index.Update("one", [Spot(3), Node(5, None), Node(6, CompletedBase)], true);
Check(index.Count == 1 && List()[0][0].Loaded, "replace, retire, reload");
index.Select(At(3));
index.Update("one", [], true);
Check(index.Selected == null && index.LoadedCount == 0, "pan clears route");
index.Update("two", [Spot(8)], true);
Check(index.Count == 1 && List()[0][0].Grid.Equals(At(8)), "character isolation");
index.Reset();
Check(index.Count == 0, "clear history");
index.Update("two", [Node(1, AccessibleNow, 2, 4), Node(2, None, 3) with { Id = "MapUniqueReactor_04" },
    Node(4, None, 1, 5), Node(5, None, 4, 3), Spot(3)], true);
index.Select(At(3));
Check(index.Route().SequenceEqual([At(3), At(5), At(4), At(1)]), "cycles and reactor exclusion");
index.Update("two", [Node(1, AccessibleNow, 2), Spot(3)], true);
Check(index.Route().SequenceEqual([At(3)]), "no stale route across regions");
index.Update("two", [Spot(3)], false);
Check(index.Selected == null, "closing clears selection");
Console.WriteLine($"Passed {checks} hideout checks.");
