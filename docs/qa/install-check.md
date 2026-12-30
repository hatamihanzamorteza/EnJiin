# The Windows install check (eight steps, two minutes)

What a human does on a clean Windows machine after a release is cut,
and what "good" looks like at every step. The same steps run
automatically on every pull request and before every nightly or
release publish (the packaged-GUI smoke test,
`scripts/smoke/windows.ps1`); this page is for the times a person
wants to see it with their own eyes.

You need: a Windows x64 machine (a fresh VM is ideal), the `Setup.exe`
of the build you are checking, and nothing else - the installer
bundles every prerequisite it may need.

1. **Download and run the installer.** Open the release page, download
   `EnJiin-win-Setup.exe` and double-click it. Expect: no security
   prompts beyond the standard SmartScreen notice for unsigned
   builds, and *no questions at all* - the installer is one-click by
   design (ADR 0019). A small splash with the EnJiin logo shows while
   it works, the app opens when it is done.

2. **Check the shortcuts.** Look at the Desktop and the Start Menu:
   both have an "EnJiin" shortcut whose icon is the EnJiin logo, not
   the generic application icon. (This is exactly what was broken in
   the nightly that shipped without an icon resource; CI now fails a
   build whose installed executable or shortcuts lack the icon.)

3. **Watch the first launch.** The app opens a small "EnJiin" splash
   window with the version and a moving progress bar, then the
   first-run wizard appears. On a clean machine you should see
   "Set up EnJiin" - never a silent empty desktop, never a crash
   dialog:

   ![The first-run wizard as CI captured it on a clean profile](media/install-check-wizard.png)

4. **Read the wizard's first screen.** It is "Step 1 of 5 - Welcome"
   and it promises that nothing is written or downloaded until the
   last step's confirmation. Click **Next** and answer the storage
   location questions (the defaults are fine for a check machine).

5. **Answer the component and database questions.** Keep "managed"
   PostgreSQL (the wizard downloads it on demand) or point at an
   existing installation; either path is part of the check. Confirm
   the last step and wait for provisioning to finish.

6. **Check the main window.** The full application opens with the
   dashboard. The title bar and the taskbar show the EnJiin logo.
   Leave it open for a minute: no crash report dialog appears, and
   `%LOCALAPPDATA%\EnJiinData\<...>\crash-reports` does not exist.

7. **Close and relaunch.** Close the window, then double-click the
   desktop shortcut again. The app starts straight into the main
   window (the wizard does not return), the data from step 5 is
   still there.

8. **Uninstall.** Settings > Apps > Installed apps > EnJiin >
   Uninstall. The application files in `%LOCALAPPDATA%\EnJiin` are
   removed; the EnJiinData folder (state, database, components,
   workspace) survives and the uninstaller asks before touching it.

If any step looks wrong, the automated proof should have caught it -
file it as a release blocker and include the step number.
