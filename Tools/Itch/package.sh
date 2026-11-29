#!/usr/bin/env bash
# Zips the release builds for itch.io: Builds/Linux, Builds/Windows and Builds/WebGL become
# Builds/itch/GraveyardShift-<version>-linux.zip, -windows.zip and -web.zip, with the game's files at the zip's root
# (itch.io's HTML5 player needs index.html at the root of the web zip).
# Unity's "_BurstDebugInformation_DoNotShip" and "_BackUpThisFolder_ButDontShipItWithYourGame" folders stay out.
# Run from anywhere after Tools > Graveyard Shift > Build > Linux, Windows and WebGL.
# Name the platforms to zip only those (package.sh linux windows); with none, all three.
set -euo pipefail
cd "$(dirname "$0")/../.."
version=$(sed -n 's/^  bundleVersion: //p' ProjectSettings/ProjectSettings.asset)
mkdir -p Builds/itch
platforms=("$@")
[ ${#platforms[@]} -gt 0 ] || platforms=(linux windows web)
for platform in "${platforms[@]}"; do
    case $platform in
        linux) folder=Builds/Linux ;;
        windows) folder=Builds/Windows ;;
        web) folder=Builds/WebGL ;;
        *) echo "Unknown platform: $platform (linux, windows or web)" >&2; exit 2 ;;
    esac
    if [ ! -d "$folder" ]; then
        echo "Skipped $platform: $folder doesn't exist."
        continue
    fi
    zip="$PWD/Builds/itch/GraveyardShift-$version-$platform.zip"
    rm -f "$zip"
    (cd "$folder" && zip -r -q -9 "$zip" . -x '*_DoNotShip/*' '*_ButDontShipItWithYourGame/*')
    echo "Wrote $zip ($(du -h "$zip" | cut -f1))"
done
