// <copyright file="Program.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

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
