#!/usr/bin/env bash
# Runs the launcher from source. On NixOS the X11/font libraries Avalonia loads are not on
# the default library path, so they are looked up in the Nix store first.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
[ -f "$root/feed/manifest.json" ] || "$root/scripts/pack-feed.sh"
dotnet build "$root/src/Aether.Launcher" -v q --nologo
if [ -d /nix/store ]; then
  for lib in libX11.so.6 libICE.so.6 libSM.so.6 libfontconfig.so.1 libXi.so.6 libXcursor.so.1 libXrandr.so.2 libXext.so.6 libGL.so.1 libXrender.so.1; do
    found="$(find /nix/store -maxdepth 3 -name "$lib" 2>/dev/null | head -1)"
    [ -n "$found" ] && LD_LIBRARY_PATH="$(dirname "$found"):${LD_LIBRARY_PATH:-}"
  done
  export LD_LIBRARY_PATH
fi
exec dotnet "$root/src/Aether.Launcher/bin/Debug/net8.0/AetherLauncher.dll" "$@"
