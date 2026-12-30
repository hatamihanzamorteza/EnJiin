#!/usr/bin/env bash
# The packaged-GUI smoke test (ADR 0018): launch the REAL packed
# AppImage on a real (virtual) display with a clean profile and prove
# the app a user would get actually starts - the check whose absence
# let a nightly ship that crashed before any window appeared.
#
# Usage:
#   scripts/smoke/linux.sh <package-dir>
#
# The directory must contain the vpk output (an EnJiin-*.AppImage).
# Asserts, in order:
#   1. the AppImage bundles the product icon (.DirIcon),
#   2. a top-level window with the product title appears within 30 s,
#   3. a clean profile opens the first-run wizard,
#   4. the wizard is driven to the Components step (step 3 of 5) with
#      the keyboard, and the window title proves the arrival; the
#      screenshot of the step is saved,
#   5. the process is still alive 15 s later,
#   6. no crash report was written,
#   7. a screenshot lands in smoke-output/screenshot-linux.png,
#   8. closing the wizard exits the process cleanly (exit code 0),
#   9. the installed CLI's `components scan` reports the signed
#      embedded catalog and the searched locations - the proof the
#      packed app embeds a verified baseline catalog (ADR 0020), and
#      the command an owner runs on any PC to share a scan report.
# Needs: xvfb, openbox, xdotool, wmctrl, imagemagick.
set -euo pipefail

package_dir="${1:?usage: scripts/smoke/linux.sh <package-dir>}"
output_dir="smoke-output"
state_root="$PWD/$output_dir/state"
home_root="$PWD/$output_dir/home"
mkdir -p "$output_dir" "$state_root" "$home_root"

say() { echo "[smoke] $1"; }
fail() { echo "::error::$1"; exit 1; }

appimage="$(find "$package_dir" -maxdepth 1 -name '*.AppImage' | head -1)"
[ -n "$appimage" ] || fail "no AppImage found in $package_dir"
chmod +x "$appimage"
appimage="$(realpath "$appimage")"
say "packed app: $(basename "$appimage")"

# 1. The bundled icon: .DirIcon is what the desktop entry and file
#    managers show; vpk writes it (and the hicolor copy) from --icon.
#    The AppImage's own runtime extracts it - unsquashfs cannot read
#    inside an AppImage directly (the squashfs starts at an offset).
extract_dir="$output_dir/appdir"
mkdir -p "$extract_dir"
(cd "$extract_dir" && "$appimage" --appimage-extract '.DirIcon' >/dev/null 2>&1)
[ -f "$extract_dir/squashfs-root/.DirIcon" ] || {
    rm -rf "$extract_dir"
    fail "the AppImage does not bundle .DirIcon (the desktop entry would have no logo)"
}
(cd "$extract_dir" && "$appimage" --appimage-extract '*.desktop' >/dev/null 2>&1)
desktop="$(find "$extract_dir/squashfs-root" -maxdepth 1 -name '*.desktop' | head -1)"
[ -n "$desktop" ] || fail "the AppImage does not bundle a desktop entry"
grep -q '^Icon=EnJiin' "$desktop" || fail "the desktop entry does not reference the product icon"
rm -rf "$extract_dir"
say "the AppImage bundles the product icon (DirIcon + desktop entry)"

# A clean, isolated profile: the state root the app resolves is the one
# this script controls, and HOME keeps the runner's desktop clean.
export ENJIIN_STATE_ROOT="$state_root"
export HOME="$home_root"
export XDG_DATA_HOME="$home_root/.local/share"
export XDG_CONFIG_HOME="$home_root/.config"
export XDG_CACHE_HOME="$home_root/.cache"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"

ENJIIN_APP="$appimage" STATE_ROOT="$state_root" OUTPUT_DIR="$output_dir" \
xvfb-run -a -s "-screen 0 1280x800x24" bash <<'INNER'

set -euo pipefail
app="$ENJIIN_APP"
state="$STATE_ROOT"
output="$OUTPUT_DIR"

say() { echo "[smoke] $1"; }
fail() { echo "::error::$1"; exit 1; }

openbox >/dev/null 2>&1 &
sleep 2

# The real packaged app, launched the way a user launches it. The
# extraction fallback avoids needing FUSE on the runner.
"$app" --appimage-extract-and-run >/dev/null 2>&1 &
app_pid=$!

# 2. A top-level window with the product title within 30 s.
window=""
deadline=$(( $(date +%s) + 30 ))
while [ "$(date +%s)" -lt "$deadline" ]; do
    window="$(xdotool search --onlyvisible --name 'EnJiin' 2>/dev/null | head -1 || true)"
    [ -n "$window" ] && break
    kill -0 "$app_pid" 2>/dev/null || fail "the process died before any window appeared"
    sleep 0.5
done
[ -n "$window" ] || fail "no window titled EnJiin appeared within 30 s"
say "a window is up (title: $(xdotool getwindowname "$window"))"

# 3. A clean profile opens the first-run wizard (never silent defaults).
wizard=""
deadline=$(( $(date +%s) + 45 ))
while [ "$(date +%s)" -lt "$deadline" ]; do
    wizard="$(xdotool search --onlyvisible --name 'Set up EnJiin' 2>/dev/null | head -1 || true)"
    [ -n "$wizard" ] && break
    kill -0 "$app_pid" 2>/dev/null || fail "the process died before the wizard appeared"
    sleep 0.5
done
[ -n "$wizard" ] || fail "the first-run wizard did not appear on the clean profile"
say "the first-run wizard is up"

# 4. Drive the wizard to the Components step (step 3 of 5) with the
#    keyboard (Alt+Right, the documented navigation), the way a user
#    who cannot use a mouse moves through setup. The window must be
#    activated and focused first - a synthetic key to an unfocused
#    window is dropped. The window title names the current step, so
#    the arrival is asserted from outside the process; the screenshot
#    below is the human evidence.
xdotool windowactivate --sync "$wizard" >/dev/null 2>&1 || true
xdotool windowfocus --sync "$wizard" >/dev/null 2>&1 || true
sleep 1
xdotool key --clearmodifiers alt+Right
deadline=$(( $(date +%s) + 20 ))
while [ "$(date +%s)" -lt "$deadline" ]; do
    xdotool getwindowname "$wizard" 2>/dev/null | grep -q 'Storage locations' && break
    sleep 0.5
done
xdotool getwindowname "$wizard" | grep -q 'Storage locations' \
    || fail "the wizard never reached the Storage step (title: $(xdotool getwindowname "$wizard"))"
say "the storage step is up"

xdotool windowfocus --sync "$wizard" >/dev/null 2>&1 || true
xdotool key --clearmodifiers alt+Right
deadline=$(( $(date +%s) + 30 ))
while [ "$(date +%s)" -lt "$deadline" ]; do
    xdotool getwindowname "$wizard" 2>/dev/null | grep -q 'Components' && break
    kill -0 "$app_pid" 2>/dev/null || fail "the process died while driving the wizard"
    sleep 0.5
done
xdotool getwindowname "$wizard" | grep -q 'Components' \
    || fail "the wizard never reached the Components step (title: $(xdotool getwindowname "$wizard"))"
say "the Components step is up (title: $(xdotool getwindowname "$wizard"))"

# The step's scan runs on entry; give it a moment, then keep the
# screenshot as the artifact that shows the populated scan list and the
# download offer a human user sees.
sleep 5
import -window root "$output/screenshot-components-linux.png" || true
[ -s "$output/screenshot-components-linux.png" ] || fail "no Components screenshot was written"
say "components screenshot: $output/screenshot-components-linux.png"

# 5. Still alive 15 s later (a crash-at-activation would not be).
sleep 15
kill -0 "$app_pid" 2>/dev/null || fail "the process exited while the wizard was showing"
say "the app is alive 15 s into the wizard"

# 6. No crash report was written anywhere in the state root.
if compgen -G "$state/crash-reports/*.txt" >/dev/null; then
    echo "::error::a crash report was written during the smoke run:"
    cat "$state"/crash-reports/*.txt >&2 || true
    exit 1
fi
say "no crash reports"

# 7. The screenshot a human can check later.
import -window root "$output/screenshot-linux.png" || true
[ -s "$output/screenshot-linux.png" ] || fail "no screenshot was written"
say "screenshot: $output/screenshot-linux.png"

# 8. Graceful close: closing the wizard window ends the process
#    cleanly (exit code 0), exactly like a user canceling setup.
wmctrl -i -c "$wizard"
deadline=$(( $(date +%s) + 20 ))
while kill -0 "$app_pid" 2>/dev/null && [ "$(date +%s)" -lt "$deadline" ]; do
    sleep 0.5
done
if kill -0 "$app_pid" 2>/dev/null; then
    kill -TERM "$app_pid" 2>/dev/null || true
    fail "the process did not exit after the wizard window was closed"
fi
wait "$app_pid"
say "the app exited cleanly"

# 9. The installed package's embedded catalog verifies (ADR 0020): the
#    CLI prints the catalog this build uses - it must be the signed
#    embedded baseline - and the same searched locations the wizard's
#    Components step shows. The exit code is 1 on a machine without a
#    usable PostgreSQL, which is not a failure of this check.
scan_output="$($app --appimage-extract-and-run components scan 2>&1 || true)"
echo "$scan_output"
echo "$scan_output" | grep -q 'Catalog: .*signed: True' \
    || fail "the installed app does not use a signed embedded catalog"
echo "$scan_output" | grep -Eq '[0-9]+ location' \
    || fail "the CLI scan reports no searched locations"
say "the installed package's embedded catalog verifies (signed baseline)"
say 'PASS: the packaged Linux app starts, offers a working Components step, and closes cleanly'

INNER
