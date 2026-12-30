# Deploying EnJiin (for users and IT)

How the application lands on a machine and where it keeps its data.

## Install

- **Windows x64 (primary)**: run `EnJiin-win-Setup.exe`. The installer
  is one-click by design: it asks no questions, installs per-user (no
  administrator rights) to `%LocalAppData%\EnJiin`, adds Start Menu
  and Desktop shortcuts, shows the product splash while it works, and
  launches the app. It bundles both prerequisites - the .NET 10 x64
  runtime and the Visual C++ 2022 Redistributable x64 that the native
  SkiaSharp/ANGLE and PostgreSQL binaries need - and installs each
  only when missing (ADR 0008, ADR 0019). The questions that matter -
  where data lives and what may be downloaded - belong to the
  first-run wizard, which opens on the first launch. Scripted
  installs use the documented flags: `--silent` (no dialogs, no
  auto-launch), `--installto <dir>`, `--verbose`, `--log <file>`.
  Locked-down or offline machines: use `EnJiin-win-sc-Setup.exe`
  (self-contained, zero prerequisites). IT-managed machines: the MSI
  installs machine-wide (`--instLocation PerMachine`;
  `VELOPACK_INSTALLDIR` overrides the directory). Every release and
  nightly build has been installed and started by the packaged-GUI
  smoke tests before it was published (ADR 0018).
- **Linux x64 (experimental)**: make `EnJiin.AppImage` executable and
  run it. The AppImage bundles the product icon for the desktop
  entry; no prerequisites - the package is self-contained.
- **macOS (experimental)**: run the `EnJiin-osx-arm64-Setup.pkg`
  (the portable zip works too). The .pkg asks where to install.

Uninstall removes the application files only. The workspace, the
component store and the database state live outside the app folder and
are kept; the uninstaller asks whether to remove them too (default:
keep). Never deleted: your workspace.

## First run

The app starts, resolves its data locations (see below) and provisions
what the selected database mode needs:

- **Managed database (default)**: a private PostgreSQL 17 cluster under
  the state root - loopback-only, random port, passwords generated at
  install and stored in the OS credential store. If a PostgreSQL is
  already installed, the wizard's Components step finds it (see below)
  and offers to use it for the private cluster; the installed server
  and its data are never touched.
- **External database**: enter your server's connection string; zero
  components are needed (the docker compose workflow).

### How the wizard's Components step works

Every build carries a signed list of the packages it can download (the
baseline catalog, ADR 0020), so a download is offered whenever the
machine has internet access - it never depends on a GitHub release
being marked "latest" or on the vendor's website being reachable.

For each requirement the step searches the machine - registry (HKLM
and HKCU, 64 and 32 bit), `PGBIN`/`PGHOME`/`PGROOT`, Program Files and
per-user folders, scoop/Chocolatey/winget locations, other drives,
the `PATH`, and folders remembered from earlier choices - and lists
**every location searched** ("Where I looked") and **every
installation found**, with the version read from the executable and
its fit (usable, too old, too new, wrong major for the existing data,
not runnable). The choices per requirement, always in this order:

1. **Use what was found** - one click per usable installation.
2. **Point at a folder** - typed or picked; the step validates it live
   and says exactly what it looked for there.
3. **Download** - into the managed components store by default, or
   any folder you choose; the exact size, the free space there and a
   consent checkbox are shown before anything moves. The download
   verifies the archive's SHA-256 against the signed list before
   extraction and health-checks the binaries afterwards. A download
   that lands in your own folder becomes the component's location;
   EnJiin never modifies it again.
4. **Import an offline bundle** - a zip file plus its version, no
   network needed.
5. **Advanced: a specific address and its SHA-256** - for machines
   whose catalog or mirrors are unreachable; the hash is mandatory
   and nothing is extracted before it verifies.

A machine without a usable PostgreSQL and without a downloadable
archive for its platform (Linux today) still gets a truthful row: the
other options, and a statement of what was searched.

## Where data lives

| Location | Default | Contents |
| --- | --- | --- |
| Anchor | `<per-user local data>/EnJiinData` (Windows: `%LOCALAPPDATA%\EnJiinData`, macOS: `~/Library/Application Support/EnJiinData`, Linux: `~/.local/share/EnJiinData`) | only `bootstrap.json`, the pointer naming the three roots below (ADR 0015) |
| State root | `<anchor>/state` | settings, logs, the managed database cluster, update state, crash reports (`crash-reports/`) |
| Components root | `<anchor>/components` or policy | the managed component store (`postgresql/17.12.0/...`) |
| Workspace | Documents/EnJiin | your game projects |

An update replaces **only the application folder**; none of the three
locations above is touched, so updates never lose data or re-download
components that still satisfy the app's requirements (R4).

## Command line

```
EnJiin components list            # what is installed, versions, paths, sizes
EnJiin components verify [id]     # run health checks
EnJiin components scan [id]       # the machine scan the wizard shows: every location searched,
                                   #   every installation found with its fit, and the catalog in use
EnJiin components install         # reconcile with the catalog (downloads what is missing)
EnJiin components import <id> <version> <path> <entry-point>   # offline import
EnJiin components gc              # remove unreferenced old versions
EnJiin update check               # is a newer release out? (never needs a display)
EnJiin update download            # fetch the newest release of the channel
EnJiin update apply [--no-restart]# apply it, restarting or on the next exit
EnJiin update status              # installed version, channel, mode, last check
EnJiin diagnose                   # versions, storage, policy, component status, update state, log path
EnJiin --first-run --accept-defaults    # unattended first run: the setup wizard's own view models run headlessly with the defaults (the command line is the explicit consent), provisions storage, components and the database, then exits; exit 0 when set up or already set up, 1 when it failed
EnJiin --offline                        # no network this session
```

Update options: `--channel stable|beta|nightly` (default: the configured
channel), `--json` for one machine-readable document per command, and
`--no-restart` on apply for scripted runs. Exit codes are stable:
`0` done, `1` failed (feed unavailable, download failed, offline or
disabled by policy), `2` usage, `3` update available (check),
`4` this copy is not an installed application. The update commands
use the same feed, channel and policy as the application itself; the
feed can only be redirected through the machine policy (ADR 0011).

## Restricted networks

Machine policy (see `docs/it-admin-guide.md`) can force the update
mode, channel and feed URL, a component mirror, storage roots, pinned
component versions and a proxy. Fully air-gapped: set the policy
offline, install components via `components import` from a bundle
(catalog JSON plus archives), and updates simply stay off.

## Troubleshooting

`EnJiin diagnose` prints everything support needs. The startup failure
window offers recovery: switch the database mode, enter an external
connection string, or point at an existing PostgreSQL directory.
