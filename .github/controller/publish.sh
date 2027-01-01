#!/usr/bin/env bash
set -euo pipefail
[[ "$EXPECTED_TREE" == "$(git write-tree)" && "$EXPECTED_UPSTREAM" == "$UPSTREAM_SHA" ]]
name=GameHelper2-Controller-win-x64.zip
cd controller-dist
sha256sum -c "$name.sha256"
cd ..
tag="$RELEASE_TAG"
if ! git show-ref --verify --quiet "refs/tags/$tag"; then
    if git rev-parse --verify -q MERGE_HEAD; then
        git -c user.name=github-actions -c user.email='41898282+github-actions[bot]@users.noreply.github.com' \
            commit -m "Merge GameHelper2 $TAG for the controller build"
    fi
    [[ "$(git rev-parse 'HEAD^{tree}')" == "$EXPECTED_TREE" ]]
    git tag "$tag" HEAD
    git push --atomic origin HEAD:refs/heads/main "refs/tags/$tag"
fi

# Keep partially uploaded releases in draft. A retry can safely replace draft assets.
if ! gh release view "$tag" --json isDraft --jq .isDraft > "$RUNNER_TEMP/draft-status"; then
    gh release create "$tag" --draft --verify-tag --title "GameHelper2 $tag (Windows x64)" \
        --notes "Unofficial controller build based on [Gordin/GameHelper2 $TAG](https://github.com/Gordin/GameHelper2/releases/tag/$TAG) ($UPSTREAM_SHA).

**Input switching** — Restart GameHelper after updating the host. During a keyboard/controller change, GameHelper drops stale UI references and pauses plugin drawing until the new layout stays consistent for at least 400 ms and three samples. Local diagnostics in logs/plugins.log record HUD pauses and resumptions. This protects the overlay during transitions. Client crashes can have other causes.

**Atlas performance** — Update the host and RecruitTracker together, then restart GameHelper. Atlas widget parents now live for a single frame and stay out of the gameplay refresh loop. Full scans are limited during rapid pans. The overview, route history and rewards remain saved. This reduces overlay work. The game can also lose frames with GameHelper closed.

**Atlas navigation** — Select a recruitment outpost or a linked hideout to share one destination between the two trackers and AtlasMinimap. A diamond on the overview marks the destination. Its distance is straight-line grid distance from your map, independent of the number of maps to clear. If your map is unknown, coordinates replace distance. Select again to clear. Both trackers also work independently. Off-screen guidance follows a calibrated grid projection and switches to the exact widget near the destination.

RecruitTracker and HideoutTracker remember roads, hop counts and rewards per character under LocalAppData/GameHelper2. A plain number counts maps to clear from an available map. A tilde marks a saved estimate, including ~0 for a previously open location. Estimates sort alongside live results. Older outpost caches keep their locations and learn missing distances as routes load. Recruitment stock still requires a loaded outpost. During fast pans, incomplete updates keep the list visible and retry automatically.

AtlasMinimap shows a terrain overview in the lower left. After a reload, your map marker can return independently of viewport calibration. A gold circle indicates an approximate location while the overlay finds enough fresh landmarks for the gold frame. Only the calibrated orientation is reused across reloads for the same character in this session. It rejects distorted startup frames and corrects a stale projection after three consistent Atlas snapshots, without resetting the terrain cache. Loaded regions include inaccessible maps, with an optional dark fog fringe. Colors approximate biomes from the Atlas grid. The gold frame follows your screen, with corner brackets for tiny views. Cyan marks your map, or a grey diamond marks the starting view. Terrain and fog are cached locally per character in LocalAppData/GameHelper2/AtlasMinimap across Atlas sessions, restarts and upgrades. New areas are added as they load. Open AtlasMinimap settings to check the saved cell count or clear the current character cache. Player and viewport positions are always live. Existing position and scale settings are preserved.

HideoutTracker remembers player hideouts and their rewards while the Atlas is open, even with the list collapsed. Confirmed changes refresh entries and completed or replaced hideouts disappear. Guide lines require a known route and pause in fog. A selected destination stays pinned when its region unloads. Click a connected player for a direct line to the hideout. If the marker is missing or off screen, the line starts at screen center. Both trackers add directional arrows along visible lines. Use the minus and plus buttons in either window for independent 80–250% scaling (default 140%). Both input modes use the mouse for list controls.

This build includes a customized [RecruitTracker 1.0.2](https://github.com/APXEOLOG/GameHelper2-RecruitTracker/tree/v1.0.2) by APXEOLOG (MIT). Both trackers ship with this fork and update with its ZIP. Each has independent route color and line width controls under Plugins. RecruitTracker defaults to cyan and HideoutTracker to pink with dark outlines.

Conquerors defaults to Edge tanks (Auto) on first launch after upgrading. Choose Auto, Left or Right to place two stacks in one outer lane at the lowest qualifying power. On controller or keyboard, select a battle on the world map and open your army to include reserves. Set the recommended counts in game.

Conquerors includes Shift (beta 2.1) with per-card counts, attrition estimates, siege slots and manual power correction. Minimum uses whole stacks. Balanced allows extra power, and Maximum prioritizes combat. Ranged stacks stay in back unless the entry requirement forces them forward.

Use this fork's latest ZIP for future upgrades. The in-app GameHelper updater targets the official Gordin release and can replace custom features.

Full Release build and synthetic map, Atlas and army tests passed. In-game behavior has not been verified for this release.
Extract the ZIP to a new folder and start GameHelper/Launcher.exe. Requires .NET 10 Desktop Runtime x64.

[Build log](https://github.com/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID)"
else
    [[ "$(cat "$RUNNER_TEMP/draft-status")" == true ]] || exit 0
fi
gh release upload "$tag" "controller-dist/$name" "controller-dist/$name.sha256" --clobber
gh release edit "$tag" --draft=false --latest
