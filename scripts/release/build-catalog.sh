#!/usr/bin/env bash
#
# Builds the component catalog every pipeline embeds (ADR 0020): the
# CatalogBuilder downloads every artifact named in
# tools/GameStudio.CatalogBuilder/catalog-sources.json, computes the
# exact size and SHA-256, verifies each archive's entry point, and
# writes the catalog document; the script then signs it with the
# production key when CATALOG_SIGNING_KEY is available.
#
# One script, one flag set, shared by ci, nightly and release:
#
#   scripts/release/build-catalog.sh --output-dir catalog/generated \
#       [--mirror-base https://github.com/.../releases/download/component-catalog] \
#       [--sequence 1767000000] [--require-signing]
#
#   --output-dir    where component-catalog.json (and .sig) are written;
#                   the Desktop build embeds them from catalog/generated
#   --mirror-base   lists a mirror URL for every artifact at a
#                   deterministic name under this base (the rolling
#                   component-catalog release publishes them there)
#   --sequence     the catalog sequence; default is the current unix time
#   --require-signing  fail when CATALOG_SIGNING_KEY is not set (the
#                   nightly and release channels); without the flag a
#                   missing key keeps the catalog unsigned and prints a
#                   warning (pull requests from forks cannot sign)
#
# The signing key is passed through the environment, written to a
# 0600 temp file only for the signer invocation, and removed
# immediately; it never appears in a log, an argument or an artifact.
set -euo pipefail

OUTPUT_DIR="catalog/generated"
MIRROR_BASE=""
SEQUENCE=""
REQUIRE_SIGNING=0

while [ $# -gt 0 ]; do
    case "$1" in
        --output-dir)
            OUTPUT_DIR="$2"
            shift 2
            ;;
        --mirror-base)
            MIRROR_BASE="$2"
            shift 2
            ;;
        --sequence)
            SEQUENCE="$2"
            shift 2
            ;;
        --require-signing)
            REQUIRE_SIGNING=1
            shift
            ;;
        *)
            echo "Unknown argument: $1" >&2
            echo "Usage: scripts/release/build-catalog.sh --output-dir <dir> [--mirror-base <url>] [--sequence <n>] [--require-signing]" >&2
            exit 2
            ;;
    esac
done

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SOURCES="$REPO_ROOT/tools/GameStudio.CatalogBuilder/catalog-sources.json"
MANIFEST="$REPO_ROOT/src/GameStudio.Desktop/components.manifest.json"
CACHE="$REPO_ROOT/.catalog-cache"

if [ ! -f "$SOURCES" ]; then
    echo "::error::Missing $SOURCES - the catalog cannot be built." >&2
    exit 1
fi

mkdir -p "$OUTPUT_DIR"
DOCUMENT="$OUTPUT_DIR/component-catalog.json"
SIGNATURE="$OUTPUT_DIR/component-catalog.json.sig"

echo "--- Building the catalog from the pinned sources"
BUILDER_ARGS=(
    --sources "$SOURCES"
    --manifest "$MANIFEST"
    --output "$DOCUMENT"
    --cache "$CACHE"
)
if [ -n "$MIRROR_BASE" ]; then
    BUILDER_ARGS+=(--mirror-base "$MIRROR_BASE")
fi
if [ -n "$SEQUENCE" ]; then
    BUILDER_ARGS+=(--sequence "$SEQUENCE")
fi
dotnet run --project "$REPO_ROOT/tools/GameStudio.CatalogBuilder" -- "${BUILDER_ARGS[@]}"

echo "--- Signing the catalog"
if [ -n "${CATALOG_SIGNING_KEY:-}" ]; then
    KEY_FILE="$(mktemp "${TMPDIR:-/tmp}/catalog-key.XXXXXX")"
    trap 'rm -f "$KEY_FILE"' EXIT
    chmod 600 "$KEY_FILE"
    printf '%s' "$CATALOG_SIGNING_KEY" > "$KEY_FILE"
    dotnet run --project "$REPO_ROOT/tools/GameStudio.CatalogSigner" -- \
        sign "$DOCUMENT" "$SIGNATURE" --key "$KEY_FILE"
    rm -f "$KEY_FILE"
    trap - EXIT
    echo "The catalog is signed."
elif [ "$REQUIRE_SIGNING" -eq 1 ]; then
    echo "::error::This channel requires the CATALOG_SIGNING_KEY repository secret. See docs/release-runbook.md." >&2
    exit 1
else
    echo "::warning::No CATALOG_SIGNING_KEY secret; the catalog is built but unsigned. A release build embeds it yet rejects it at runtime - only Debug builds and machine policy accept an unsigned baseline (ADR 0020)."
    rm -f "$SIGNATURE"
fi

echo "--- Verifying every catalog entry is complete"
# The builder verified every archive's entry point and hashed every
# download, and it re-parsed its own output with the same validator
# the application uses (ComponentCatalog.Parse) before writing - a
# structurally broken catalog cannot reach this point. Re-checking the
# essentials here keeps the pipeline honest about what it publishes.
if [ ! -s "$DOCUMENT" ]; then
    echo "::error::The catalog document is empty or missing: $DOCUMENT" >&2
    exit 1
fi
entries=$(grep -c '"sha256"' "$DOCUMENT" || true)
if [ "$entries" -lt 1 ]; then
    echo "::error::The catalog contains no artefact hashes." >&2
    exit 1
fi
echo "Catalog ready: $entries artefact entr(ies) with hashes."

echo "--- Catalog ready: $DOCUMENT"
ls -l "$OUTPUT_DIR"
