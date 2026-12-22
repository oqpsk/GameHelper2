#!/usr/bin/env bash
# Recreate the same candidate on the build and publishing runners.
set -euo pipefail
[[ "$TAG" =~ ^v?[0-9]+(\.[0-9]+){1,3}[a-zA-Z]?$ ]]
git fetch --no-tags https://github.com/Gordin/GameHelper2.git "refs/tags/$TAG"
upstream=$(git rev-parse 'FETCH_HEAD^{commit}')
[[ "$RELEASE_TAG" =~ ^"$TAG-controller"(-r[0-9]+)?$ ]]
ref="refs/tags/$RELEASE_TAG"
if git show-ref --verify --quiet "$ref"; then
    # A previous run pushed the tag but did not finish uploading the release.
    git merge-base --is-ancestor "$upstream" "$ref"
    git merge-base --is-ancestor "$ref" HEAD
    git checkout --detach "$ref"
elif ! git merge-base --is-ancestor "$upstream" HEAD; then
    git -c user.name=github-actions -c user.email=41898282+github-actions[bot]@users.noreply.github.com \
        merge --no-ff --no-commit "$upstream"
    # Never import executable CI changes or replace our regression tests.
    git diff --cached --exit-code HEAD -- .github Tests/MapUiResolver.Tests Tests/Conquerors.Tests Tests/Conquerors.Reader.Tests GameHelper/RemoteObjects/UiElement/MapUiResolver.cs
fi
git grep -q -F 'MapUiResolver.TryResolveFromGameUi(this.Address, true,' -- GameHelper/RemoteObjects/States/InGameStateObjects/ImportantUiElements.cs
echo "upstream=$upstream" >> "$GITHUB_OUTPUT"
echo "tree=$(git write-tree)" >> "$GITHUB_OUTPUT"
