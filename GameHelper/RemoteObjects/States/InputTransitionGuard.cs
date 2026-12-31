// <copyright file="InputTransitionGuard.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.RemoteObjects.States
{
    /// <summary>Do not traverse a HUD while the client is rebuilding it in place.</summary>
    internal sealed class InputTransitionGuard
    {
        private const int SettleMilliseconds = 400;
        private const int MinimumSamples = 3;
        private (byte Mode, nint Hud, nint Root) candidate;
        private long since;
        private int samples;

        internal bool Ready { get; private set; }

        internal void Reset()
        {
            this.candidate = default;
            this.samples = 0;
            this.Ready = false;
        }

        internal bool Observe(byte mode, nint hud, nint root, long now)
        {
            if (mode > 1 || hud == 0 || root == 0)
            {
                this.Reset();
                return false;
            }

            if (this.candidate != (mode, hud, root))
            {
                this.candidate = (mode, hud, root);
                this.since = now;
                this.samples = 1;
                this.Ready = false;
                return false;
            }

            if (this.samples < MinimumSamples)
            {
                this.samples++;
            }

            this.Ready = this.samples >= MinimumSamples && now - this.since >= SettleMilliseconds;
            return this.Ready;
        }
    }
}
