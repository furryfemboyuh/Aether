#!/usr/bin/env bash
# Runs the launcher from source. On NixOS the X11/font libraries Avalonia loads are not on
# the default library path, so they are looked up in the Nix store first.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
[ -f "$root/feed/manifest.json" ] || "$root/scripts/pack-feed.sh"
dotnet build "$root/src/Aether.Launcher" -v q --nologo
if [ -d /nix/store ]; then
  # The store can hold 32-bit builds of the same library (Steam, Wine); only a 64-bit one will load.
  # Newest version first, so the library matches the system's current config files.
  is64() { [ "$(od -An -tu1 -j4 -N1 "$1" 2>/dev/null | tr -d ' ')" = "2" ]; }
  for lib in libX11.so.6 libICE.so.6 libSM.so.6 libfontconfig.so.1 libXi.so.6 libXcursor.so.1 libXrandr.so.2 libXext.so.6 libGL.so.1 libXrender.so.1; do
    while IFS= read -r found; do
      if is64 "$found"; then LD_LIBRARY_PATH="$(dirname "$found"):${LD_LIBRARY_PATH:-}"; break; fi
    done < <(find /nix/store -maxdepth 3 -name "$lib" 2>/dev/null | awk -F/ '{n=$4; sub(/^[^-]*-/,"",n); print n"\t"$0}' | sort -V -r | cut -f2)
  done
  export LD_LIBRARY_PATH
fi
exec dotnet "$root/src/Aether.Launcher/bin/Debug/net8.0/AetherLauncher.dll" "$@"
