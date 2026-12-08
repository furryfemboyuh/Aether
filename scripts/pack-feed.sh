#!/usr/bin/env bash
# Builds the client and writes an update feed (manifest.json + files/) for it.
# Usage: scripts/pack-feed.sh [VERSION] [OUT_DIR] [CHANGELOG_FILE]
#   VERSION defaults to the <Version> in Directory.Build.props, OUT_DIR to ./feed.
# Set FEED_BASE_URL to make the manifest point at absolute download addresses
# (scripts/release.sh does, so each manifest names the files of its own GitHub release).
# Host OUT_DIR anywhere static (GitHub Pages, a release, S3) and put the manifest URL in
# the launcher's Settings, or leave it beside the launcher as the bundled feed.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
version="${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")}"
out="${2:-$root/feed}"
notes="${3:-$root/CHANGELOG.md}"
base="${FEED_BASE_URL:-files}"; base="${base%/}"

dotnet build "$root/src/Aether.Plugin" -c Release -v q --nologo -p:Version="$version"
bin="$root/src/Aether.Plugin/bin/Release/netstandard2.1"
rm -rf "$out/files"; mkdir -p "$out/files"
files=(Aether.Plugin.dll Aether.Client.dll Aether.Runtime.dll Aether.Shared.dll)
for f in "${files[@]}"; do cp "$bin/$f" "$out/files/$f"; done

json_escape() { python3 -c 'import json,sys; print(json.dumps(sys.stdin.read()))'; }
changelog='""'; [ -f "$notes" ] && changelog="$(json_escape < "$notes")"

{
  echo '{'
  echo '  "launcher": { "version": "'"$version"'", "changelog": "", "files": [] },'
  echo '  "client": {'
  echo '    "version": "'"$version"'",'
  echo '    "minGameBuild": "",'
  echo '    "changelog": '"$changelog"','
  echo '    "files": ['
  n=${#files[@]}; i=0
  for f in "${files[@]}"; do
    i=$((i+1)); sep=','; [ "$i" -eq "$n" ] && sep=''
    echo '      { "path": "'"$f"'", "url": "'"$base/$f"'", "sha256": "'"$(sha256sum "$out/files/$f" | cut -d' ' -f1)"'", "size": '"$(stat -c %s "$out/files/$f")"' }'"$sep"
  done
  echo '    ]'
  echo '  }'
  echo '}'
} > "$out/manifest.json"
echo "Feed for client $version written to $out"
