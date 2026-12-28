// <copyright file="RecruitTrackerSettings.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace RecruitTracker
{
    using System.Numerics;
    using GameHelper.Plugin;

    /// <summary>
    ///     <see cref="RecruitTrackerCore" /> settings.
    /// </summary>
    public sealed class RecruitTrackerSettings : IPSettings
    {
        /// <summary>Show the window while the atlas is open.</summary>
        public bool ShowWindow = true;

        /// <summary>Show a small button on the atlas that opens and closes the window.</summary>
        public bool ShowButton = true;

        /// <summary>Write the soldier type on each outpost on the atlas.</summary>
        public bool ShowLabels = true;

        /// <summary>Only label outposts of starred types.</summary>
        public bool LabelStarredOnly = false;

        /// <summary>Leave completed outposts out of the window and the labels.</summary>
        public bool HideCompleted = true;

        /// <summary>Only show soldiers of the player's own faction.</summary>
        public bool MyFactionOnly = false;

        /// <summary>The player's faction, by name; empty to read it from the game.</summary>
        public string FactionOverride = string.Empty;

        /// <summary>Show outposts offering ordinary soldiers.</summary>
        public bool ShowBasic = true;

        /// <summary>Show outposts offering Veteran soldiers.</summary>
        public bool ShowVeteran = true;

        /// <summary>Show outposts offering Elite soldiers.</summary>
        public bool ShowElite = true;

        /// <summary>Colour of Veteran soldiers.</summary>
        public Vector4 VeteranColor = new(0.45f, 0.75f, 1f, 1f);

        /// <summary>Colour of Elite soldiers.</summary>
        public Vector4 EliteColor = new(1f, 0.5f, 0.25f, 1f);

        /// <summary>Leave out open outposts with no units to hire (a game bug, as of 1.0.0).</summary>
        public bool HideEmpty = true;

        /// <summary>Only list starred types in the window.</summary>
        public bool StarredOnly = false;

        /// <summary>Distance between the outpost's centre and the label, in pixels at 1440p.</summary>
        public int LabelOffsetY = 18;

        /// <summary>Colour of labels on starred types.</summary>
        public Vector4 StarColor = new(1f, 0.8f, 0.2f, 1f);

        public Vector4 RouteColor = new(0f, 1f, 1f, 1f);
        public int RouteWidth = 6;
        public int ScalePercent = 140;

        /// <summary>Starred soldiers, by displayed name.</summary>
        public HashSet<string> Starred = new(StringComparer.Ordinal);
    }
}
