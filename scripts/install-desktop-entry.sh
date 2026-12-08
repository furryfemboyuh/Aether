#!/usr/bin/env bash
# Adds AETHER to the desktop's application menu (Linux). Remove with: scripts/install-desktop-entry.sh --remove
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
entry="$apps/aether-launcher.desktop"
if [ "${1:-}" = "--remove" ]; then rm -f "$entry"; echo "Removed $entry"; exit 0; fi
mkdir -p "$apps"
cat > "$entry" <<ENTRY
[Desktop Entry]
Type=Application
Name=AETHER
GenericName=Gorilla Tag Client
Comment=Install, update and launch the AETHER client for Gorilla Tag
Exec="$root/scripts/run-launcher.sh"
Icon=$root/assets/aether.svg
Terminal=false
Categories=Game;
StartupWMClass=AetherLauncher
ENTRY
chmod +x "$entry"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$apps" || true
echo "Added AETHER to the application menu ($entry)"
