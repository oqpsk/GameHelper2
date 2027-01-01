// <copyright file="Program.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

using GameHelper.RemoteObjects.States;
using GameHelper.RemoteObjects.UiElement;
using GameOffsets.Natives;
using GameOffsets.Objects.UiElement;

// Test the fork's world-map tabs independently of upstream's Radar tests.
var passed = 0;
foreach (var (host, index) in new[] { (21, 3), (22, 2) })
{
    Run($"controller Atlas menu {host}, tab {index}", () =>
    {
        var tree = new AtlasMenu();
        tree.Add(tree.Root, 23, 5); // social menu
        var tabs = tree.Add(tree.Add(tree.Root, host, 6), 2, 20);
        var tab = tree.Add(tabs, index, 5);
        var world = tree.Map(tab, 0);
        Assert(tree.Resolve() == world, "Missed the controller Atlas.");
        tree.Elements[tab] = tree.Elements[tab] with { Flags = 0 };
        Assert(tree.Resolve() == 0, "Kept hidden tab or accepted social panel.");
        var nextTab = tree.Add(tabs, 5, 5);
        var replacement = tree.Map(nextTab, 0);
        Assert(tree.Resolve() == replacement, "Failed to follow rebuilt tab.");
        tree.Elements[replacement] = tree.Elements[replacement] with { ParentPtr = world };
        Assert(tree.Resolve() == 0, "Accepted stale parent.");
        tree.Elements[replacement] = tree.Elements[replacement] with { Self = 0, ParentPtr = nextTab };
        Assert(tree.Resolve() == 0, "Accepted stale address.");
    });
}
Run("validate direct world map and reject malformed vector", () =>
{
    var tree = new AtlasMenu();
    var world = tree.Map(tree.Root, 23);
    Assert(tree.Resolve() == world, "Direct map not found.");
    tree.Elements[world] = tree.Elements[world] with { ChildrensPtr = default };
    Assert(tree.Resolve() == 0, "Accepted empty map.");
});
Run("input transition with reused HUD in both directions", () =>
{
    var guard = new InputTransitionGuard();
    foreach (byte mode in new byte[] { 0, 1, 0 })
    {
        Assert(!guard.Observe(mode, 10, 20, 0) && !guard.Ready, "Traversed a new mode immediately.");
        Assert(!guard.Observe(mode, 10, 20, 16), "Two frames are insufficient.");
        Assert(!guard.Observe(mode, 10, 20, 399), "Resumed early.");
        Assert(guard.Observe(mode, 10, 20, 400) && guard.Ready, "Stable HUD stayed paused.");
        Assert(guard.Observe(mode, 10, 20, 410), "Stable frame interrupted.");
    }
});

Run("input transition resets on replaced HUD or parent and missed reads", () =>
{
    var guard = new InputTransitionGuard();
    guard.Observe(1, 10, 20, 0);
    guard.Observe(1, 10, 20, 10);
    Assert(!guard.Observe(1, 11, 20, 500), "Replaced HUD accepted.");
    guard.Observe(1, 11, 20, 510);
    Assert(!guard.Observe(1, 11, 21, 1000), "Replaced root accepted.");
    Assert(!guard.Observe(1, 11, 21, 2000), "Long frame bypassed sample count.");
    Assert(guard.Observe(1, 11, 21, 2100), "Failed to recover at low FPS.");
    Assert(!guard.Observe(2, 11, 21, 2101) && !guard.Ready, "Unknown mode accepted.");
    Assert(!guard.Observe(1, 0, 21, 2200), "Missing HUD accepted.");
    Assert(!guard.Observe(1, 11, 0, 2300), "Missing root accepted.");
    guard.Observe(1, 11, 21, 2400);
    guard.Observe(1, 11, 21, 2500);
    guard.Reset();
    Assert(!guard.Observe(1, 11, 21, 3000), "Reused samples across detach.");
});

Run("input transition rapid flips and recovery", () =>
{
    var guard = new InputTransitionGuard();
    for (var i = 0; i < 10000; i++)
    {
        Assert(!guard.Observe((byte)(i % 2), 10, 20, i), "Transient frame escaped.");
    }

    Assert(!guard.Observe(1, 10, 20, 10000), "Resumed after one stable frame.");
    Assert(guard.Observe(1, 10, 20, 10400), "Did not recover.");
});

Run("Atlas close, reopen and controller panel replacement", () =>
{
    var refresh = new AtlasRefresh();
    Assert(refresh.Due(1, 13916, 0), "First visible snapshot delayed.");
    Assert(!refresh.Due(1, 13916, 799), "Large snapshot repeated early.");
    Assert(refresh.Due(1, 13916, 800), "Stable counts must still discover changes.");
    Assert(refresh.Due(2, 13916, 801), "New panel suppressed.");
    refresh.Reset();
    Assert(refresh.Due(2, 13916, 802), "Reopen suppressed.");
    Assert(!refresh.Due(2, 30001, 803) && !refresh.Due(0, 13916, 804), "Invalid snapshot accepted.");
    Assert(refresh.Due(2, 800, 805) && !refresh.Due(2, 800, 1154) &&
        refresh.Due(2, 800, 1155), "Small Atlas cadence changed.");
});

Run("Rapid pan limits full snapshots regardless of frame rate", () =>
{
    var refresh = new AtlasRefresh();
    var scans = 0;
    for (var i = 0; i < 10000; i++)
        if (refresh.Due(3, 13000 + i, i)) scans++;
    Assert(scans == 50, $"Unexpected scan count {scans}.");
});

Console.WriteLine($"Passed {passed} controller Atlas checks.");

void Run(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine($"PASS {name}");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class AtlasMenu
{
    internal readonly Dictionary<nint, UiElementBaseOffset> Elements = [];
    private readonly Dictionary<nint, nint> pointers = [];
    internal readonly nint Root;
    internal AtlasMenu() => Root = Add(0, 0, 77);

    internal nint Add(nint parent, int slot, int count)
    {
        nint address = 0x10000 + Elements.Count * 0x10000;
        nint start = address + 0x1000, end = start + count * IntPtr.Size;
        Elements[address] = new UiElementBaseOffset
        {
            Self = address, ParentPtr = parent, Flags = 0x800,
            ChildrensPtr = new StdVector { First = start, Last = end, End = end }
        };
        if (parent != 0) pointers[Elements[parent].ChildrensPtr.First + slot * IntPtr.Size] = address;
        return address;
    }

    internal nint Map(nint parent, int slot)
    {
        var world = Add(parent, slot, 22);
        Add(Add(world, 0, 10), 6, 860);
        return world;
    }

    internal nint Resolve() => ControllerAtlasResolver.FindWorldMap(Root, Elements.TryGetValue, pointers.TryGetValue);
}
