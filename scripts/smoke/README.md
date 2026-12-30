# The packaged-GUI smoke tests

These scripts are the answer to a process failure: the nightly channel
shipped a build whose very first window crashed, and every existing
check was green because none of them started the product. The smoke
tests pack (or receive) the real installer, install it and launch the
installed app on a real desktop session, then assert the things a user
notices: a window exists, it carries the product name, a clean profile
opens the first-run wizard, the wizard's Components step works (the
scan list is populated, a download is offered with its size), nothing
crashes, a screenshot proves it, and closing the window exits cleanly.

| Script | Where it runs | Input |
| --- | --- | --- |
| `windows.ps1` | `ci.yml` (every pull request, windows-latest), `nightly.yml`, `release.yml` smoke jobs, the `e2e.yml` update proof | a directory containing `EnJiin-*-Setup.exe` |
| `linux.sh` | `ci.yml` (every pull request, ubuntu-latest), `nightly.yml`, `release.yml` smoke jobs, the `e2e.yml` update proof | a directory containing `EnJiin-*.AppImage` |
| `macos.sh` | `ci.yml` weekly schedule and on demand (experimental) | a directory containing `EnJiin-*-Setup.pkg` |

## What each script asserts

1. **Windows** - the silent install (`Setup.exe --silent`, the
   documented flag) succeeds; the installed root stub and
   `current\EnJiin.exe` both carry an icon resource; the Desktop and
   Start Menu shortcuts exist and point at an icon; the app launches
   with a clean state root (`ENJIIN_STATE_ROOT`), a top-level window
   with the product title appears within 30 s, the first-run wizard
   opens, and the wizard is **driven to the Components step (step 3 of
   5) through the same Next buttons a user clicks** (UI Automation):
   the "Where I looked" scan list is populated, a download is offered
   with its exact size and is enabled, and none of the old error
   sentences ("the catalog could not be loaded or verified", "no
   detection rule exists") appears anywhere in the window; a
   screenshot of the step is saved; the process survives 15 s, no
   crash report exists in `<state root>\crash-reports`,
   `CloseMainWindow` exits with code 0, and the installed app's
   `components scan` reports the **signed embedded catalog** and the
   searched locations (ADR 0020). On a fork pull request the catalog
   cannot be signed, so the download assertions fail there by design -
   run the branch from this repository.
2. **Linux** - the AppImage bundles `.DirIcon` (the desktop-entry
   logo); the packed AppImage runs on a virtual display (`xvfb` with
   `openbox`), a window titled *EnJiin* appears within 30 s, the
   wizard opens on the clean profile and is **driven to the
   Components step with the keyboard** (Alt+Right, the documented
   navigation) - the window title names the current step, so the
   arrival is asserted and a screenshot of the step is kept; the
   process survives 15 s, no crash report exists, `import` saves a
   screenshot, closing the wizard window exits the process with code
   0, and the installed app's `components scan` reports the signed
   embedded catalog and the searched locations.
3. **macOS** (experimental) - the `.pkg` installs into
   `/Applications` with an icon resource; the binary launches with a
   clean profile; a window exists (System Events), the process
   survives 15 s, no crash report exists, `screencapture` saves a
   screenshot, and quitting works.

## Running locally

From the repository root, after packing into `releases/`:

```bash
# Linux
sudo apt-get install -y xvfb xdotool wmctrl imagemagick openbox
bash scripts/smoke/linux.sh releases

# Windows
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/smoke/windows.ps1 -PackageDir releases
```

Both scripts write their evidence (screenshot, state root) to
`smoke-output/`. The nightly and release workflows keep them running
against the exact packages the channel would publish - the publish
step waits for them. The e2e update proof runs them against the exact
installer its scenarios packed and updated to, after the headless
scenarios finish, so the channel that drove only the CLI can no longer
hide a GUI that cannot start.
