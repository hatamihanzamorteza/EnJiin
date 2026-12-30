# End-to-end update proof

These scripts install real EnJiin packages on a real machine and drive
the whole update promise with the headless CLI (ADR 0011):

- `windows.ps1` - Windows x64, the primary target. Eight scenarios.
- `linux.sh` - the AppImage flow, experimental.
- `macos.sh` - the Setup.pkg flow, experimental.
- `stub-postgres/` - the fake PostgreSQL tool set the catalog serves
  (five tiny .NET executables named postgres, initdb, pg_ctl, psql and
  enjiin-stub-postgres that answer exactly what EnJiin asks of them -
  including a minimal wire-protocol server the stub pg_ctl launches, so
  the managed database and the real migrations run end to end; they run
  on the test machine only and never ship).
- `pad-zip.py` - pads every stub archive to one fixed byte size, so a
  newer stub minor is never larger than the one whose size the user's
  standing consent recorded.

Nothing test-aware exists in the product: the scripts use only the
shipped seams - the machine policy (feed redirect, catalog public key,
storage roots) and the CLI. Every run:

1. generates a throwaway Ed25519 key pair and signs a catalog that
   serves the stub PostgreSQL over FakeFeed (a real local HTTP server
   with range requests and a per-request log);
2. publishes and packs three real EnJiin versions (0.1.0, 0.1.1 and
   0.2.0 whose manifest requires a newer component minor) with the
   same vpk the release pipeline uses;
3. asserts with file hashes, timestamps and the feed's request log.

## The scenarios and their exact assertions

1. **Silent install and headless provisioning.** `Setup.exe --silent`
   installs 0.1.0 (the Setup's own `--help` output is printed first, so
   the log records the flags of the bundled Velopack version).
   `EnJiin components install` provisions from the signed catalog, and
   `components verify` reports healthy. Exactly one stub archive is
   downloaded. Every component file's hash and timestamp is recorded.
2. **An app update keeps the components.** After 0.1.1 is packed into
   the feed: `update check` exits 3 and names the version,
   `update download` exits 0, `update apply --no-restart` exits 0, the
   installed version becomes 0.1.1 (polled through `update status
   --json`). The component tree is byte-identical with unchanged
   timestamps, the workspace marker and the settings survive, and the
   feed log shows zero component downloads.
3. **A newer required component downloads side by side.** 0.2.0's
   manifest requires a component minor newer than 0.1.x needs; the
   feed publishes the newer stub. After the update, `components
   install` downloads only the newer version (exactly one stub
   request), installs it next to the old one, and the old version's
   files are unchanged. `components gc` keeps the previous version
   (the keep-newest-two rule); two imported older versions prove the
   collector removes everything older than the newest two
   unreferenced.
4. **A pre-installed PostgreSQL is reused.** With fresh roots, a stub
   PostgreSQL on PATH (and, on Windows, under the EDB registry key)
   is discovered, health-checked and used: `via External`, nothing
   downloaded, and the pre-existing installation's files are
   byte-identical afterwards - EnJiin never modifies an installation
   it did not create (R5).
5. **An unreachable feed is quiet.** With the feed pointed at a
   refused port, a 404 path and a non-routable address: `update check`
   exits 1 with one plain line, `diagnose` exits 0, nothing crashes.
6. **The unattended first run provisions a fresh machine.** With fresh
   roots, `EnJiin --first-run --accept-defaults` (the documented
   explicit consent) drives the first-run wizard's own view models
   headlessly: the defaults are validated and applied, the component
   downloads exactly once into the fresh store, the managed stub
   database starts, the migrations apply, the bootstrap pointer pins
   the roots and the settings record the completed first run; a second
   run is a no-op that downloads nothing.
7. **Uninstall removes the app only.** The silent uninstall through
   the Add/Remove Programs entry (Windows; removing the AppImage or
   the .app elsewhere) leaves the components byte-identical and the
   workspace in place.
8. **An update that needs a newer component downloads it under the
   standing consent the first run recorded.** A 0.3.0 build whose
   manifest requires PostgreSQL >=17.14 <18 (the same major, no more
   bytes than approved) updates the app of scenario 6; the update
   itself fetches no components, and the next launch - the `diagnose`
   command walks exactly the startup reconciliation - downloads
   exactly the newer stub, visibly with progress lines, keeping the
   previous version.

After the headless scenarios, the Windows and Linux jobs of
`.github/workflows/e2e.yml` run the packaged-GUI smoke test
(`scripts/smoke/`, ADR 0018) against the exact installer the scenarios
packed and updated to: the update loop's own package is silently
reinstalled and its GUI must start - window, first-run wizard, no
crash report, clean exit. The macOS job stays headless until its smoke
run stops being experimental.

## Running

```bash
# Windows (about 20 minutes; expects a machine it may own - it writes
# %ProgramData%\EnJiin\policy.json and refuses to start if a policy
# is already present)
pwsh scripts/e2e/windows.ps1

# Linux / macOS (about 15 minutes; needs sudo for /etc/enjiin/policy.json
# and /Library/Application Support/EnJiin/policy.json)
bash scripts/e2e/linux.sh
bash scripts/e2e/macos.sh
```

GitHub runs them through `.github/workflows/e2e.yml` (on demand, and
with every release dry run).
