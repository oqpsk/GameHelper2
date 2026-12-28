// <copyright file="ControllerAtlasResolver.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.RemoteObjects.UiElement
{
    using System;
    using GameOffsets.Objects.UiElement;

    /// <summary>Finds the live controller world map without opening or traversing the Atlas nodes.</summary>
    internal static class ControllerAtlasResolver
    {
        internal delegate bool TryReadMemory<T>(IntPtr address, out T value) where T : unmanaged;

        internal static IntPtr FindWorldMap(
            IntPtr root,
            TryReadMemory<UiElementBaseOffset> readElement,
            TryReadMemory<IntPtr> readPointer)
        {
            if (root == IntPtr.Zero || !readElement(root, out var ui) || ui.Self != root)
                return IntPtr.Zero;

            // The host moves between 21 and 22 and the World Map tab between 2 and 3.
            // A separate tab can retain a hidden copy of the previous Atlas.
            for (var host = 19; host <= 24; host++)
            {
                if (!VisibleChild(ui, host, out var menu) || !VisibleChild(menu, 2, out var tabs) ||
                    Count(tabs) is < 10 or > 40) continue;

                for (var index = 0; index < Count(tabs); index++)
                {
                    if (VisibleChild(tabs, index, out var tab) &&
                        VisibleChild(tab, 0, out var world) && IsWorldMap(world))
                        return world.Self;
                }
            }

            // Older builds had a direct world map here. In 1.0 this can be the social menu.
            return VisibleChild(ui, 23, out var legacy) && IsWorldMap(legacy) ? legacy.Self : IntPtr.Zero;

            bool IsWorldMap(UiElementBaseOffset world) =>
                Count(world) is >= 16 and <= 48 &&
                VisibleChild(world, 0, out var acts) && Count(acts) is >= 7 and <= 16 &&
                Child(acts, 6, out _); // Atlas can be hidden while an act map is selected.

            bool VisibleChild(UiElementBaseOffset parent, int index, out UiElementBaseOffset child) =>
                Child(parent, index, out child) && UiElementBaseFuncs.IsVisibleChecker(child.Flags);

            bool Child(UiElementBaseOffset parent, int index, out UiElementBaseOffset child)
            {
                child = default;
                return index < Count(parent) &&
                    readPointer(parent.ChildrensPtr.First + index * IntPtr.Size, out var address) &&
                    address != IntPtr.Zero && readElement(address, out child) &&
                    child.Self == address && child.ParentPtr == parent.Self;
            }
        }

        private static int Count(UiElementBaseOffset element)
        {
            var vector = element.ChildrensPtr;
            long first = vector.First.ToInt64(), last = vector.Last.ToInt64();
            if (first <= 0 || last < first || last > vector.End.ToInt64() ||
                last - first > 256 * IntPtr.Size || (last - first) % IntPtr.Size != 0) return 0;
            return (int)((last - first) / IntPtr.Size);
        }
    }
}
