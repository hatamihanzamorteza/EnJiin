#!/usr/bin/env bash
# Packs the EnJiin macOS release from a published osx directory.
# Usage:
#   scripts/release/pack-macos.sh <version> <channel> <pack-dir> <output-dir> [icon] [release-notes]
#
# The same script runs in CI on a macOS runner and locally, so a
# maintainer reproduces the exact package. Signing and notarization are
# driven by vpk's --signTemplate when macOS signing secrets exist; the
# caller passes the template through $MACOS_SIGN_TEMPLATE (optional).
set -euo pipefail

version="$1"
channel="$2"
pack_dir="$3"
output_dir="$4"
icon="${5:-src/GameStudio.Desktop/assets/enjiin-icon.icns}"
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

sign_args=()
if [ -n "${MACOS_SIGN_TEMPLATE:-}" ]; then
    sign_args=(--signTemplate "$MACOS_SIGN_TEMPLATE")
else
    echo "::notice::macOS package is unsigned (no MACOS_SIGN_TEMPLATE configured); labelled as a development build."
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
    --outputDir "$output_dir" \
    "${notes_args[@]+"${notes_args[@]}"}" \
    "${sign_args[@]+"${sign_args[@]}"}"
