#!/usr/bin/env bash
# Packs the client feed and publishes the launcher as a self-contained single file for
# Windows and Linux into ./publish/<rid>/ (launcher + bundled feed).
# Usage: scripts/publish.sh [VERSION]
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
version="${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")}"
"$root/scripts/pack-feed.sh" "$version"
for rid in win-x64 linux-x64; do
  dotnet publish "$root/src/Aether.Launcher" -c Release -r "$rid" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none \
    -p:Version="$version" -o "$root/publish/$rid" -v q --nologo
  echo "Published $rid -> $root/publish/$rid"
done
