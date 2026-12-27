#!/usr/bin/env bash
# The end-to-end update proof on Linux (experimental; ADR 0011).
#
# The same seven scenarios as scripts/e2e/windows.ps1, adapted to how
# EnJiin ships on Linux: the AppImage is both installer and
# application, so "install" is running it once. The Windows-only parts
# are reduced to their portable equivalents:
#
#   4. Discovery through PATH (the registry candidate exists only on
#      Windows); the pre-installed PostgreSQL is reused, nothing
#      downloaded, nothing modified.
#   6. The unattended first run (--first-run --accept-defaults) runs
#      the wizard's own view models headlessly against a fresh state:
#      the component downloads with the command line as the explicit
#      consent, the managed stub database starts, the migrations apply,
#      the bootstrap pointer is written and the completed first run is
#      recorded; a second run is a no-op that downloads nothing.
#   7. Removing the AppImage (the uninstall equivalent on Linux)
#      keeps the components, workspace and state.
#
# Requires sudo (the machine policy at /etc/enjiin/policy.json is the
# only feed seam) and takes about 15 minutes. Run from the repository
# root:
#
#   bash scripts/e2e/linux.sh
set -euo pipefail

REPO_ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
WORK_DIR="${E2E_WORK_DIR:-$(mktemp -d enjiin-e2e-XXXXXX)}"
PORT=8756
FEED_URL="http://127.0.0.1:${PORT}"
CATALOG_URL="${FEED_URL}/component-catalog.json"
APP_EXE=""
FEED_PROCESS=""
POLICY_FILE="/etc/enjiin/policy.json"
PUBLIC_KEY=""
PRIVATE_KEY_FILE=""

say() { echo "[e2e] $*"; }
die() { echo "[e2e] FAIL: $*" >&2; exit 1; }

feed_mark() {
    if [ -f "${WORK_DIR}/fakefeed.log" ]; then wc -l < "${WORK_DIR}/fakefeed.log"; else echo 0; fi
}

assert_feed_since() {
    local mark="$1" pattern="$2" expected="$3" what="$4"
    local count
    # grep exits 1 when it finds nothing, which is the expected outcome
    # for most callers; the trailing guard keeps pipefail from killing
    # the script on exactly that case.
    count=$(tail -n "+$((mark + 1))" "${WORK_DIR}/fakefeed.log" 2>/dev/null | grep -F "$pattern" | wc -l || true)
    count=$(echo "$count" | tr -d '[:space:]')
    if [ "$count" -ne "$expected" ]; then
        die "$what - expected $expected request(s) matching '$pattern' since mark $mark, saw $count"
    fi
    say "$what: $count request(s) as expected"
}

save_tree_hash() {
    local root="$1" name="$2"
    [ -d "$root" ] || die "nothing to hash under $root"
    ( cd "$root" && find . -type f -print0 | sort -z | xargs -0 sha256sum; \
      find . -type f -printf '%p|%T@\n' 2>/dev/null | sort ) > "${WORK_DIR}/${name}"
    echo "${WORK_DIR}/${name}"
}

assert_same_tree() {
    local before="$1" root="$2" what="$3"
    local after
    after=$(save_tree_hash "$root" "after-$(basename "$before")")
    if ! diff -q "$before" "$after" >/dev/null; then
        die "$what changed: $(diff "$before" "$after" | head -10)"
    fi
    say "$what: unchanged"
}

new_stub_postgres() {
    local version="$1" output="$2"
    say "building the stub PostgreSQL $version binaries"
    mkdir -p "${output}/pgsql/bin"
    # enjiin-stub-postgres is the name the e2e builds' detect rule looks
    # for, so the PostgreSQL pre-installed on the runners never matches.
    for tool in enjiin-stub-postgres initdb pg_ctl psql postgres; do
        dotnet publish "${REPO_ROOT}/scripts/e2e/stub-postgres/StubPostgres.csproj" \
            -c Release -r linux-x64 --self-contained false \
            -p:AssemblyName="$tool" -p:StubPostgresVersion="$version" \
            -o "${WORK_DIR}/stub/${tool}-${version}" >/dev/null
        cp "${WORK_DIR}/stub/${tool}-${version}/${tool}"* "${output}/pgsql/bin/"
    done
    rm -f "${output}/pgsql/bin/"*.pdb
    chmod +x "${output}/pgsql/bin/"*
    ( cd "$output" && zip -qr "${WORK_DIR}/feed/stub-postgres-${version}-linux-x64.zip" pgsql )
    pad_stub_zip "${WORK_DIR}/feed/stub-postgres-${version}-linux-x64.zip"
}

pad_stub_zip() {
    # Every stub version's artefact is padded to one fixed byte size: the
    # standing consent records the size the user approved, and a newer
    # minor must not exceed it.
    local zip_path="$1"
    if [ -z "${STUB_ZIP_BYTES:-}" ]; then
        local natural
        natural=$(stat -c %s "$zip_path")
        STUB_ZIP_BYTES=$(( (natural + 65535) / 65536 * 65536 ))
        say "stub archives padded to ${STUB_ZIP_BYTES} bytes"
    fi
    python3 "${REPO_ROOT}/scripts/e2e/pad-zip.py" "$zip_path" "$STUB_ZIP_BYTES" \
        || die "the stub archive $zip_path could not be padded"
}

new_sources_file() {
    local version="$1"
    cat > "${WORK_DIR}/sources-${version}.json" <<JSON
{
  "schemaVersion": 1,
  "sources": [
    {
      "id": "postgresql",
      "kind": "service",
      "version": "${version}",
      "licence": "PostgreSQL Licence (test stub for the end-to-end run)",
      "archiveType": "zip",
      "description": "Stub PostgreSQL tool set served by FakeFeed.",
      "artefacts": [
        {
          "runtimeId": "linux-x64",
          "url": "${FEED_URL}/stub-postgres-${version}-linux-x64.zip",
          "entryPoint": "pgsql/bin/enjiin-stub-postgres"
        }
      ]
    }
  ]
}
JSON
}

new_catalog() {
    local merged="${WORK_DIR}/feed/component-catalog.json"
    local first=true
    for version in "$@"; do
        new_sources_file "$version"
        dotnet run --project "${REPO_ROOT}/tools/GameStudio.CatalogBuilder" -- \
            --sources "${WORK_DIR}/sources-${version}.json" \
            --manifest "${REPO_ROOT}/src/GameStudio.Desktop/components.manifest.json" \
            --output "${WORK_DIR}/catalog-${version}.json" \
            --cache "${WORK_DIR}/catalog-cache"
        if [ "$first" = true ]; then
            cp "${WORK_DIR}/catalog-${version}.json" "$merged"
            first=false
        else
            # Merge the versions array of the same component entry.
            python3 - "$merged" "${WORK_DIR}/catalog-${version}.json" <<'PY'
import json, sys
merged_path, extra_path = sys.argv[1], sys.argv[2]
merged = json.load(open(merged_path))
extra = json.load(open(extra_path))
for component in merged["components"]:
    matching = [c for c in extra["components"] if c["id"] == component["id"]]
    for other in matching:
        component["versions"].extend(other["versions"])
json.dump(merged, open(merged_path, "w"), indent=2)
PY
        fi
    done
    dotnet run --project "${REPO_ROOT}/tools/GameStudio.CatalogSigner" -- \
        sign "$merged" "${merged}.sig" --key "$PRIVATE_KEY_FILE"
    say "catalog with PostgreSQL $* published to the feed"
}

new_throwaway_key() {
    say 'generating the throwaway catalog key'
    local output
    output=$(dotnet run --project "${REPO_ROOT}/tools/GameStudio.CatalogSigner" -- keygen 2>&1)
    # keygen prints the private key first, the public key second.
    local private
    private=$(echo "$output" | grep -oE '[0-9a-f]{64}' | head -1)
    PUBLIC_KEY=$(echo "$output" | grep -oE '[0-9a-f]{64}' | tail -1)
    [ -n "$PUBLIC_KEY" ] && [ -n "$private" ] || die 'the keygen output did not parse'
    # Only the public half ever appears in the log.
    PRIVATE_KEY_FILE="${WORK_DIR}/throwaway.key"
    printf '%s' "$private" > "$PRIVATE_KEY_FILE"
    chmod 600 "$PRIVATE_KEY_FILE"
    say "throwaway public key: $PUBLIC_KEY"
}

write_policy() {
    local feed="$1" state="$2" components="$3" workspace="$4"
    sudo mkdir -p /etc/enjiin
    sudo tee "$POLICY_FILE" > /dev/null <<JSON
{
  "schemaVersion": 1,
  "updateFeedUrl": "${feed}",
  "componentCatalogUrl": "${CATALOG_URL}",
  "catalogPublicKey": "${PUBLIC_KEY}",
  "stateRoot": "${state}",
  "componentsRoot": "${components}",
  "workspaceRoot": "${workspace}"
}
JSON
}

start_feed() {
    say 'starting FakeFeed'
    dotnet build "${REPO_ROOT}/tools/GameStudio.FakeFeed" -c Release >/dev/null
    local dll="${REPO_ROOT}/tools/GameStudio.FakeFeed/bin/Release/net10.0/GameStudio.FakeFeed.dll"
    dotnet "$dll" --root "${WORK_DIR}/feed" --port "$PORT" \
        > "${WORK_DIR}/fakefeed.log" 2> "${WORK_DIR}/fakefeed.err.log" &
    FEED_PROCESS=$!
    # The probe fetches the real artefact: a 200 here proves the
    # listener, the root and the file all line up.
    for _ in $(seq 1 60); do
        if curl -s -f -o /dev/null --max-time 5 "${FEED_URL}/stub-postgres-17.12.0-linux-x64.zip"; then
            return 0
        fi
        if ! kill -0 "$FEED_PROCESS" 2>/dev/null; then
            dump_diagnostics
            die 'FakeFeed exited immediately'
        fi
        sleep 0.5
    done
    dump_diagnostics
    die 'FakeFeed did not serve the stub archive within 30 seconds'
}

publish_app() {
    local version="$1" newer_manifest="${2:-}"
    say "publishing and packing EnJiin $version"
    local manifest="${REPO_ROOT}/src/GameStudio.Desktop/components.manifest.json"
    # Every e2e build renames the detect executable to the stub's name:
    # the GitHub runners ship a real PostgreSQL, and discovery must not
    # shadow the catalog this run serves (the shipped manifest is
    # restored afterwards).
    sed -i 's/"executableName": "postgres"/"executableName": "enjiin-stub-postgres"/g' "$manifest"
    if [ -n "$newer_manifest" ]; then
        # This build requires a component minor newer than the base
        # manifest's, still on the same major (a stateful component never
        # changes major through a range).
        sed -i "s/\"range\": \">=17.0 <18\"/\"range\": \">=${newer_manifest} <18\"/" "$manifest"
    fi
    if ! dotnet publish "${REPO_ROOT}/src/GameStudio.Desktop/GameStudio.Desktop.csproj" \
        -c Release -r linux-x64 --self-contained true \
        -p:MinVerVersionOverride="$version" \
        -o "${WORK_DIR}/publish/${version}" >/dev/null; then
        git -C "$REPO_ROOT" checkout -- "$manifest" 2>/dev/null || true
        die "publish $version failed"
    fi
    echo "End-to-end test build $version." > "${WORK_DIR}/notes-${version}.md"
    if ! bash "${REPO_ROOT}/scripts/release/pack-linux.sh" \
        "$version" "linux" \
        "${WORK_DIR}/publish/${version}" "${WORK_DIR}/feed" \
        "" "${WORK_DIR}/notes-${version}.md"; then
        git -C "$REPO_ROOT" checkout -- "$manifest" 2>/dev/null || true
        die "pack $version failed"
    fi
    git -C "$REPO_ROOT" checkout -- "$manifest" 2>/dev/null || true
}

run_app() {
    # The app is never run through a pipe: a Velopack apply spawns an
    # updater child that would inherit the pipe and hold the shell until
    # its own wait timeout. Output goes to a file that is echoed after
    # the process exits. GNU timeout bounds a hung process where the
    # platform has it.
    local allowed="${ALLOWED_EXIT:-0}"
    set +e
    if command -v timeout >/dev/null 2>&1; then
        timeout 300 "$APP_EXE" "$@" > "${WORK_DIR}/last-output.txt" 2>&1
    else
        "$APP_EXE" "$@" > "${WORK_DIR}/last-output.txt" 2>&1
    fi
    local exit_code=$?
    set -e
    cat "${WORK_DIR}/last-output.txt"
    if ! echo " $allowed " | grep -q " $exit_code "; then
        die "EnJiin $* exited $exit_code (allowed: $allowed)"
    fi
}

wait_app_version() {
    local expected="$1" seconds="${2:-180}"
    local deadline=$((SECONDS + seconds))
    while [ $SECONDS -lt $deadline ]; do
        if timeout 30 "$APP_EXE" update status --json > "${WORK_DIR}/poll.json" 2>/dev/null \
            && grep -q "\"currentVersion\": \"$expected\"" "${WORK_DIR}/poll.json"; then
            say "the installed version is now $expected"
            return 0
        fi
        sleep 3
    done
    die "the installed version never became $expected"
}

cleanup() {
    if [ -n "$FEED_PROCESS" ]; then kill "$FEED_PROCESS" 2>/dev/null || true; fi
    sudo rm -f "$POLICY_FILE" 2>/dev/null || true
    git -C "$REPO_ROOT" checkout -- src/GameStudio.Desktop/components.manifest.json 2>/dev/null || true
}
trap cleanup EXIT

cd "$REPO_ROOT"
# Everything downstream (the policy, the app, the feed) needs absolute
# paths; mktemp -d in the repository root returns a relative one.
mkdir -p "$WORK_DIR"
WORK_DIR="$(cd "$WORK_DIR" && pwd)"
say "work directory: $WORK_DIR"
mkdir -p "${WORK_DIR}"/{feed,state-a,components-a,workspace-a,state-b,components-b,workspace-b,publish,catalog-cache,stub}

dump_diagnostics() {
    echo '[e2e] --- diagnostics ----------------------------------------------'
    for log in fakefeed.log fakefeed.err.log; do
        if [ -f "${WORK_DIR}/${log}" ]; then
            echo "[e2e] --- ${log} (last 40 lines):"
            tail -40 "${WORK_DIR}/${log}"
        fi
    done
    echo '[e2e] --- feed directory:'
    ls -la "${WORK_DIR}/feed" 2>/dev/null || true
    echo '[e2e] --- end diagnostics ----------------------------------------'
}
trap 'dump_diagnostics' ERR
cleanup() {
    # The unattended first run pins its roots in the shared bootstrap
    # pointer; remove it so the machine is left as it was found.
    rm -f "${XDG_DATA_HOME:-$HOME/.local/share}/EnJiinData/bootstrap.json" 2>/dev/null || true
}
trap cleanup EXIT

say 'installing squashfs-tools (the AppImage pack requirement)'
if ! command -v mksquashfs >/dev/null; then
    sudo apt-get update -qq && sudo apt-get install -y -qq squashfs-tools \
        || die 'mksquashfs is required for the AppImage pack'
fi

say 'restoring the local tools (vpk)'
dotnet tool restore >/dev/null

# ----------------------------------------------------------------------
# Scenario 1: first run of the AppImage installs it, then headless
# provisioning from the signed catalog.
# ----------------------------------------------------------------------
new_throwaway_key
new_stub_postgres 17.12.0 "${WORK_DIR}/stub-postgres-17.12.0"
publish_app 0.1.0
start_feed
new_catalog 17.12.0

write_policy "$FEED_URL" "${WORK_DIR}/state-a" "${WORK_DIR}/components-a" "${WORK_DIR}/workspace-a"

# The application is a copy outside the feed directory: every pack
# overwrites the feed's AppImage, and the update must apply to the
# installed copy, not to the file the feed serves.
APP_EXE="${WORK_DIR}/enjiin.AppImage"
cp "${WORK_DIR}/feed/EnJiin.AppImage" "$APP_EXE"
chmod +x "$APP_EXE"
mark1=$(feed_mark)
# The AppImage runs without FUSE on headless runners via extraction.
run_app --appimage-extract-and-run components install
grep -q '17.12.0 via Managed' "${WORK_DIR}/last-output.txt" \
    || die 'the stub component did not install from the catalog'
run_app --appimage-extract-and-run components verify
grep -q '17.12.0: healthy' "${WORK_DIR}/last-output.txt" \
    || die 'the installed component did not verify healthy'
assert_feed_since "$mark1" 'stub-postgres' 1 'provisioning downloaded the component exactly once'

hash1=$(save_tree_hash "${WORK_DIR}/components-a" 'components-s1.txt')
echo 'end-to-end marker' > "${WORK_DIR}/workspace-a/marker.txt"
say 'scenario 1 passed: AppImage first run, headless provisioning, hashes recorded'

# ----------------------------------------------------------------------
# Scenario 2: publish 0.1.1, update, everything component stays put.
# ----------------------------------------------------------------------
mark2=$(feed_mark)
publish_app 0.1.1
ALLOWED_EXIT=3 run_app --appimage-extract-and-run update check
grep -q '0.1.0 -> 0.1.1' "${WORK_DIR}/last-output.txt" \
    || die 'the check did not offer 0.1.1'
run_app --appimage-extract-and-run update download
grep -q 'Downloaded EnJiin 0.1.1' "${WORK_DIR}/last-output.txt" \
    || die 'the download did not complete'
run_app --appimage-extract-and-run update apply --no-restart
wait_app_version 0.1.1
assert_same_tree "$hash1" "${WORK_DIR}/components-a" 'the component files'
grep -q marker "${WORK_DIR}/workspace-a/marker.txt" \
    || die 'the workspace marker did not survive the update'
assert_feed_since "$mark2" 'stub-postgres' 0 'no component was downloaded during the update'
say 'scenario 2 passed: 0.1.0 -> 0.1.1, components and workspace untouched'

# ----------------------------------------------------------------------
# Scenario 3: publish 0.2.0 needing a newer component minor.
# ----------------------------------------------------------------------
new_stub_postgres 17.13.0 "${WORK_DIR}/stub-postgres-17.13.0"
new_catalog 17.12.0 17.13.0
publish_app 0.2.0 17.13
mark3=$(feed_mark)
run_app --appimage-extract-and-run update apply --no-restart
wait_app_version 0.2.0

hash3=$(save_tree_hash "${WORK_DIR}/components-a/postgresql/17.12.0" 'component-17-12-s3.txt')
run_app --appimage-extract-and-run components install
grep -q '17.13.0 via Managed' "${WORK_DIR}/last-output.txt" \
    || die 'the newer component did not install'
[ -d "${WORK_DIR}/components-a/postgresql/17.13.0" ] \
    || die 'the newer component is not side by side'
assert_same_tree "$hash3" "${WORK_DIR}/components-a/postgresql/17.12.0" 'the old component version'
assert_feed_since "$mark3" 'stub-postgres-17.13.0' 1 'only the newer component downloaded'
assert_feed_since "$mark3" 'stub-postgres' 1 'no other component download'

run_app --appimage-extract-and-run components gc
[ -d "${WORK_DIR}/components-a/postgresql/17.12.0" ] \
    || die 'the keep-newest-two rule must retain the previous version'
stub_bin="${WORK_DIR}/stub-postgres-17.12.0/pgsql/bin"
run_app --appimage-extract-and-run components import postgresql 17.11.0 "$stub_bin" enjiin-stub-postgres
run_app --appimage-extract-and-run components import postgresql 17.10.0 "$stub_bin" enjiin-stub-postgres
run_app --appimage-extract-and-run components gc
[ ! -d "${WORK_DIR}/components-a/postgresql/17.10.0" ] || die 'the oldest version was not collected'
[ -d "${WORK_DIR}/components-a/postgresql/17.11.0" ] || die 'the second-newest unreferenced version was collected'
say 'scenario 3 passed: newer component side by side, gc keeps the newest two unreferenced'

# ----------------------------------------------------------------------
# Scenario 4: a pre-installed PostgreSQL on PATH is found and reused
# (the registry candidate is Windows-only).
# ----------------------------------------------------------------------
mark4=$(feed_mark)
# Reuse the 17.13.0 stub built for scenario 3 instead of rebuilding it:
# a rebuild rewrites the feed's zip with a new hash the published
# catalog no longer records, and a later download (the unattended
# first run of scenario 6) would fail the hash check.
write_policy "$FEED_URL" "${WORK_DIR}/state-b" "${WORK_DIR}/components-b" "${WORK_DIR}/workspace-b"
postgres_home="${WORK_DIR}/stub-postgres-17.13.0/pgsql"
pre_hash=$(save_tree_hash "$postgres_home" 'preinstalled-s4.txt')
PATH_PREPEND="$postgres_home/bin:$PATH"
mark4b=$(feed_mark)
PATH="$PATH_PREPEND" run_app --appimage-extract-and-run components install
# Reconciliation health-checks discovered external components; an
# unhealthy one reports UNUSABLE instead of via External, so this line
# is the health proof (the verify command only inspects the managed
# store, which an external find never enters).
grep -q 'via External' "${WORK_DIR}/last-output.txt" \
    || die 'the pre-installed PostgreSQL was not discovered as external'
grep -q 'Discovered on the system' "${WORK_DIR}/last-output.txt" \
    || die 'the discovery note is missing'
assert_same_tree "$pre_hash" "$postgres_home" 'the pre-installed PostgreSQL (never modified)'
assert_feed_since "$mark4b" 'stub-postgres' 0 'nothing was downloaded for a pre-installed component'
say 'scenario 4 passed: pre-installed PostgreSQL reused via PATH, nothing modified'

# ----------------------------------------------------------------------
# Scenario 5: an unreachable feed is a quiet, non-fatal state.
# ----------------------------------------------------------------------
for broken in 'http://127.0.0.1:9' "${FEED_URL}/missing-feed" 'http://10.255.255.1/'; do
    write_policy "$broken" "${WORK_DIR}/state-b" "${WORK_DIR}/components-b" "${WORK_DIR}/workspace-b"
    ALLOWED_EXIT=1 run_app --appimage-extract-and-run update check
    grep -q 'unavailable' "${WORK_DIR}/last-output.txt" \
        || die "the unreachable feed $broken was not reported plainly"
    lines=$(grep -c '\S' "${WORK_DIR}/last-output.txt" || true)
    [ "$lines" -le 4 ] || die "the failure was not quiet for $broken"
    run_app --appimage-extract-and-run diagnose
done
say 'scenario 5 passed: refused, 404 and timeout feeds are quiet failures'

# ----------------------------------------------------------------------
# Scenario 6: the unattended first run provisions a fresh machine.
# ----------------------------------------------------------------------
# --first-run --accept-defaults is the documented explicit consent: the
# wizard's own view models run headlessly (no window), the defaults are
# validated and applied, the offered component is downloaded with the
# command line as the consent, the managed stub database starts and the
# migrations apply - then the process exits.
mark6=$(feed_mark)
write_policy "$FEED_URL" "${WORK_DIR}/state-c" "${WORK_DIR}/components-c" "${WORK_DIR}/workspace-c"

run_app --appimage-extract-and-run --first-run --accept-defaults
grep -q 'set up with the default locations' "${WORK_DIR}/last-output.txt" \
    || die 'the unattended first run did not report success'

[ -f "${WORK_DIR}/state-c/settings.json" ] \
    || die 'the first-run settings were not written'
grep -q '"FirstRunCompleted": true' "${WORK_DIR}/state-c/settings.json" \
    || die 'the first run was not recorded as completed'

# The bootstrap pointer pins the resolved roots for every later launch
# (the same anchor the GUI and the CLI read).
ANCHOR="${XDG_DATA_HOME:-$HOME/.local/share}/EnJiinData"
[ -f "${ANCHOR}/bootstrap.json" ] \
    || die 'the bootstrap pointer was not written'
grep -q "${WORK_DIR}/state-c" "${ANCHOR}/bootstrap.json" \
    || die 'the bootstrap pointer does not name the state root'
grep -q "${WORK_DIR}/components-c" "${ANCHOR}/bootstrap.json" \
    || die 'the bootstrap pointer does not name the components root'

# The component was fetched exactly once into the fresh store, and the
# managed database cluster was initialized and stopped again.
assert_feed_since "$mark6" 'stub-postgres' 1 'the unattended first run downloaded the component exactly once'
# The installed 0.2.0 requires the newer component minor (17.13.0).
ls "${WORK_DIR}/components-c/postgresql/17.13.0/pgsql/bin/enjiin-stub-postgres" >/dev/null 2>&1 \
    || die 'the stub PostgreSQL was not installed into the components store'
[ -f "${WORK_DIR}/state-c/database/cluster/PG_VERSION" ] \
    || die 'the managed database cluster was not initialized'

# A second run is a no-op: the settings exist, nothing downloads.
mark6b=$(feed_mark)
run_app --appimage-extract-and-run --first-run --accept-defaults
grep -q 'nothing to do' "${WORK_DIR}/last-output.txt" \
    || die 'the second unattended run did not report a no-op'
assert_feed_since "$mark6b" 'stub-postgres' 0 'the second unattended run downloaded nothing'
say 'scenario 6 passed: the unattended first run provisioned, recorded consent and no-opped the second time'

# ----------------------------------------------------------------------
# Scenario 8: an update that needs a newer component downloads it under
# the standing consent the first run recorded - no asking again, because
# it is the same major and no more bytes.
# ----------------------------------------------------------------------
new_stub_postgres 17.14.0 "${WORK_DIR}/stub-postgres-17.14.0"
new_catalog 17.12.0 17.13.0 17.14.0
publish_app 0.3.0 17.14
mark8=$(feed_mark)
ALLOWED_EXIT=3 run_app --appimage-extract-and-run update check
run_app --appimage-extract-and-run update download
run_app --appimage-extract-and-run update apply --no-restart
wait_app_version 0.3.0

# The update itself downloaded no components.
assert_feed_since "$mark8" 'stub-postgres' 0 'the app update must not fetch components'

# The next launch (the diagnose command walks exactly the startup
# reconciliation, the automatic path) needs PostgreSQL >=17.14 and
# downloads it under the standing consent - visibly, and nothing else.
run_app --appimage-extract-and-run diagnose
grep -q '17.14.0 via Managed' "${WORK_DIR}/last-output.txt" \
    || die 'the newer component did not download under standing consent'
grep -q 'downloading postgresql 17.14.0' "${WORK_DIR}/last-output.txt" \
    || die 'the standing-consent download was not visible in the output'
assert_feed_since "$mark8" 'stub-postgres-17.14.0' 1 'exactly one newer-component download under standing consent'
assert_feed_since "$mark8" 'stub-postgres' 1 'nothing else was downloaded'
[ -d "${WORK_DIR}/components-c/postgresql/17.13.0" ] \
    || die 'the previous component version was removed'
say 'scenario 8 passed: the update that needed a newer component downloaded it under standing consent'

# ----------------------------------------------------------------------
# Scenario 7: removing the application keeps everything the user owns
# (deleting the AppImage is the Linux uninstall).
# ----------------------------------------------------------------------
# The components tree legitimately grew in scenarios 2-3; the proof
# is that the removal does not change it, so the baseline is taken
# immediately before the removal.
before_removal=$(save_tree_hash "${WORK_DIR}/components-a" 'components-s6-before.txt')
rm -f "$APP_EXE"
assert_same_tree "$before_removal" "${WORK_DIR}/components-a" 'the components after the removal'
[ -f "${WORK_DIR}/workspace-a/marker.txt" ] \
    || die 'the workspace did not survive the removal'
say 'scenario 7 passed: removing the AppImage removed the app only'

say 'ALL EIGHT LINUX SCENARIOS PASSED'
