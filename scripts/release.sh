#!/usr/bin/env bash
# Publishes the current version as a GitHub release that launchers update from.
# Usage: scripts/release.sh [--dry-run]
# Needs: gh logged in (gh auth login), a GitHub remote, <UpdateRepo> set in Directory.Build.props
# to that repository, and the version's commit pushed.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
prop() { sed -n "s:.*<$1>\(.*\)</$1>.*:\1:p" "$root/Directory.Build.props"; }
version="$(prop Version)"; repo="$(prop UpdateRepo)"; tag="v$version"
[ -n "$repo" ] || { echo "Set <UpdateRepo>owner/name</UpdateRepo> in Directory.Build.props first." >&2; exit 1; }

out="$root/feed-release"
FEED_BASE_URL="https://github.com/$repo/releases/download/$tag" "$root/scripts/pack-feed.sh" "$version" "$out"
# Notes for the release: this version's section of the changelog.
awk -v v="$version" '/^AETHER [0-9]/{on=($2==v); next} on' "$root/CHANGELOG.md" > "$out/notes.md"
[ -s "$out/notes.md" ] || echo "AETHER $version" > "$out/notes.md"

if [ "${1:-}" = "--dry-run" ]; then
  echo "Would publish $tag to $repo with:"; ls -1 "$out/manifest.json" "$out"/files/*; exit 0
fi
gh auth status >/dev/null 2>&1 || { echo "GitHub CLI is not logged in. Run: gh auth login" >&2; exit 1; }
gh release create "$tag" "$out/manifest.json" "$out"/files/* --repo "$repo" --title "AETHER $version" --notes-file "$out/notes.md" --latest
echo "Published https://github.com/$repo/releases/tag/$tag"
