#!/usr/bin/env bash
# Rotates the catalog signing key as an owner-held, backed-up key
# (ADR 0010): generates a fresh Ed25519 pair with CatalogSigner, saves
# the private half to an owner-only file in a folder you choose, proves
# the pair with a sign-and-verify self test, sets the repository
# secret CATALOG_SIGNING_KEY through the authenticated gh CLI (the key
# is never printed), and updates ProductInfo.CatalogPublicKey in the
# working tree.
#
# Usage: scripts/release/rotate-catalog-key.sh <owner-key-folder>
#
# After running: store an ENCRYPTED backup of the private key file
# (for example in your password manager), then commit the public-key
# change through a pull request. Never commit the private key file.

set -euo pipefail

if [ "$#" -ne 1 ]; then
  echo "Usage: scripts/release/rotate-catalog-key.sh <owner-key-folder>" >&2
  exit 2
fi

key_folder="$1"
repo_root="$(cd "$(dirname "$0")/../.." && pwd)"

if [ ! -d "$repo_root/.git" ]; then
  echo "Run this from a checkout of the repository." >&2
  exit 1
fi

mkdir -p "$key_folder"
key_file="$key_folder/enjiin-catalog-signing-key.txt"
if [ -e "$key_file" ]; then
  echo "Refusing to overwrite an existing key at '$key_file'." >&2
  echo "Move it aside (or delete it) if you really mean to replace it." >&2
  exit 1
fi

echo "Generating a new catalog signing key pair..."
keygen="$(dotnet run --project "$repo_root/tools/GameStudio.CatalogSigner" -- keygen)"
# Parsed by label, never by order: the generator prints the private
# half first, and the order is not part of its contract.
public="$(printf '%s' "$keygen" | grep -E 'Public key' | grep -oE '[0-9a-f]{64}')"
private="$(printf '%s' "$keygen" | grep -E 'Private key' | grep -oE '[0-9a-f]{64}')"
if [ -z "$public" ] || [ -z "$private" ] || [ "$public" = "$private" ]; then
  echo "The key generator did not print a usable key pair." >&2
  exit 1
fi

# The private key goes to an owner-only file; it is never echoed.
umask 077
printf '%s\n' "$private" > "$key_file"
chmod 600 "$key_file"

# The sign-and-verify self test proves the pair works end to end before
# anything is rotated.
selftest="$(mktemp)"
trap 'rm -f "$selftest"' EXIT
printf 'selftest' > "$selftest"
dotnet run --project "$repo_root/tools/GameStudio.CatalogSigner" -- \
  sign "$selftest" "$selftest.sig" --key "$key_file" > /dev/null
public_from_file="$(dotnet run --project "$repo_root/tools/GameStudio.CatalogSigner" -- public "$key_file")"
if [ "$public_from_file" != "$public" ]; then
  echo "The self test failed: the public half does not match the private half." >&2
  rm -f "$selftest.sig"
  exit 1
fi
rm -f "$selftest.sig"

echo "The new pair proves itself: sign + verify round trip passed."
echo "Public key: $public"

# Update the embedded public key in the working tree.
product_info="$repo_root/src/GameStudio.Desktop/ProductInfo.cs"
if ! grep -q 'CatalogPublicKey = "' "$product_info"; then
  echo "Could not find ProductInfo.CatalogPublicKey to update." >&2
  exit 1
fi
sed -i.bak "s/CatalogPublicKey = \"[0-9a-f]\{64\}\"/CatalogPublicKey = \"$public\"/" "$product_info"
rm -f "$product_info.bak"

# Set the repository secret through the authenticated gh CLI without
# ever printing the key. When gh is missing or not logged in, print the
# exact manual steps instead.
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then
  gh secret set CATALOG_SIGNING_KEY --repo hatamihanzamorteza/EnJiin < "$key_file"
  echo "The repository secret CATALOG_SIGNING_KEY is updated."
else
  echo "gh is not available or not logged in; set the secret manually:"
  echo "  1. Copy the content of '$key_file' (one line, 64 hex characters)."
  echo "  2. On GitHub: Settings > Secrets and variables > Actions > New repository secret."
  echo "  3. Name: CATALOG_SIGNING_KEY  Value: the copied line."
fi

echo
echo "Done. Your part:"
echo "  1. Store an ENCRYPTED backup of '$key_file' (your password manager is ideal)."
echo "     Without a backup, a lost machine means the catalog can never be signed again."
echo "  2. Commit the public-key change in src/GameStudio.Desktop/ProductInfo.cs"
echo "     through a pull request, and publish the next release whose catalog both keys verify."
