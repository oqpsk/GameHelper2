# GameHelper2 · Controller

[Download the latest Windows x64 ZIP](https://github.com/oqpsk/GameHelper2/releases/latest/download/GameHelper2-Controller-win-x64.zip) · [Releases](https://github.com/oqpsk/GameHelper2/releases) · [Build history](https://github.com/oqpsk/GameHelper2/actions/workflows/controller.yml)

Unofficial controller builds based on [Gordin/GameHelper2](https://github.com/Gordin/GameHelper2). Extract to a new folder and start `GameHelper/Launcher.exe`. Install the .NET 10 Desktop Runtime for Windows x64 if needed. The ZIP contains no personal settings. Use the adjacent SHA256 file to verify the download.

Radar, the large map and minimap resolver, and their tests follow the upstream tag unchanged. The controller fix from [PR #10](https://github.com/Gordin/GameHelper2/pull/10) landed upstream in 3.0.13. Version 3.1.0 also handles moved HUD layers. The fork tests controller Atlas tabs separately in [ControllerAtlas.Tests](../Tests/ControllerAtlas.Tests).

**Updating this build** — Use the ZIP link above. The in-app GameHelper updater introduced in 3.1.0 installs official Gordin releases. Keep automatic GameHelper downloads off to retain the fork's custom features. Plugin updates are separate.

The Conquerors planner also reads selected endgame encounters on the world map with a controller or keyboard and mouse. Select the encounter, then open the army panel. The planner checks the enemy power against the displayed total before suggesting a formation. If the common Chinese font range lacks characters in a name, it loads the full Chinese range for the session without changing saved settings.

Conquerors defaults to **Edge tanks** for two defensive stacks on the same outer lane. Choose Auto, Left or Right and adjust counts in game. Select **Balanced** for an extra power budget or **Maximum** for unrestricted combat scoring. Ranged and thrown troops stay in the back unless the entry threshold requires more. See the [planner guide](../Plugins/Conquerors/README.md#strategy).

## Player hideout rewards

**Input switching** — Restart GameHelper after updating the host. During a keyboard/controller change, GameHelper drops stale UI references and pauses plugin drawing until the new layout stays consistent for at least 400 ms and three samples. Local diagnostics in logs/plugins.log record HUD pauses and resumptions. This protects the overlay during transitions. Client crashes can have other causes.

**Atlas performance** — Update the host and RecruitTracker together, then restart GameHelper. Atlas widget parents now live for a single frame and stay out of the gameplay refresh loop. Full scans are limited during rapid pans. The overview, route history and rewards remain saved. This reduces overlay work. The game can also lose frames with GameHelper closed.

**Atlas navigation** — Select a recruitment outpost or a linked hideout to share one destination between the two trackers and AtlasMinimap. A diamond on the overview marks the destination. Its distance is straight-line grid distance from your map, independent of the number of maps to clear. If your map is unknown, coordinates replace distance. Select again to clear. Both trackers also work independently. Off-screen guidance follows a calibrated grid projection and switches to the exact widget near the destination.

RecruitTracker and HideoutTracker remember roads, hop counts and rewards per character under LocalAppData/GameHelper2. A plain number counts maps to clear from an available map. A tilde marks a saved estimate, including ~0 for a previously open location. Estimates sort alongside live results. Older outpost caches keep their locations and learn missing distances as routes load. Recruitment stock still requires a loaded outpost. During fast pans, incomplete updates keep the list visible and retry automatically.

AtlasMinimap shows a terrain overview in the lower left. After a reload, your map marker can return independently of viewport calibration. A gold circle indicates an approximate location while the overlay finds enough fresh landmarks for the gold frame. Only the calibrated orientation is reused across reloads for the same character in this session. It rejects distorted startup frames and corrects a stale projection after three consistent Atlas snapshots, without resetting the terrain cache. Loaded regions include inaccessible maps, with an optional dark fog fringe. Colors approximate biomes from the Atlas grid. The gold frame follows your screen, with corner brackets for tiny views. Cyan marks your map, or a grey diamond marks the starting view. Terrain and fog are cached locally per character in LocalAppData/GameHelper2/AtlasMinimap across Atlas sessions, restarts and upgrades. New areas are added as they load. Open AtlasMinimap settings to check the saved cell count or clear the current character cache. Player and viewport positions are always live. Existing position and scale settings are preserved.

HideoutTracker remembers player hideouts and their rewards while the Atlas is open, even with the list collapsed. Confirmed changes refresh entries and completed or replaced hideouts disappear. Guide lines require a known route and pause in fog. A selected destination stays pinned when its region unloads. Click a connected player for a direct line to the hideout. If the marker is missing or off screen, the line starts at screen center. Both trackers add directional arrows along visible lines. Use the minus and plus buttons in either window for independent 80–250% scaling (default 140%). Both input modes use the mouse for list controls.

## Recruitment outposts

Enable **RecruitTracker** in Plugins and open the Atlas with either input mode. The **Recruits** button, filters, favourites and route selection use the mouse. The overlay follows GameHelper's language. Soldier names follow the game. When the common Chinese range is selected, enabling RecruitTracker loads the full Chinese range for the session without changing settings.

This build includes a customized [RecruitTracker 1.0.2](https://github.com/APXEOLOG/GameHelper2-RecruitTracker/tree/v1.0.2) by APXEOLOG (MIT). Both trackers ship with this fork and update with its ZIP. Each has independent route color and line width controls under Plugins. RecruitTracker defaults to cyan and HideoutTracker to pink with dark outlines.

## Release workflow

At minute 17 each hour, the workflow checks for stable upstream releases starting at v3.0.8. It skips the rolling `latest` alias, prereleases, drafts and completed builds. Each run takes the oldest pending version. GitHub may delay scheduled runs or disable them after 60 days of repository inactivity. Use **Actions → Controller releases → Run workflow** on main to check immediately.

The Windows job merges the tag locally, builds the entire solution, runs the regression checks and packages the output. The Linux publisher repeats the merge and compares Git trees before pushing main and the version tag together. It uploads assets to a draft and marks it latest only after both uploads succeed.

If an upstream change conflicts, resolve the merge on main, retain the controller changes and rerun the workflow. A failed build leaves the previous download available. Failed draft uploads are retried on the next run. The original PR branch is separate.
