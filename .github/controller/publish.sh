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

HideoutTracker works independently of Atlas2 and RecruitTracker. Open Hideouts on the Atlas, star or search rewards, expand a reward and click a player to show a single route. Close the list to clear it. Pan to discover more regions. Unloaded locations stay listed for this character during the session and cannot be routed until reloaded.

Includes [RecruitTracker 1.0.2](https://github.com/APXEOLOG/GameHelper2-RecruitTracker) by APXEOLOG (MIT) with Simplified and Traditional Chinese translations. Enable RecruitTracker and open the Atlas in controller or keyboard mode. Use the mouse for window controls.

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
