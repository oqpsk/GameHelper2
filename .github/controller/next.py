"""Select the oldest pending stable release, starting with the port's baseline."""
import json
import os
import re
import subprocess
from pathlib import Path

UPSTREAM = "Gordin/GameHelper2"
FORK = "oqpsk/GameHelper2"
START = "2026-12-17T10:52:13Z"
REVISIONS = {"v3.0.8": 3, "v3.0.9": 2, "v3.0.12": 2, "v3.0.14": 2, "v3.1.0": 8, "v3.1.1": 6}


def release_tag(tag):
    revision = REVISIONS.get(tag, 1)
    return f"{tag}-controller" + (f"-r{revision}" if revision > 1 else "")


def releases(repo):
    pages = subprocess.check_output([
        "gh", "api", "--paginate", "--slurp", f"repos/{repo}/releases?per_page=100"
    ])
    return [item for page in json.loads(pages) for item in page]


def next_tag(upstream, local):
    published = {item["tag_name"] for item in local if not item["draft"]}
    for item in sorted(upstream, key=lambda r: (r["published_at"] or "", r["id"])):
        tag = item["tag_name"]
        if item["draft"] or item["prerelease"] or (item["published_at"] or "") < START:
            continue
        if tag == "latest" or release_tag(tag) in published:
            continue
        if not re.fullmatch(r"v?[0-9]+(?:\.[0-9]+){1,3}[a-zA-Z]?", tag):
            raise ValueError(f"Check upstream release tag format: {tag!r}")
        return tag
    return ""


if __name__ == "__main__":
    tag = next_tag(releases(UPSTREAM), releases(FORK))
    print(f"Next upstream release: {tag}" if tag else "All releases are up to date.")
    with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as output:
        print(f"tag={tag}", file=output)
        print(f"release_tag={release_tag(tag) if tag else ''}", file=output)
