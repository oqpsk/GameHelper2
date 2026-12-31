// <copyright file="Program.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

using System.Numerics;
using System.Reflection;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using Grid = GameOffsets.Natives.StdTuple2D<int>;
using TrackerUI;
using AtlasMinimap;
using ImGuiNET;
using MapPanel = AtlasMinimap.Panel;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("Passed " + message);
}

var display = new Vector2(3840, 2060);
var unitBasis = new Camera(Vector2.UnitX, Vector2.UnitY, Vector2.Zero);
var destination = new Vector2(-67, 206);
var edge = new Vector2(-100, 206);
foreach (var bad in new Vector2?[] { null, new(1e24f, 0), new(80, 80), new(float.NaN, 0) })
{
    var line = TrackerUI.AtlasNavigation.Project(display, unitBasis, edge, 100, Vector2.Zero, destination, bad);
    Check(line?.From == display / 2 && line?.To == display / 2 + new Vector2(3300, 0), "edge rejects stale widget");
}
var exact = display / 2 + new Vector2(35, 12);
Check(TrackerUI.AtlasNavigation.Project(display, unitBasis, destination, 100, destination, destination, exact)?.To == exact,
    "snap to live widget near target");
Check(TrackerUI.AtlasNavigation.Project(display, unitBasis, destination, 100, null, edge, null)?.To.X < 0,
    "panning past destination reverses arrow");
var map = new Overview();
var layer = new TerrainLayer();
var camera = new Camera(new(144, 6), new(-5, 108), display / 2);
Sample[] Points(Camera c) => Enumerable.Range(0, 20).Select(i =>
{
    var grid = new Vector2(i % 5 - 2, i / 5 - 2);
    return new Sample(grid, c.Project(grid));
}).ToArray();
// A widget snapshot taken while the Atlas opens can have a compressed axis.
// The former determinant check accepted this exact 144:22 scale indefinitely.
var startup = new Overview();
var narrow = new Camera(new(144, 0), new(0, 22), display / 2);
var normal = new Camera(new(144, 0), new(0, 108), display / 2);
Check(!startup.Track(Points(narrow), display, true) && !startup.Start.HasValue &&
    startup.Basis.X == Vector2.UnitX && startup.Basis.Y == Vector2.UnitY,
    "stripe fit cannot replace the default grid");
Check(!startup.Track(Points(new Camera(new(0, 22), new(144, 0), display / 2)), display, true)
    && !startup.Track(Points(new Camera(new(135, 0), new(126, 44), display / 2)), display, true),
    "vertical stripe and near-parallel axes rejected");
Check(startup.Track(Points(normal), display, false) && startup.Tracking, "good frame recovery without reload");
var stable = startup.Basis;

// Exercise the host snapshot path, including failed calibration before the
// first marker, and a widget reorder without a corresponding node refresh.
var cold = new Overview();
var nav = new AtlasNavigation();
var hidden = BindingFlags.NonPublic | BindingFlags.Instance;
var nodeCtor = typeof(AtlasMapNode).GetConstructors(hidden).Single();
var cells = Enumerable.Range(0, 12).Select(i => (AtlasMapNode)nodeCtor.Invoke(
    [i, (nint)(100 + i), "Map", new Grid(i % 4, i / 4), (byte)1, (byte)0, AtlasMapNodeState.None,
        Array.Empty<string>(), Array.Empty<nint>(), Array.Empty<uint>(), Array.Empty<uint>(), Array.Empty<Grid>(), null])).ToArray();
var marker = (PlayerMarker)typeof(PlayerMarker).GetConstructors(hidden).Single().Invoke([22, (nint)99, 6]);
Check(nav.IndexSnapshot(cells, [], cold, true) && !nav.FitNearby(cold, display, true)
    && cold.Terrain.Count == 12 && !cold.Tracking, "terrain survives reload before widgets are ready");
Check(!nav.IndexSnapshot(cells, [marker], cold, true) && cold.Player == new Vector2(2, 1),
    "marker returns on the same snapshot while calibration is unavailable");
nav.AddWidget(9999, display / 2, display);
nav.AddWidget(100, new(float.NaN, 0), display);
nav.AddWidget(101, normal.Project(new(1, 0)), display);
Check(!nav.FitNearby(cold, display, false) && cold.Estimate == new Vector2(1, 0) && !cold.Tracking,
    "one visible cell gives an estimate only");
foreach (var cell in cells.Reverse())
    nav.AddWidget(cell.Address, normal.Project(new(cell.GridPosition.X, cell.GridPosition.Y)), display);
Check(nav.FitNearby(cold, display, false) && cold.Estimate == null && cold.Player == new Vector2(2, 1)
    && cold.Tracking && cold.Center.Length() < .01f, "same snapshot recovers from reordered widgets without panning");
var reloaded = new Overview();
reloaded.RestoreAxes(narrow.X, narrow.Y);
Check(!reloaded.HasAxes, "reject damaged reload axes");
reloaded.RestoreAxes(cold.Basis.X, cold.Basis.Y);
Check(!reloaded.Tracking && reloaded.Player == null && reloaded.Start == null && reloaded.Zoom == 0,
    "carry orientation only across a hot reload");
var shifted = new Camera(normal.X * 2, normal.Y * 2, display / 2 - new Vector2(288, 216));
Check(reloaded.Track(Points(shifted)[..2], display, true, true)
    && Vector2.Distance(reloaded.Center, stable.Project(new(1, 1))) < .01f,
    "two fresh anchors establish a new zoom and center after reload");
Check(!nav.IndexSnapshot(cells, [], cold, true) && cold.Player == new Vector2(2, 1),
    "transient marker gaps preserve player within a view");
nav.Reset();
cold.CloseView();
Check(!cold.HasAxes && cold.Player == null && cold.Estimate == null, "close clears all transient state");
var rev = startup.Revision;
for (var frame = 0; frame < 20; frame++) startup.Track(Points(narrow), display, true);
Check(stable == startup.Basis && rev == startup.Revision, "repeated bad snapshots cannot flatten terrain");
var recovery = new Overview();
recovery.Add(new(9, 15), 4, false);
recovery.Locate(new(9, 15));
var skew = new Camera(new(144, 0), new(0, 74), display / 2 - new Vector2(144, 148));
Check(recovery.Track(Points(skew), display, true), "plausible starting transform");
var original = recovery.Basis;
var terrainRevision = recovery.TerrainRevision;
recovery.Track(Points(normal), display, true);
for (var i = 0; i < 60; i++) recovery.Track(Points(normal), display, false);
Check(original == recovery.Basis, "a repeated frame does not count as independent snapshots");
recovery.Track(Points(normal), display, true);
Check(recovery.Track(Points(normal), display, true) && recovery.Basis.Similar(stable, .001f)
    && recovery.Player == new Vector2(9, 15) && recovery.TerrainRevision == terrainRevision &&
    recovery.Start.HasValue && Vector2.Distance(recovery.Start.Value, stable.Project(new(1, 2))) < .001f,
    "frame recovery preserves terrain and reprojects initial view");
var correctedRevision = recovery.Revision;
for (var i = 0; i < 12; i++)
{
    var z = i % 2 == 0 ? 1 : 2;
    recovery.Track(Points(new Camera(normal.X * z, normal.Y * z, display / 2 + new Vector2(i * 40, 0))), display, true);
}

Check(recovery.Revision == correctedRevision, "pan and zoom do not refit a stable map");

var anchors = Points(camera);
anchors[0] = new Sample(new(-2, -2), new(-50000, 80000));
Check(map.Calibrate(anchors, display) && map.Center.Length() < .01f, "camera ignores stale screen coordinates");
Check(!map.Follow(anchors[..1], display) && !map.Follow([anchors[1], anchors[1]], display)
    && !map.Follow([anchors[1], new(new(0, 0), new(float.NaN, 0))], display), "missing and invalid anchors");
var basis = map.Basis;
for (var y = -35; y <= 35; y++)
for (var x = -65; x <= 65; x++)
{
    if (Math.Abs(x) < 12 && Math.Abs(y) < 10) continue;
    map.Add(new(x, y), (byte)(x > 24 ? 5 : 3), Math.Abs(x) > 58);
}

map.Add(new(50000, 50000), 1, false);
for (var i = 0; i < 100; i++) map.Add(new(8000 + i, 2000), 0, true);
map.Add(new(28, 0), 0, true);
map.Locate(new(28, 0));
Check(map.Terrain[new(28, 0)] == 5 && map.Player == new Vector2(28, 0), "revealed biome wins over duplicate fog");
layer.Build(map, true, true);
uint At(GridKey g)
{
    var v = layer.Project(map.Basis.Project(g.Point));
    return layer.Pixel((int)v.X, (int)v.Y);
}

Check(At(new(0, 0)) == 0 && At(new(18, 0)) != 0 && At(new(18, 0)) != At(new(28, 0)),
    "unconnected regions keep their biomes and an internal hole");
Check(layer.Project(map.Basis.Project(new(62, 0))).X > 150, "distant fog chunks do not collapse the map");
Check(At(new(62, 0)) != 0, "unreachable edge included without a widget");
layer.Build(map, false, true);
Check(At(new(62, 0)) == 0 && At(new(40, 0)) != 0, "hide fog without losing unreachable terrain");
layer.Build(map, true, true);
var location = layer.Project(map.Basis.Project(map.Player!.Value));
map.Locate(new(50000, 50000));
layer.Build(map, true, true);
Check(layer.Project(map.Basis.Project(new(28, 0))) == location,
    "a transient player outlier cannot change the terrain bounds");
map.Locate(new(28, 0));
var revision = map.Revision;
for (var i = 0; i < 180; i++)
{
    var angle = i * MathF.Tau / 180;
    var pan = new Vector2(MathF.Cos(angle) * 5400, MathF.Sin(angle) * 3100);
    var zoom = i < 90 ? 1f : 2f;
    var c = new Camera(camera.X * zoom, camera.Y * zoom, display / 2 + pan);
    var samples = Points(c);
    Array.Reverse(samples);
    if (!map.Follow(samples, display) || Vector2.Distance(map.Center, -pan / (camera.Scale * zoom)) > .01f)
        throw new Exception("Camera drift during sweep");
}

Check(map.Revision == revision && basis == map.Basis && layer.Project(map.Basis.Project(map.Player.Value)) == location,
    "full perimeter pan, zoom and widget reordering leave the terrain stationary");
Check(layer.RunCount is > 10 and <= 6000, "bounded terrain drawing");
var sparse = new Overview();
for (var y = 0; y < 9; y++)
for (var x = 0; x < 18; x++) sparse.Add(new(x * 16, y * 16), 3, false);
var sparseLayer = new TerrainLayer();
sparseLayer.Build(sparse, true, true);
Check(sparseLayer.Pixel(90, 50) != 0, "sparse grid joins into land");
map.Lost();
Check(!map.Tracking && map.Terrain.Count > 8000, "terrain survives temporary loss of camera");

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var context = ImGui.CreateContext();
try
{
    var io = ImGui.GetIO();
    io.DisplaySize = display;
    io.Fonts.AddFontDefault();
    io.Fonts.Build();
    var panel = new MapPanel();
    foreach (var scale in new[] { 65, 100, 141, 200 })
    {
        var zoom = scale == 141 ? 10f : 1f;
        var c = new Camera(camera.X * zoom, camera.Y * zoom, display / 2 - camera.X * zoom * 28);
        Check(map.Follow(Points(c), display), "recover camera over player");
        ImGui.NewFrame();
        panel.Draw(ImGui.GetBackgroundDrawList(), map, new() { ScalePercent = scale, Horizontal = 0, Vertical = 100, Opacity = 96 }, display, "Your map", "Viewport",
            scale > 100 ? ("rt", new Vector2(20, 20), 0xff40aaff) : null, "28 grid");
        ImGui.Render();
        var data = ImGui.GetDrawData();
        var count = data.TotalVtxCount;
        var gold = 0;
        var cyan = 0;
        for (var i = 0; i < data.CmdListsCount; i++)
        {
            var list = data.CmdLists[i];
            for (var j = 0; j < list.VtxBuffer.Size; j++)
            {
                var vertex = list.VtxBuffer[j];
                if (vertex.pos.Y > display.Y - 32 * 1.43f * scale / 100) continue;
                if (vertex.col == 0xff65ceff) gold++;
                if (vertex.col == 0xffd9fa47) cyan++;
            }
        }

        Check(count > 100 && count < 32000 && gold > 0 && cyan > 0, $"visible frame and player at bottom left {scale}% with {count} vertices");
    }
}
finally
{
    ImGui.DestroyContext(context);
}

map.Reset();
Check(map.Terrain.Count == 0 && map.Start == null && map.Player == null, "session reset");

var root = Directory.CreateTempSubdirectory("AtlasCacheTest-");
try
{
    var cache = new TerrainCache(root.FullName);
    cache.Switch(map, "角色甲");
    for (var i = 0; i < 100000; i++)
        map.Add(new(i % 400 - 200, i / 400 - 100), (byte)(i % 16), i % 11 == 0);
    map.Locate(new(-15, -30));
    map.Calibrate(anchors, display);
    cache.Checkpoint(map, 10);
    var file = root.GetFiles("*.atlas").Single();
    Check(!cache.Failed && cache.SavedCount == 100000 && file.Length == 900040, "compact checkpoint of 100,000 cells");
    var stamp = file.LastWriteTimeUtc;
    map.CloseView();
    Check(map.Terrain.Count == 100000 && map.Player == null && !map.Tracking && map.Start == null, "close only resets live markers");
    cache.Checkpoint(map, 6000);
    Check(File.GetLastWriteTimeUtc(file.FullName) == stamp, "no redundant writes on close or camera changes");

    var restored = new Overview();
    var restart = new TerrainCache(root.FullName);
    restart.Switch(restored, "角色甲");
    Check(restored.Terrain.Count == map.Terrain.Count && map.Terrain.All(pair => restored.Terrain[pair.Key] == pair.Value)
        && restored.Player == null && restored.Start == null && !restored.Tracking, "restart restores distant land and fog without stale camera");
    restored.Add(new(-200, -100), 4, false);
    restored.Add(new(-200, -100), 0, true);
    restored.Add(new(520, -52), 3, false);
    restart.Checkpoint(restored, 100);
    restored.Add(new(521, -52), 5, false);
    restart.Checkpoint(restored, 200);
    Check(restart.SavedCount == 100001, "throttle repeated writes while panning");
    restart.Switch(restored, "角色乙");
    Check(restored.Terrain.Count == 0 && restart.SavedCount == 0, "separate character cache");
    restored.Add(new(-200, -100), 1, false);
    restart.Switch(restored, "角色甲");
    Check(restored.Terrain.Count == 100002 && restored.Terrain[new(-200, -100)] == 4 &&
        restored.Terrain[new(521, -52)] == 5, "new cells and fog upgrades saved on character change");
    restart.Switch(restored, "角色乙");
    Check(restart.ClearCurrent(restored) && restored.Terrain.Count == 0 && root.GetFiles().Length == 1,
        "clear current character only");
    restart.Switch(restored, "角色甲");
    Check(restored.Terrain.Count == 100002, "other character remains intact");
    var bytes = File.ReadAllBytes(file.FullName);
    bytes[10] ^= 1;
    File.WriteAllBytes(file.FullName, bytes);
    var bad = new TerrainCache(root.FullName);
    bad.Switch(restored, "角色甲");
    restored.Add(new(0, 0), 1, false);
    bad.Save(restored);
    Check(bad.Failed && restored.Terrain.Count == 1 && File.ReadAllBytes(file.FullName).SequenceEqual(bytes),
        "corruption is detected without overwriting the cache");
    Check(bad.ClearCurrent(restored) && !bad.Failed, "explicit reset after corruption");
    File.WriteAllBytes(file.FullName, bytes[..16]);
    var truncated = new TerrainCache(root.FullName);
    truncated.Switch(restored, "角色甲");
    Check(truncated.Failed && restored.Terrain.Count == 0, "truncated cache rejected");
    var blocked = new TerrainCache(file.FullName);
    blocked.Switch(restored, "角色甲");
    restored.Add(new(5, 9), 5, false);
    blocked.Save(restored);
    Check(blocked.Failed && restored.Terrain.Count == 1, "storage failure leaves the live terrain intact");
}
finally
{
    foreach (var file in root.GetFiles()) file.Delete();
    root.Delete();
}
