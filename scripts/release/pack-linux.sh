#!/usr/bin/env bash
# Packs the EnJiin Linux release from a published linux-x64 directory.
# Usage:
#   scripts/release/pack-linux.sh <version> <channel> <pack-dir> <output-dir> [icon] [release-notes]
#
# The same script runs in CI (release.yml / nightly.yml) and locally, so
# a maintainer reproduces the exact package.
set -euo pipefail

version="$1"
channel="$2"
pack_dir="$3"
output_dir="$4"
icon="${5:-src/GameStudio.Desktop/assets/enjiin-icon.png}"
notes_file="${6:-}"

if [ ! -d "$pack_dir" ]; then
    echo "ERROR: the publish directory '$pack_dir' does not exist. Run dotnet publish first." >&2
    exit 1
fi

mkdir -p "$output_dir"

notes_args=()
if [ -n "$notes_file" ] && [ -f "$notes_file" ]; then
    notes_args=(--releaseNotes "$notes_file")
fi

echo "Packing EnJiin $version for channel $channel from $pack_dir"
dotnet vpk pack \
    --packId EnJiin \
    --packVersion "$version" \
    --packTitle "EnJiin" \
    --packAuthors "hatamihanzamorteza" \
    --channel "$channel" \
    --packDir "$pack_dir" \
    --mainExe "EnJiin" \
    --icon "$icon" \
    --categories "Development" \
    --outputDir "$output_dir" \
    "${notes_args[@]+"${notes_args[@]}"}"
