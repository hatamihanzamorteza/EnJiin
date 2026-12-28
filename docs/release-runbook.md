# Release runbook

How a release of EnJiin is built, published and verified. Plain
language; every command is copy-pasteable.

## What a release consists of

A GitHub Release on this repository containing:

| Asset | Meaning |
| --- | --- |
| `EnJiin-win-Setup.exe` | Windows x64, per-user one-click installer. Installs the .NET 10 runtime only when missing (ADR 0008). |
| `EnJiin-win-Setup.msi` | Machine-wide MSI for IT deployment. |
| `EnJiin-win-sc-Setup.exe` | Windows x64 self-contained variant (zero prerequisites). |
| `EnJiin-win-arm64-Setup.exe` | Windows arm64, **experimental**. |
| `EnJiin.AppImage` | Linux x64 self-contained, **experimental**. |
| `EnJiin.osx-arm64.zip` / `EnJiin.osx.zip` | macOS packages, **experimental**. |
| `*.nupkg`, `releases.*.json` | The Velopack update feed files. `releases.{channel}.json` is the feed index an installed app reads. |
| `component-catalog.json` + `.sig` | The signed component catalog (Ed25519, ADR 0003). Downloaded on first run at the default catalog URL. |
| `checksums.txt` | SHA-256 of every other asset. |
| `sbom.json` | CycloneDX SBOM of the NuGet dependency tree. |
| `THIRD-PARTY-NOTICES.txt` | Declarative third-party list. |

Channels (ADR 0009): a stable tag `vX.Y.Z` packs the `win`, `win-sc`,
`win-arm64`, `linux`, `osx`, `osx-arm64` channels; a pre-release tag
(`vX.Y.Z-beta.1`) packs the same channels with `-beta`; nightly pushes
to main pack `-nightly`. An installed app updates only within its own
channel.

## Releasing

1. CI is green on the commit you want to release (the ci workflow's
   `pull_request`/`push` run for that exact SHA).
2. Update `CHANGELOG.md`, commit.
3. Tag: `git tag v0.2.0 && git push origin v0.2.0`. The
   [release workflow](.github/workflows/release.yml) runs: test gate on
   all three OSes, per-RID pack, catalog build + signature, checksums,
   SBOM, provenance (public repos only), GitHub Release.
4. A dry run first is always allowed: push a tag shaped
   `v0.2.0-dryrun.N` (or use the workflow's *Run workflow* button once
   this branch is main). It builds everything and publishes nothing.
5. After publishing, install the Setup on a clean machine, run the app,
   run `EnJiin.exe diagnose`, and check `docs/qa/phase2-e2e.md`.

Fail-closed gates (a real release fails, a dry run logs a notice):
- `ProductInfo.CatalogPublicKey` must not be the all-zero placeholder.
- The `CATALOG_SIGNING_KEY` repository secret must exist.
- Signing (Authenticode via `VPK_SIGN_ARGS`, macOS via
  `MACOS_SIGN_TEMPLATE`) is optional until you set
  `REQUIRES_SIGNING`; unsigned builds are labelled development builds.

## One-time owner setup

1. Catalog signing key pair: **done** (ADR 0010). The public key is
   embedded in `ProductInfo.CatalogPublicKey`; the private key lives
   only as the `CATALOG_SIGNING_KEY` repository secret. **Recommended
   before the first public release**: rotate to an owner-held, backed-up
   key with the key ceremony:

   ```
   scripts/release/rotate-catalog-key.sh <a folder of your choosing>
   #   or, on Windows:
   scripts/release/rotate-catalog-key.ps1 -KeyFolder <a folder of your choosing>
   ```

   The ceremony generates a fresh pair, proves it with a sign-and-verify
   self test, writes the private half to an owner-only file (never
   printed, never committed), updates the repository secret through
   `gh` (or prints the exact manual steps when `gh` is unavailable),
   and updates `ProductInfo.CatalogPublicKey` in your working tree.
   **Store an encrypted backup of the private key file (a password
   manager is ideal); without a backup, a lost machine means the feed
   can never be rotated again.** Commit the public-key change through a
   pull request.
2. Decide on code signing: either configure `VPK_SIGN_ARGS` (Windows
   Authenticode or Azure Trusted Signing) and `MACOS_SIGN_TEMPLATE`
   (Developer ID + notarization) secrets, or accept labelled unsigned
   builds for now.
3. Make the repository public when ready (see
   `docs/go-public-checklist.md`). Until then the update feed and the
   default catalog URL answer 404/403, which every client treats as
   "feed unavailable" - quiet, no prompts.
4. Rotate the personal access token that was pasted into a chat; it is
   compromised by definition.
5. Enable branch protection on `main` (see the go-public checklist).

## The preflight (run before every release)

```
scripts/release-preflight.sh          # Linux/macOS
scripts/release-preflight.ps1         # Windows
```

A plain-language PASS/FAIL list: the catalog key is not the placeholder,
the signing secret exists, code signing is configured (or it says
plainly that Windows will warn about unsigned builds), the repository
visibility versus the update feed, the licence, the CHANGELOG entry and
version format, a clean working tree, and CI green on the commit you
are about to tag. Fix every FAIL before tagging.

## The beta rehearsal (recommended before the first stable release)

The full promise - update feed, component downloads, the first run -
is proven against a beta channel before any stable user sees it:

1. Tag `v0.X.Y-beta.1` and push the tag. The release workflow packs the
   `-beta` channels and publishes the pre-release.
2. Install the beta Setup on a clean machine and run the first run:
   the wizard provisions, the component downloads once, the managed
   database starts.
3. In the app's Settings > Updates, switch the channel to **Beta**
   (or run `EnJiin update check --channel beta`).
4. Tag `v0.X.Y-beta.2` with a small, visible change (a CHANGELOG line
   is enough) and push it.
5. Open the app, confirm it finds beta.2 and updates to it, keeping the
   components it already downloaded (Settings > Storage shows the same
   trees and sizes before and after).
6. Only then tag the stable `v0.X.Y` release.

If step 5 fails, the beta channel absorbed the problem and no stable
user is affected.

## Nightly channel

On every push to `main`, [nightly.yml](.github/workflows/nightly.yml)
publishes `X.Y.Z-nightly.N` pre-releases on the `-nightly` channels and
keeps the newest 7. Nothing to do manually.

## Local packing (what CI does)

```
dotnet tool restore                                            # vpk 1.2.161, CycloneDX
dotnet publish src/GameStudio.Desktop -c Release -r linux-x64 --self-contained true -o publish/linux-x64
scripts/release/pack-linux.sh 0.2.1 linux publish/linux-x64 releases
# Windows (on a Windows machine):
powershell -File scripts/release/pack-windows.ps1 -Version 0.2.1 -Channel win -PackDir publish/win-x64 -OutputDir releases -Framework net10.0-x64-runtime -Msi
```

Building the catalog locally:
```
dotnet run --project tools/GameStudio.CatalogBuilder -- \
  --sources tools/GameStudio.CatalogBuilder/catalog-sources.json \
  --manifest src/GameStudio.Desktop/components.manifest.json \
  --output component-catalog.json --cache .catalog-cache
dotnet run --project tools/GameStudio.CatalogSigner -- sign component-catalog.json component-catalog.json.sig --key signing-key.txt
```
