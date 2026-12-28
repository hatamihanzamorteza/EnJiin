#!/usr/bin/env bash
# The packaged-GUI smoke test (ADR 0018), macOS edition -
# EXPERIMENTAL: this script runs on the weekly schedule and on demand,
# not on every pull request, until it has run green repeatedly.
#
# Usage:
#   scripts/smoke/macos.sh <package-dir>
#
# The directory must contain the vpk output (an EnJiin-*-Setup.pkg).
# Asserts, in order:
#   1. the .pkg installs into /Applications with a bundled icon,
#   2. the installed app launches with a clean profile,
#   3. a window of the process exists within 30 s,
#   4. the process is still alive 15 s later,
#   5. no crash report was written,
#   6. a screenshot lands in smoke-output/screenshot-macos.png,
#   7. quitting the app exits cleanly.
set -euo pipefail

package_dir="${1:?usage: scripts/smoke/macos.sh <package-dir>}"
output_dir="smoke-output"
state_root="$PWD/$output_dir/state"
mkdir -p "$output_dir" "$state_root"

say() { echo "[smoke] $1"; }
fail() { echo "::error::$1"; exit 1; }

pkg="$(find "$package_dir" -maxdepth 1 -name '*.pkg' | head -1)"
[ -n "$pkg" ] || fail "no .pkg found in $package_dir"
say "packed installer: $(basename "$pkg")"

# 1. Install the .pkg the way an administrator would.
sudo installer -pkg "$pkg" -target /
app="/Applications/EnJiin.app"
[ -d "$app" ] || fail "the .pkg did not install $app"

icns="$(find "$app/Contents/Resources" -name '*.icns' 2>/dev/null | head -1)"
[ -n "$icns" ] || fail "the app bundle has no icon resource"
say "installed to $app (icon: $(basename "$icns"))"

# 2. Clean-profile launch: the binary inherits this environment.
export ENJIIN_STATE_ROOT="$state_root"
"$app/Contents/MacOS/EnJiin" >/dev/null 2>&1 &
app_pid=$!

window_count() {
    osascript -e 'tell application "System Events" to count of windows of (first application process whose name contains "EnJiin")' 2>/dev/null || echo 0
}

# 3. A window within 30 s.
deadline=$(( $(date +%s) + 30 ))
while [ "$(date +%s)" -lt "$deadline" ]; do
    if [ "$(window_count)" -ge 1 ]; then break; fi
    kill -0 "$app_pid" 2>/dev/null || fail "the process died before any window appeared"
    sleep 0.5
done
[ "$(window_count)" -ge 1 ] || fail "no EnJiin window appeared within 30 s"
say "a window is up"

# 4. Still alive 15 s later.
sleep 15
kill -0 "$app_pid" 2>/dev/null || fail "the process exited while showing"
say "the app is alive 15 s in"

# 5. No crash report.
if compgen -G "$state_root/crash-reports/*.txt" >/dev/null; then
    echo "::error::a crash report was written during the smoke run:"
    cat "$state_root"/crash-reports/*.txt >&2 || true
    exit 1
fi
say "no crash reports"

# 6. The screenshot.
screencapture -x "$output_dir/screenshot-macos.png" || true
[ -s "$output_dir/screenshot-macos.png" ] || fail "no screenshot was written"
say "screenshot: $output_dir/screenshot-macos.png"

# 7. Graceful quit.
osascript -e 'quit app "EnJiin"' >/dev/null 2>&1 || true
deadline=$(( $(date +%s) + 20 ))
while kill -0 "$app_pid" 2>/dev/null && [ "$(date +%s)" -lt "$deadline" ]; do
    sleep 0.5
done
if kill -0 "$app_pid" 2>/dev/null; then
    kill -TERM "$app_pid" 2>/dev/null || true
    fail "the process did not quit"
fi
say "the app quit"
say 'PASS: the installed macOS app starts, shows a window and quits cleanly'
