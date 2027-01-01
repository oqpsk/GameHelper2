// <copyright file="AtlasRefresh.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.RemoteObjects.UiElement
{
    /// <summary>Limit full Atlas snapshots independently of UI frame rate. Camera samples stay live.</summary>
    internal sealed class AtlasRefresh
    {
        private nint panel;
        private int count;
        private long lastAttempt;

        internal void Reset() => this.panel = 0;

        internal bool Due(nint address, int children, long now)
        {
            if (address == 0 || children is <= 0 or > 30000)
            {
                this.Reset();
                return false;
            }

            // Changing counts while panning used to bypass the frame limit entirely.
            // Record attempts before scanning so an invalid child cannot trigger a retry storm.
            var interval = this.count != children ? 200 : children >= 4000 ? 800 : 350;
            if (this.panel == address && now - this.lastAttempt < interval) return false;
            this.panel = address;
            this.count = children;
            this.lastAttempt = now;
            return true;
        }
    }
}
