# Deploying EnJiin (for users and IT)

How the application lands on a machine and where it keeps its data.

## Install

- **Windows x64 (primary)**: run `EnJiin-win-Setup.exe`. Installs
  per-user (no administrator rights), adds Start Menu and Desktop
  shortcuts, and appears in Add/Remove Programs. The installer checks
  for a .NET 10 x64 runtime and installs one only when missing (ADR
  0008). Locked-down or offline machines: use
  `EnJiin-win-sc-Setup.exe` (self-contained, zero prerequisites).
  IT-managed machines: the MSI installs machine-wide.
- **Linux x64 (experimental)**: make `EnJiin.AppImage` executable and
  run it.
- **macOS (experimental)**: open the osx zip, drag to Applications.

Uninstall removes the application files only. The workspace, the
component store and the database state live outside the app folder and
are kept; the uninstaller asks whether to remove them too (default:
keep). Never deleted: your workspace.

## First run

The app starts, resolves its data locations (see below) and provisions
what the selected database mode needs:

- **Managed database (default)**: a private PostgreSQL 17 cluster under
  the state root - loopback-only, random port, passwords generated at
  install and stored in the OS credential store. If a PostgreSQL 16.4+
  is already installed (registry, Program Files, PATH, Homebrew,
  Postgres.app...), its binaries are reused for the private cluster;
  the installed server and its data are never touched.
- **External database**: enter your server's connection string; zero
  components are needed (the docker compose workflow).

## Where data lives

| Location | Default | Contents |
| --- | --- | --- |
| State root | OS standard (Windows: `%LOCALAPPDATA%\EnJiin`, macOS: `~/Library/Application Support/EnJiin`, Linux: `~/.local/share/EnJiin`) | settings, logs, the managed database cluster, update state |
| Components root | `<state root>/../components` or policy | the managed component store (`postgresql/17.12.0/...`) |
| Workspace | Documents/EnJiin | your game projects |

An update replaces **only the application folder**; none of the three
locations above is touched, so updates never lose data or re-download
components that still satisfy the app's requirements (R4).

## Command line

```
EnJiin components list            # what is installed, versions, paths, sizes
EnJiin components verify [id]     # run health checks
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
