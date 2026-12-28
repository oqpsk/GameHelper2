# GameHelper2 · Controller

[Download the latest Windows x64 ZIP](https://github.com/oqpsk/GameHelper2/releases/latest/download/GameHelper2-Controller-win-x64.zip) · [Releases](https://github.com/oqpsk/GameHelper2/releases) · [Build history](https://github.com/oqpsk/GameHelper2/actions/workflows/controller.yml)

Unofficial controller builds based on [Gordin/GameHelper2](https://github.com/Gordin/GameHelper2). Extract to a new folder and start `GameHelper/Launcher.exe`. Install the .NET 10 Desktop Runtime for Windows x64 if needed. The ZIP contains no personal settings. Use the adjacent SHA256 file to verify the download.

Radar, the large map and minimap resolver, and their tests follow the upstream tag unchanged. The controller fix from [PR #10](https://github.com/Gordin/GameHelper2/pull/10) landed upstream in 3.0.13. Version 3.1.0 also handles moved HUD layers. The fork tests controller Atlas tabs separately in [ControllerAtlas.Tests](../Tests/ControllerAtlas.Tests).

**Updating this build** — Use the ZIP link above. The in-app GameHelper updater introduced in 3.1.0 installs official Gordin releases. Keep automatic GameHelper downloads off to retain the fork's custom features. Plugin updates are separate.

The Conquerors planner also reads selected endgame encounters on the world map with a controller or keyboard and mouse. Select the encounter, then open the army panel. The planner checks the enemy power against the displayed total before suggesting a formation. If the common Chinese font range lacks characters in a name, it loads the full Chinese range for the session without changing saved settings.

Conquerors defaults to **Edge tanks** for two defensive stacks on the same outer lane. Choose Auto, Left or Right and adjust counts in game. Select **Balanced** for an extra power budget or **Maximum** for unrestricted combat scoring. Ranged and thrown troops stay in the back unless the entry threshold requires more. See the [planner guide](../Plugins/Conquerors/README.md#strategy).

## Player hideout rewards

HideoutTracker works independently of Atlas2 and RecruitTracker. Open Hideouts on the Atlas, star or search rewards, expand a reward and click a player to show a single route. Close the list to clear it. Pan to discover more regions. Unloaded locations stay listed for this character during the session and cannot be routed until reloaded. Both input modes use the mouse for list controls. Only favorite reward IDs are saved to disk.

## Recruitment outposts

Enable **RecruitTracker** in Plugins and open the Atlas with either input mode. The **Recruits** button, filters, favourites and route selection use the mouse. The overlay follows GameHelper's language. Soldier names follow the game. When the common Chinese range is selected, enabling RecruitTracker loads the full Chinese range for the session without changing settings.

The ZIP bundles [APXEOLOG's RecruitTracker 1.0.2](https://github.com/APXEOLOG/GameHelper2-RecruitTracker/releases/tag/v1.0.2) under its MIT license. Its DLL and update manifest are unchanged. This build adds zh-CN and zh-Hant language files. Updating the plugin separately may replace these files.

## Release workflow

At minute 17 each hour, the workflow checks for stable upstream releases starting at v3.0.8. It skips the rolling `latest` alias, prereleases, drafts and completed builds. Each run takes the oldest pending version. GitHub may delay scheduled runs or disable them after 60 days of repository inactivity. Use **Actions → Controller releases → Run workflow** on main to check immediately.

The Windows job merges the tag locally, builds the entire solution, runs the regression checks and packages the output. The Linux publisher repeats the merge and compares Git trees before pushing main and the version tag together. It uploads assets to a draft and marks it latest only after both uploads succeed.

If an upstream change conflicts, resolve the merge on main, retain the controller changes and rerun the workflow. A failed build leaves the previous download available. Failed draft uploads are retried on the next run. The original PR branch is separate.
