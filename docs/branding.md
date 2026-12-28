# Branding and naming

The product's name, casing and file names are part of its promises:
update feeds, component catalogs and support instructions all quote
them, so they are written down once here. When a string names the
product, use exactly these forms.

## The name

- The product is **EnJiin** - capital E, capital J, three more letters.
  Never "Enjiin", "ENJIIN" (except where a trademark-style lockup
  explicitly demands it), "EnJiin Studio" or "the EnJiin application".
  In a sentence, "EnJiin" alone reads naturally: "EnJiin downloads the
  components it needs."
- The tagline and descriptive phrase: **a desktop application for the
  pre-production phase of game development** (projects, characters,
  world entries, a local database).
- The internal code namespaces stay `GameStudio.*` (a deliberate
  separation: the codebase has one name, the product another). Never
  expose "GameStudio" in user-facing strings, file names, channels,
  feeds or URLs; it appears only in source, package references and
  architecture tests.

## User-visible names and strings

- Executable: `EnJiin` on every platform (`EnJiin.exe` on Windows).
- Process/listener identity, single-instance slot and log folder:
  `EnJiin` / `EnJiinData` (see ADR 0015 for the storage names).
- In UI text the product is referred to as "EnJiin"; sentences name it
  once and then use "it", like a person's name in a manual.
- CLI usage lines read `EnJiin <command>`, for example
  `EnJiin update check --channel beta`, `EnJiin database upgrade-plan`.
- Installer display name: **EnJiin** (Windows Add/Remove Programs,
  macOS package identity, Linux desktop-entry name).
- The wordmark and icon assets live in `src/GameStudio.Desktop/Assets`
  and ship inside the installer; the same art is used for the shortcut
  icons and the release page. Do not restyle per release.

## Release artifact names

| Artifact | Name |
| --- | --- |
| Windows primary Setup | `EnJiin-win-Setup.exe` |
| Windows self-contained Setup | `EnJiin-win-sc-Setup.exe` |
| Windows MSI | `EnJiin-win-MSI.msi` (machine-wide) |
| Windows arm64 Setup | `EnJiin-win-arm64-Setup.exe` (experimental) |
| macOS packages | produced by vpk for `osx` (x64) and `osx-arm64` channels (experimental) |
| Linux AppImage | `EnJiin-linux-x64.AppImage` |
| Compliance | `checksums.txt`, `sbom.json`, `THIRD-PARTY-NOTICES.txt` (also inside every installer) |

Release titles: "EnJiin X.Y.Z", "EnJiin X.Y.Z-beta.N" (pre-releases),
"EnJiin Nightly X.Y.Z" (automated builds, explicitly labelled "not for
general use"). Tags: `vX.Y.Z`, `vX.Y.Z-beta.N`, `nightly-X.Y.Z`.

## Update channels

Channel names are identifiers - lowercase, exact, never translated:

`win` (primary, framework-dependent), `win-sc` (self-contained),
`win-arm64`, `osx` (x64), `osx-arm64`, `linux`, each with a `-beta`
variant; the nightly channel reuses the base names with nightly
versions. Users pick Stable, Beta or Nightly in Settings; the channel
identifiers themselves stay technical.

## What never carries the product name

- Component catalog entries (`postgresql`, ...) - component ids are
  technology names, not product names.
- Machine-policy keys and environment variables use the `ENJIIN_`
  prefix in caps (`ENJIIN_STATE_ROOT`, ...), which is conventional for
  environment identifiers and not a restyling of the wordmark.
- The test stub binary is `enjiin-stub-postgres` (lowercase: a build
  tool, not a product surface).

## Ownership

A pull request that introduces a new user-visible name (a command, a
channel, an artifact, a folder name) updates this page in the same
commit, so the next person does not have to guess.
