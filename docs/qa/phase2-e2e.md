# What still needs a human

The update promise itself - install, update, keeping the heavy
components - is proven by machines on every dry run:
`.github/workflows/e2e.yml` installs real packages on windows-latest,
ubuntu-latest and macos-latest and asserts the six scenarios with file
hashes, timestamps and the feed's request log (the exact list lives in
`scripts/e2e/README.md`). The component machinery (downloads, resume,
mirrors, hash verification, atomic installs, signatures, the
provisioner) is covered by the automated suites in
`GameStudio.Components.Tests` and `GameStudio.Infrastructure.Tests`
against a real local HTTP server.

What automation still cannot see is a desktop session and a real user
machine. These three checks stay manual, each a few minutes:

## M1 - Second launch brings the window to the front

1. Start EnJiin and wait for the main window.
2. Minimise the window.
3. Launch a second instance of the same build from a terminal.
4. Expected: the second process exits immediately, the first window is
   restored from minimised and brought to the front. No second window
   appears, no error dialog.
5. Repeat without minimising: the window must come to the front.

PASS when the window is restored and focused both times; FAIL when
nothing happens or a second window opens.

## M2 - Discovery against a real PostgreSQL installation

Run EnJiin on a machine with PostgreSQL installed by the official
installer, in managed database mode. Expected: the startup log shows
`Component 'postgresql': <version> via External` with a note naming the
source (the EDB registry on Windows, a globbed version folder on
Linux, Postgres.app or Homebrew on macOS), and the app reaches the
dashboard without downloading anything. The stub-based automated runs
cannot prove discovery against real installers.

## M3 - Reuse does not touch the installed server (R5 guard)

After M2, while EnJiin runs, verify the machine's own PostgreSQL
service (if any) is still stopped / unchanged, and that no new data
directory exists under the PostgreSQL install root. The managed
cluster lives under EnJiin's state root only. Automated equivalents
hash the pre-installed files, but only a human can check a real
installation's service state.
