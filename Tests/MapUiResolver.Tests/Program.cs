// <copyright file="Program.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

using GameHelper.RemoteObjects.UiElement;
using GameOffsets.Natives;
using GameOffsets.Objects.UiElement;

// Exercise the production resolver with synthetic memory. No game process or overlay is started.
var passed = 0;
Run("resolves the live child vector", memory => ExpectResolved(memory));
Run("resolves keyboard GameUi[6][0/1]", memory => ExpectGameUiResolved(memory, false));
Run("resolves legacy controller GameUi[0][1/2]", memory =>
{
    memory.SetControllerLayout(0);
    ExpectGameUiResolved(memory, true);
});
Run("resolves PoE2 1.0 controller large map and minimap with an empty child 0", memory =>
{
    memory.SetControllerLayout();
    memory.MiniMap.UiElementBase.Flags = 0;
    memory.LargeMap.Zoom = memory.MiniMap.Zoom = 0.5f;
    ExpectGameUiResolved(memory, true);
    memory.MiniMap.UiElementBase.Flags = 0x800;
    memory.LargeMap.UiElementBase.Flags = 0;
    ExpectGameUiResolved(memory, true);
});
Run("keyboard to controller to keyboard with a transient missing HUD", memory =>
{
    ExpectGameUiResolved(memory, false);
    memory.SetControllerLayout();
    memory.MissingParent = true;
    Assert(!MapUiResolver.TryResolveFromGameUi(Memory.GameUiAddress, true,
        memory.Read, memory.Read, memory.Read, out var large, out var mini) &&
        large == IntPtr.Zero && mini == IntPtr.Zero, "Stale maps during mode switch.");
    memory.MissingParent = false;
    memory.LargeMap.UiElementBase.Self = memory.FirstChild = new IntPtr(0x60000);
    memory.MiniMap.UiElementBase.Self = memory.SecondChild = new IntPtr(0x70000);
    ExpectGameUiResolved(memory, true);
    memory.ControllerLayout = false;
    memory.LargeMap.UiElementBase.Self = memory.FirstChild = Memory.LargeAddress;
    memory.MiniMap.UiElementBase.Self = memory.SecondChild = Memory.MiniAddress;
    ExpectGameUiResolved(memory, false);
});
Run("does not reuse keyboard child indices in controller mode", memory =>
{
    Assert(!MapUiResolver.TryResolveFromGameUi(Memory.GameUiAddress, true,
        memory.Read, memory.Read, memory.Read, out var large, out var mini), "Accepted keyboard layout as controller.");
    Assert(large == IntPtr.Zero && mini == IntPtr.Zero, "Retained stale map addresses.");
});
Run("rejects a missing controller minimap", memory =>
{
    memory.SetControllerLayout();
    memory.Parent.ChildrensPtr.Last = Memory.VectorAddress + 16;
    Assert(!MapUiResolver.TryResolveFromGameUi(Memory.GameUiAddress, true,
        memory.Read, memory.Read, memory.Read, out _, out _), "Accepted incomplete controller pair.");
});
Run("rejects different viewport classes", memory =>
{
    memory.MiniMap.UiElementBase.Vtable = new IntPtr(0x98760);
    ExpectRejected(memory);
});
Run("rejects a null viewport class", memory =>
{
    memory.LargeMap.UiElementBase.Vtable = IntPtr.Zero;
    ExpectRejected(memory);
});
Run("resolves hidden viewports", memory =>
{
    memory.LargeMap.UiElementBase.Flags = 0;
    memory.MiniMap.UiElementBase.Flags = 0;
    ExpectResolved(memory);
});
Run("rejects a null parent without reading", memory =>
{
    ExpectRejected(memory, IntPtr.Zero);
    Assert(memory.ReadCount == 0, "Null parent caused a memory read.");
});
Run("rejects an unreadable parent", memory => { memory.MissingParent = true; ExpectRejected(memory); });
Run("rejects a stale parent", memory => { memory.Parent.Self = new IntPtr(1); ExpectRejected(memory); });
Run("rejects a null vector", memory => { memory.Parent.ChildrensPtr.First = IntPtr.Zero; ExpectRejected(memory); });
Run("rejects a reversed vector", memory =>
{
    memory.Parent.ChildrensPtr.Last = Memory.VectorAddress - 8;
    ExpectRejected(memory);
});
Run("rejects a partial vector entry", memory =>
{
    memory.Parent.ChildrensPtr.Last = Memory.VectorAddress + 17;
    memory.Parent.ChildrensPtr.End = Memory.VectorAddress + 24;
    ExpectRejected(memory);
});
Run("rejects fewer than two children", memory =>
{
    memory.Parent.ChildrensPtr.Last = Memory.VectorAddress + 8;
    ExpectRejected(memory);
});
Run("rejects a vector beyond capacity", memory =>
{
    memory.Parent.ChildrensPtr.End = Memory.VectorAddress + 8;
    ExpectRejected(memory);
});
Run("rejects an implausible child count before reading children", memory =>
{
    memory.Parent.ChildrensPtr.Last = Memory.VectorAddress + 1025 * 8;
    memory.Parent.ChildrensPtr.End = memory.Parent.ChildrensPtr.Last;
    ExpectRejected(memory);
    Assert(memory.ReadCount == 1, "Invalid vector caused child reads.");
});
Run("rejects an unreadable child pointer", memory => { memory.MissingPointer = true; ExpectRejected(memory); });
Run("rejects duplicate viewports", memory => { memory.SecondChild = Memory.LargeAddress; ExpectRejected(memory); });
Run("rejects a missing viewport", memory => { memory.SecondChild = IntPtr.Zero; ExpectRejected(memory); });
Run("rejects unreadable map data", memory => { memory.MissingMap = true; ExpectRejected(memory); });
Run("rejects a stale viewport", memory => { memory.LargeMap.UiElementBase.Self = new IntPtr(1); ExpectRejected(memory); });
Run("rejects a viewport from another UI tree", memory =>
{
    memory.MiniMap.UiElementBase.ParentPtr = new IntPtr(0x90000);
    ExpectRejected(memory);
});
foreach (var zoom in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, BitConverter.Int32BitsToSingle(7), 1e20f })
{
    Run($"rejects invalid zoom {zoom}", memory => { memory.MiniMap.Zoom = zoom; ExpectRejected(memory); });
}
Run("rejects a nonfinite pan", memory => { memory.LargeMap.Shift.Y = float.NaN; ExpectRejected(memory); });
Run("rejects a nonfinite default shift", memory => { memory.MiniMap.DefaultShift.X = float.PositiveInfinity; ExpectRejected(memory); });
Run("refreshes the pair when the UI is rebuilt", memory =>
{
    ExpectResolved(memory);
    memory.FirstChild = new IntPtr(0x60000);
    memory.SecondChild = new IntPtr(0x70000);
    memory.LargeMap.UiElementBase.Self = memory.FirstChild;
    memory.MiniMap.UiElementBase.Self = memory.SecondChild;
    ExpectResolved(memory);
    memory.MissingParent = true;
    ExpectRejected(memory);
    memory.MissingParent = false;
    ExpectResolved(memory);
});
foreach (var (host, index) in new[] { (21, 3), (22, 2) })
{
    Run($"controller Atlas menu {host}, tab {index}", _ =>
    {
        var tree = new AtlasMenu();
        tree.Add(tree.Root, 23, 5); // social menu
        var tabs = tree.Add(tree.Add(tree.Root, host, 6), 2, 20);
        var tab = tree.Add(tabs, index, 5);
        var world = tree.Map(tab, 0);
        Assert(tree.Resolve() == world, "Missed the controller Atlas.");
        tree.Elements[tab] = tree.Elements[tab] with { Flags = 0 };
        Assert(tree.Resolve() == 0, "Kept hidden tab or accepted social panel.");
        var replacement = tree.Map(tree.Add(tabs, 5, 5), 0);
        Assert(tree.Resolve() == replacement, "Failed to follow rebuilt tab.");
        tree.Elements[replacement] = tree.Elements[replacement] with { ParentPtr = world };
        Assert(tree.Resolve() == 0, "Accepted stale parent.");
        tree.Elements[replacement] = tree.Elements[replacement] with { Self = 0 };
        Assert(tree.Resolve() == 0, "Accepted stale address.");
    });
}
Run("validate direct world map and reject malformed vector", _ =>
{
    var tree = new AtlasMenu();
    var world = tree.Map(tree.Root, 23);
    Assert(tree.Resolve() == world, "Direct map not found.");
    tree.Elements[world] = tree.Elements[world] with { ChildrensPtr = default };
    Assert(tree.Resolve() == 0, "Accepted empty map.");
});
Console.WriteLine($"Passed {passed} map resolver regression checks.");

void Run(string name, Action<Memory> test)
{
    test(new Memory());
    passed++;
    Console.WriteLine($"PASS {name}");
}

static void ExpectResolved(Memory memory)
{
    Assert(MapUiResolver.TryResolve(Memory.ParentAddress, false, memory.Read, memory.Read, memory.Read,
        out var largeMap, out var miniMap), "Expected a valid map pair.");
    Assert(largeMap == memory.FirstChild && miniMap == memory.SecondChild, "Wrong map addresses.");
}

static void ExpectRejected(Memory memory, IntPtr? parent = null)
{
    Assert(!MapUiResolver.TryResolve(parent ?? Memory.ParentAddress, false, memory.Read, memory.Read, memory.Read,
        out var largeMap, out var miniMap), "Accepted an invalid map pair.");
    Assert(largeMap == IntPtr.Zero && miniMap == IntPtr.Zero, "Failure retained stale map addresses.");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectGameUiResolved(Memory memory, bool controllerMode)
{
    Assert(MapUiResolver.TryResolveFromGameUi(Memory.GameUiAddress, controllerMode,
        memory.Read, memory.Read, memory.Read, out var large, out var mini), "Expected mode-specific map pair.");
    Assert(large == memory.FirstChild && mini == memory.SecondChild, "Wrong viewport order.");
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

sealed class Memory
{
    public static readonly IntPtr ParentAddress = new(0x10000);
    public static readonly IntPtr VectorAddress = new(0x20000);
    public static readonly IntPtr LargeAddress = new(0x30000);
    public static readonly IntPtr MiniAddress = new(0x40000);
    public static readonly IntPtr GameUiAddress = new(0x80000);
    public static readonly IntPtr GameUiVector = new(0x90000);
    public bool ControllerLayout;
    private int controllerParentIndex;
    public IntPtr FirstChild = LargeAddress;
    public IntPtr SecondChild = MiniAddress;
    public bool MissingParent, MissingPointer, MissingMap;
    public int ReadCount;
    public UiElementBaseOffset Parent = new()
    {
        Self = ParentAddress,
        ChildrensPtr = new StdVector { First = VectorAddress, Last = VectorAddress + 16, End = VectorAddress + 16 }
    };
    public MapUiElementOffset LargeMap = CreateMap(LargeAddress);
    public MapUiElementOffset MiniMap = CreateMap(MiniAddress);

    public void SetControllerLayout(int index = 2)
    {
        controllerParentIndex = index;
        ControllerLayout = true;
        Parent.ChildrensPtr.Last = Parent.ChildrensPtr.End = VectorAddress + 24;
    }

    public bool Read<T>(IntPtr address, out T value) where T : unmanaged
    {
        ReadCount++;
        object? found = null;
        if (typeof(T) == typeof(UiElementBaseOffset) && address == ParentAddress && !MissingParent) found = Parent;
        if (typeof(T) == typeof(UiElementBaseOffset) && address == GameUiAddress)
            found = new UiElementBaseOffset
            {
                Self = GameUiAddress,
                ChildrensPtr = new StdVector { First = GameUiVector, Last = GameUiVector + 7*8, End = GameUiVector + 7*8 }
            };
        if (typeof(T) == typeof(IntPtr) && !MissingPointer)
        {
            if (address >= GameUiVector && address < GameUiVector + 7*8)
                found = address == GameUiVector + (ControllerLayout ? controllerParentIndex : 6)*8
                    ? ParentAddress : IntPtr.Zero;
            var firstMapOffset = ControllerLayout ? 8 : 0;
            if (ControllerLayout && address == VectorAddress) found = new IntPtr(0xA0000);
            if (address == VectorAddress + firstMapOffset) found = FirstChild;
            if (address == VectorAddress + firstMapOffset + 8) found = SecondChild;
        }
        if (typeof(T) == typeof(MapUiElementOffset) && !MissingMap)
        {
            if (address == FirstChild) found = LargeMap;
            if (address == SecondChild) found = MiniMap;
        }
        value = found is T result ? result : default;
        return found is T;
    }

    private static MapUiElementOffset CreateMap(IntPtr address) => new()
    {
        UiElementBase = new UiElementBaseOffset { Vtable = new IntPtr(0x50000), Self = address, ParentPtr = ParentAddress, Flags = 0x800 },
        Zoom = 0.75f,
        DefaultShift = new StdTuple2D<float>(0, -20)
    };
}
