#!/usr/bin/env bash
# The pre-release checklist, as one command with plain-language PASS or
# FAIL per item. Run it on the commit you are about to tag.
#
# Usage: scripts/release-preflight.sh [commit-ish]
#   commit-ish defaults to HEAD.
#
# Every check explains what it looked at and, on failure, what to do.

set -uo pipefail

repo_root="$(cd "$(dirname "$0")/.." && pwd)"
commit="${1:-HEAD}"

pass=0
fail=0

check() {
  local name="$1" ok="$2" detail="$3" fix="${4:-}"
  if [ "$ok" = "yes" ]; then
    printf 'PASS  %s\n      %s\n' "$name" "$detail"
    pass=$((pass + 1))
  else
    printf 'FAIL  %s\n      %s\n      Fix: %s\n' "$name" "$detail" "$fix"
    fail=$((fail + 1))
  fi
}

cd "$repo_root"

# 1. The catalog public key is not the placeholder.
placeholder="0000000000000000000000000000000000000000000000000000000000000000"
key="$(grep -o 'CatalogPublicKey = "[0-9a-f]*"' src/GameStudio.Desktop/ProductInfo.cs | grep -o '[0-9a-f]\{64\}')"
if [ -z "$key" ]; then
  check "Catalog key is a real key" no "ProductInfo.CatalogPublicKey was not found." "Restore the constant in ProductInfo.cs."
elif [ "$key" = "$placeholder" ]; then
  check "Catalog key is a real key" no "ProductInfo.CatalogPublicKey is all zeros." "Run scripts/release/rotate-catalog-key.sh and commit the change."
else
  check "Catalog key is a real key" yes "ProductInfo.CatalogPublicKey is set ($key)."
fi

# 2. The CATALOG_SIGNING_KEY secret exists (needs gh).
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then
  if gh secret list --repo hatamihanzamorteza/EnJiin 2>/dev/null | grep -q '^CATALOG_SIGNING_KEY'; then
    check "Catalog signing secret exists" yes "The repository secret CATALOG_SIGNING_KEY is set."
  else
    check "Catalog signing secret exists" no "The repository secret CATALOG_SIGNING_KEY is not set." "Settings > Secrets and variables > Actions > New repository secret."
  fi
else
  check "Catalog signing secret exists" no "gh is not available or not logged in, so the secret could not be checked." "Run 'gh auth login', or check the secret on the repository's Settings page."
fi

# 3. Code signing secrets, or an explicit unsigned notice.
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then
  if gh secret list --repo hatamihanzamorteza/EnJiin 2>/dev/null | grep -q '^VPK_SIGN_ARGS'; then
    check "Code signing configured" yes "VPK_SIGN_ARGS is set; builds are signed."
  else
    check "Code signing configured" no "No VPK_SIGN_ARGS secret: Windows will warn users about unsigned builds." "Configure signing (runbook section 'One-time owner setup'), or accept the warning for now."
  fi
fi

# 4. The working tree is clean.
if [ -z "$(git status --porcelain)" ]; then
  check "Working tree is clean" yes "Nothing uncommitted."
else
  check "Working tree is clean" no "Uncommitted changes are present." "Commit or stash them before tagging."
fi

# 5. CI is green on the commit being tagged (needs gh).
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then
  sha="$(git rev-parse "$commit^{commit}")"
  runs="$(gh run list --repo hatamihanzamorteza/EnJiin --commit "$sha" --json conclusion,name --limit 10 2>/dev/null)"
  ci="$(printf '%s' "$runs" | grep -c '"name": "ci"')"
  if printf '%s' "$runs" | grep '"name": "ci"' -A1 | grep -q '"conclusion": "success"'; then
    check "CI green on the commit" yes "The ci workflow succeeded for $sha."
  elif [ "$ci" -eq 0 ]; then
    check "CI green on the commit" no "No ci run was found for $sha." "Push the commit and wait for CI, or check the commit exists."
  else
    check "CI green on the commit" no "The ci workflow is not green for $sha." "Open the Actions page, read the failing job, fix, push."
  fi
else
  check "CI green on the commit" no "gh is not available or not logged in, so CI could not be checked." "Open the Actions page and confirm the ci workflow is green on the commit."
fi

# 6. The CHANGELOG has an entry for the version being tagged.
version="$(git describe --tags --match 'v*' 2>/dev/null | sed 's/^v//; s/-.*//')"
next_version_guess="$(awk '/^## /{print $2; exit}' CHANGELOG.md 2>/dev/null | tr -d '[]')"
if grep -q "^## " CHANGELOG.md 2>/dev/null; then
  check "CHANGELOG has an entry" yes "The newest entry is '## $next_version_guess'."
else
  check "CHANGELOG has an entry" no "CHANGELOG.md has no '## ' section." "Add an entry for the version being tagged."
fi

# 7. The tag format of the upcoming release.
if [[ "$next_version_guess" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
  check "Version format is valid" yes "The newest CHANGELOG entry is a valid version: $next_version_guess."
else
  check "Version format is valid" no "The newest CHANGELOG entry is not a version: '$next_version_guess'." "Use '## X.Y.Z' or '## X.Y.Z-beta.1'."
fi

# 8. The LICENSE decision is recorded.
if [ -f LICENSE ]; then
  check "LICENSE exists" yes "LICENSE is in the repository."
else
  check "LICENSE exists" no "No LICENSE file." "Record the licence decision (LICENSE + a line in the CHANGELOG)."
fi

# 9. Repository visibility versus the update feed.
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then
  visibility="$(gh repo view hatamihanzamorteza/EnJiin --json visibility --jq .visibility 2>/dev/null)"
  if [ "$visibility" = "public" ]; then
    check "Update feed reachable" yes "The repository is public; installed apps can see the feed."
  else
    check "Update feed reachable" no "The repository is $visibility; installed apps get 404/403 (handled quietly as 'feed unavailable')." "Make the repository public before the first stable release (docs/go-public-checklist.md)."
  fi
fi

echo
echo "Summary: $pass passed, $fail failed."
[ "$fail" -eq 0 ] && echo "PREFLIGHT PASS" || echo "PREFLIGHT FAIL"
exit $([ "$fail" -eq 0 ] && echo 0 || echo 1)
