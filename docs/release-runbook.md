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

1. CI on `phase2/installable-app` is green for the commit you want.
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

## One-time owner setup (not done yet - the automation cannot do these)

1. Generate the catalog signing key pair:
   `dotnet run --project tools/GameStudio.CatalogSigner -- keygen`
   - Embed the printed **public** key (64 hex) in
     `src/GameStudio.Desktop/ProductInfo.cs`
     (`CatalogPublicKey`), commit.
   - Add the **private** key (64 hex) as the repository secret
     `CATALOG_SIGNING_KEY` (Settings > Secrets and variables >
     Actions).
   - Keep an offline copy of the private key (password manager or
     air-gapped storage). **Never commit it.** Rotating it means a new
     release and every installed app trusting the new key.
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
