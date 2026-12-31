extern alias rt;
using RecruitTracker = rt::RecruitTracker;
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
Check(index.Count == 5, "exclude completed, inert and non-hideout");
Check(List()[0][0].Key == 2 && List("", true).Single().Length == 1, "star sorting and filtering");
Check(List("混沌").Single().Length == 3, "group by reward including inferred name");
Check(List(" HERO#12 ").Single().Any(s => s.Grid.Equals(At(3))), "owner search");
Check(List("乙")[0][0].Distance == 0, "immediate distance on first snapshot");
Check(List("?").Single().Single().Key == null, "no key is different from reward zero");
index.Update(area);
Check(index.Count == 5, "refresh without duplicates");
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
index.Select(At(3), 100);
Check(index.Target?.Distance == 3, "cycles and reactor exclusion");
index.Update([Node(1, AccessibleNow, 2), Spot(3)], 200);
Check(index.Target?.Distance == 3, "one incomplete graph does not break the guide");
index.Update([Node(1, AccessibleNow, 2), Spot(3)], 900);
Check(index.Target is { CanGuide: false } && index.Count == 1, "sustained disconnection pauses drawing");
index.Update([Spot(3) with { State = AccessibleNow, Index = 40 }], 950);
Check(index.Target is { CanGuide: true, Index: 40 }, "automatically reconnect by grid");
index.Update([], 1000);
Check(index.Selected != null && index.Target == null && index.Count == 0, "empty frame retains selection only");
index.Update([Spot(3) with { State = AccessibleNow, Index = 77, Hideout = new("", null, "") }], 1050);
Check(index.Target is { CanGuide: true, Index: 77, Owner: "hero#1234", Key: 1 }, "restore selection after reorder and metadata gap");
index.Update([Spot(3) with { State = AccessibleNow, Mist = true }], 1100);
Check(index.Target is { CanGuide: false }, "fog suppresses drawing immediately");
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
Check(index.Count == 0 && index.Selected == null && List().Length == 0, "hide completed and clear selection");
index.Update([Spot(3), Spot(3) with { State = CompletedBase }, Spot(4) with { Id = "PlayerAtlasHideoutInert" }]);
Check(index.Count == 0, "completed or inert wins over a duplicate");
index.Update([Spot(5) with { State = AccessibleNow }]);
index.Select(At(5));
index.Update([Spot(5) with { Id = "PlayerAtlasHideoutInert" }]);
Check(index.Selected == null && index.Count == 0, "retired target is cleared immediately");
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
var hold = new GuideHold();
Check(hold.Resolve(At(3), here, 100) == here && hold.Resolve(At(3), null, 200) == here, "bridge missing widget");
Check(hold.Resolve(At(3), null, 320) == null, "no long-lived stale coordinates");
hold.Resolve(At(3), here, 400);
Check(hold.Resolve(At(5), null, 410) == null, "never borrow a different target's point");
Span<Vector2> arrows = stackalloc Vector2[9];
var count = TrackerUI.RouteAppearance.ArrowPositions(new(-2000, 300), new(9000, 300), display, 6, arrows, out var dir);
Check(count >= 3 && dir == Vector2.UnitX && arrows[..count].ToArray().All(t => t.X > 0 && t.X < display.X), "arrows distributed over visible portion");
count = TrackerUI.RouteAppearance.ArrowPositions(new(1300, 300), new(150, 300), display, 6, arrows, out dir);
Check(count >= 3 && dir == -Vector2.UnitX && arrows[1].X < arrows[0].X, "arrows always point from origin to target");
count = TrackerUI.RouteAppearance.ArrowPositions(new(450, 1500), new(450, -300), display, 14, arrows, out dir);
Check(count >= 3 && dir == -Vector2.UnitY && arrows[1].Y < arrows[0].Y, "vertical segment");
Check(TrackerUI.RouteAppearance.ArrowPositions(new(500, 500), new(500, 500), display, 6, arrows, out _) == 0, "coincident nodes");
Check(TrackerUI.RouteAppearance.ArrowPositions(new(-250, -100), new(-10, 500), display, 6, arrows, out _) == 0, "fully off screen");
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
Check(recruits.ScalePercent == 140, "RT legacy settings default");
recruits.ScalePercent = 210;
var restored = Newtonsoft.Json.JsonConvert.DeserializeObject<RecruitTracker.RecruitTrackerSettings>(
    Newtonsoft.Json.JsonConvert.SerializeObject(recruits))!;
Check(restored.ScalePercent == 210 && restored.RouteWidth == 11 && restored.RouteColor == recruits.RouteColor && restored.StarColor == recruits.StarColor,
    "persist recruit route without changing star color");
var cacheDir = Path.Combine(Path.GetTempPath(), "rt-" + Guid.NewGuid().ToString("N"));
try
{
    var cache = new RecruitTracker.OutpostCache(cacheDir);
    var soldier = new RecruitTracker.Recruit("test", "Name", 1, []) { Faction = 2 };
    var seen = new Dictionary<Grid, RecruitTracker.SeenOutpost>();
    cache.Open("first", [soldier], seen);
    seen[At(3)] = new(soldier, AccessibleNow, 40);
    seen[At(-10)] = new(soldier, CompletedBase, null);
    Check(cache.Save(seen), "save durable identities");
    cache.Open("second", [soldier], seen);
    Check(seen.Count == 0, "separate characters");
    var reloaded = new RecruitTracker.OutpostCache(cacheDir);
    reloaded.Open("first", [soldier with { Name = "new" }], seen);
    Check(seen.Count == 2 && seen[At(3)].Recruit.Name == "new" && seen[At(-10)].State == CompletedBase,
        "restart rejoins identities with live names");
    seen.Remove(At(3));
    Check(reloaded.Save(seen), "save retirement");
    cache.Open("first", [soldier], seen);
    Check(!seen.ContainsKey(At(3)), "retired outpost stays retired");
    File.WriteAllText(Directory.GetFiles(cacheDir).Single(), "{");
    cache.Open("first", [soldier], seen);
    Check(seen.Count == 0, "bad cache cannot break rendering");
}
finally
{
    if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true);
}

var pin = new Vector2(-67, 206);
rt::TrackerUI.AtlasNavigation.Pin("hero", "rt", pin, 1234);
Check(TrackerUI.AtlasNavigation.Current("hero")?.Grid == pin && TrackerUI.AtlasNavigation.Current("other") == null,
    "share one pin across plugin assemblies and isolate profiles");
TrackerUI.AtlasNavigation.Pin("hero", "hideouts", new(5, 7), 2345);
Check(rt::TrackerUI.AtlasNavigation.Superseded("hero", "rt"), "switch owner");
rt::TrackerUI.AtlasNavigation.Clear("rt");
Check(TrackerUI.AtlasNavigation.Current("hero")?.Source == "hideouts", "old owner cannot clear replacement");
TrackerUI.AtlasNavigation.Clear("hideouts");
Check(TrackerUI.AtlasNavigation.Current("hero") == null, "clear shared marker");
Console.WriteLine($"Passed {checks} tracker checks.");
