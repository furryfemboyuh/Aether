#!/usr/bin/env bash
# Builds the client, copies it into the Unity sandbox project, builds the sandbox player
# and (with --shots DIR) renders the menu states to PNG files.
# Usage: scripts/sandbox.sh [--shots DIR] [--run]
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
unity="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/6000.3.27f1/Editor/Unity}"
[ -x "$unity" ] || { echo "Unity editor not found at $unity (set UNITY_EDITOR)"; exit 1; }

dotnet build "$root/src/Aether.Client" -c Release -v q --nologo
out="$root/src/Aether.Client/bin/Release/netstandard2.1"
mkdir -p "$root/Sandbox/Assets/Plugins/Aether"
cp "$out/Aether.Client.dll" "$out/Aether.Runtime.dll" "$out/Aether.Shared.dll" "$root/Sandbox/Assets/Plugins/Aether/"

# Unity's licensing client is a .NET app; without system ICU (e.g. NixOS) it only starts in invariant mode.
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT="${DOTNET_SYSTEM_GLOBALIZATION_INVARIANT:-1}"
cd "$root/Sandbox"
if [ ! -d "Assets/TextMesh Pro" ]; then
  "$unity" -batchmode -projectPath . -executeMethod SandboxBuild.ImportTmp -logFile Logs/import.log
  [ -d "Assets/TextMesh Pro" ] || { echo "TextMeshPro resources were not imported; see Sandbox/Logs/import.log"; exit 1; }
fi
"$unity" -batchmode -quit -projectPath . -executeMethod SandboxBuild.Build -logFile Logs/build.log
echo "Sandbox built: $root/Sandbox/Build/AetherSandbox.x86_64"

home="$root/Sandbox/Build/aether-home"
while [ $# -gt 0 ]; do
  case "$1" in
    --shots) shift; rm -rf "$home"; AETHER_HOME="$home" ./Build/AetherSandbox.x86_64 -batchmode -shots "$1" -logFile "$root/Sandbox/Logs/player.log" || { echo "Sandbox reported errors; see Sandbox/Logs/player.log and $1/result.txt"; exit 1; } ;;
    --run) AETHER_HOME="$home" ./Build/AetherSandbox.x86_64 -logFile "$root/Sandbox/Logs/player.log" ;;
  esac
  shift
done
