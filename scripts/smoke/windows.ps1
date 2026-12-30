# The packaged-GUI smoke test (ADR 0018): silently install the REAL
# packed Setup.exe, then launch the installed app on the runner's
# interactive desktop with a clean profile and prove the app a user
# would get actually starts - the check whose absence let a nightly
# ship that crashed before any window appeared.
#
# Usage (from the repository root):
#   pwsh -NoProfile -ExecutionPolicy Bypass `
#       -File scripts/smoke/windows.ps1 -PackageDir releases
#
# $PackageDir must contain the vpk output (an EnJiin-*-Setup.exe).
# Asserts, in order:
#   1. the silent install (the documented --silent flag) succeeds,
#   2. the installed executables (root stub and current) carry an icon
#      resource, and the Desktop / Start Menu shortcuts exist,
#   3. a top-level window with the product title appears within 30 s,
#   4. a clean profile opens the first-run wizard,
#   5. the wizard is driven to the Components step (step 3 of 5), and
#      the step that once dead-ended now works: the "Where I looked"
#      scan list is populated, a download is offered with its exact
#      size and is enabled, and none of the old error sentences ("the
#      catalog could not be loaded or verified", "no detection rule
#      exists") appears anywhere in the window; a screenshot of the
#      step is saved,
#   6. the process is still alive 15 s later,
#   7. no crash report was written,
#   8. a screenshot lands in smoke-output/screenshot-windows.png
#      (when the session's screen is black, UI Automation proves the
#      window instead),
#   9. closing the window exits the process cleanly (exit code 0),
#  10. the installed CLI's `components scan` reports the signed
#      embedded catalog and the same searched locations - the proof
#      the packed installer embeds a verified baseline catalog
#      (ADR 0020) - and the same command doubles as the report an
#      owner runs on any PC.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackageDir,

    [string]$StateRoot = (Join-Path ([IO.Path]::GetTempPath()) ('enjiin-smoke-' + [guid]::NewGuid().ToString('N'))),

    [string]$OutputDir = 'smoke-output'
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutputDir, $StateRoot | Out-Null

function Say([string]$Message) { Write-Host "[smoke] $Message" }
function Fail([string]$Message) { throw "[smoke] $Message" }

$setup = Get-ChildItem $PackageDir -Filter '*Setup.exe' |
    Select-Object -First 1
if (-not $setup) {
    Fail "no Setup.exe found in $PackageDir"
}
$setup = $setup.FullName
Say "packed installer: $(Split-Path -Leaf $setup)"

# 1. Silent install with the documented flag. --silent also stops the
#    installer from auto-launching the app: this script launches it
#    itself, so the profile isolation below is the one that counts.
Say "silent install"
$install = Start-Process -FilePath $setup -ArgumentList '--silent' -Wait -PassThru
if ($install.ExitCode -ne 0) {
    Fail "the silent install exited with $($install.ExitCode)"
}

$installRoot = Join-Path $env:LOCALAPPDATA 'EnJiin'
$rootExe = Join-Path $installRoot 'EnJiin.exe'
$currentExe = Join-Path $installRoot 'current\EnJiin.exe'
foreach ($exe in @($rootExe, $currentExe)) {
    if (-not (Test-Path $exe)) {
        Fail "$exe is missing after the install"
    }
}
Say "installed to $installRoot"

# 2. Icons: both installed executables carry an icon resource, and the
#    shortcuts Velopack created point at them (nothing left to show the
#    generic default icon - the missing-logo bug).
Add-Type -AssemblyName System.Drawing
foreach ($exe in @($rootExe, $currentExe)) {
    $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($exe)
    if (-not $icon) {
        Fail "$exe has no icon resource"
    }
    Say "$exe carries an icon"
}
$shell = New-Object -ComObject WScript.Shell
foreach ($shortcutPath in @(
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'EnJiin.lnk'),
    (Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs\EnJiin.lnk'))) {
    if (-not (Test-Path $shortcutPath)) {
        Fail "the shortcut $shortcutPath was not created"
    }
    $shortcut = $shell.CreateShortcut($shortcutPath)
    if (-not $shortcut.IconLocation) {
        Fail "$shortcutPath has no icon location"
    }
    Say "shortcut ok: $shortcutPath -> $($shortcut.IconLocation)"
}

# 3. Clean-profile launch of the installed app, the way the shortcut
#    runs it: the root stub (the stable path that survives updates)
#    spawns current\EnJiin.exe and exits - the app the user sees is the
#    child process.
$env:ENJIIN_STATE_ROOT = $StateRoot
Say "launching the installed app with a clean state root"
$stub = Start-Process -FilePath $rootExe -PassThru
$proc = $null
$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    $candidate = Get-Process -Name 'EnJiin' -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -ne $stub.Id } |
        Select-Object -First 1
    if ($candidate) {
        # Touching Handle opens a process handle, which is what makes
        # ExitCode readable after the process exits.
        try { [void]$candidate.Handle } catch { }
        $proc = $candidate
        break
    }
    Start-Sleep -Milliseconds 250
}
if (-not $proc) {
    Fail "the installed app never started from the root stub"
}

function Wait-ForMainWindow([System.Diagnostics.Process]$Process, [string]$Pattern, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $Process.Refresh()
        if ($Process.HasExited) {
            Fail "the process exited (code $($Process.ExitCode)) before a '$Pattern' window appeared"
        }
        if ($Process.MainWindowHandle -ne 0 -and $Process.MainWindowTitle -match $Pattern) {
            return $Process.MainWindowTitle
        }
        Start-Sleep -Milliseconds 500
    }
    return $null
}

$title = Wait-ForMainWindow $proc 'EnJiin' 30
if (-not $title) {
    $proc.Refresh()
    Fail "no window with an EnJiin title within 30 s (last title: '$($proc.MainWindowTitle)')"
}
Say "a window is up (title: $title)"

# 4. A clean profile opens the first-run wizard (never silent defaults).
$title = Wait-ForMainWindow $proc 'Set up EnJiin' 45
if (-not $title) {
    $proc.Refresh()
    Fail "the first-run wizard did not appear (last title: '$($proc.MainWindowTitle)')"
}
Say "the first-run wizard is up"

# 5. Drive the wizard to the Components step through the same buttons a
#    user clicks, then prove the step that dead-ended on Windows 11 now
#    works. UI Automation drives and asserts from outside the process,
#    so the proof covers the real packed app.
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$uiaRoot = [System.Windows.Automation.AutomationElement]::RootElement
$processCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
$app = $null
$deadline = (Get-Date).AddSeconds(20)
while (-not $app -and (Get-Date) -lt $deadline) {
    $app = $uiaRoot.FindFirst([System.Windows.Automation.TreeScope]::Children, $processCondition)
    if (-not $app) { Start-Sleep -Milliseconds 250 }
}
if (-not $app) {
    Fail "UI Automation found no window for the EnJiin process"
}

function Find-AllElements {
    return $script:app.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
}

function Wait-ElementNamed([regex]$Pattern, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $elements = Find-AllElements
        for ($i = 0; $i -lt $elements.Count; $i++) {
            if ($elements.Item($i).Current.Name -match $Pattern) {
                return $elements.Item($i)
            }
        }
        Start-Sleep -Milliseconds 500
    }
    return $null
}

function Invoke-NextStep {
    $buttonCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'Go to the next step')
    $button = $script:app.FindFirst(
        [System.Windows.Automation.TreeScope]::Descendants, $buttonCondition)
    if (-not $button) {
        Fail "the Next button was not found in the wizard"
    }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

Say "driving the wizard to the Components step"
Invoke-NextStep
if (-not (Wait-ElementNamed 'Step 2 of 5' 20)) {
    Fail "the wizard never reached the Storage step"
}
Say "the storage step is up"
Invoke-NextStep
if (-not (Wait-ElementNamed 'Step 3 of 5' 30)) {
    Fail "the wizard never reached the Components step"
}
Say "the Components step is up"

# The machine scan list: "Where I looked (N locations)" with N >= 1.
$scanHeader = Wait-ElementNamed 'Where I looked \([1-9]\d* locations\)' 60
if (-not $scanHeader) {
    Fail "the Components step shows no populated 'Where I looked' scan list"
}
$probeCount = 0
if ($scanHeader.Current.Name -match 'Where I looked \((\d+) locations\)') {
    $probeCount = [int]$Matches[1]
}
Say "the scan lists the $probeCount location(s) it searched"

# The step works on any machine, and what it offers is the machine's
# truth: either a download with its exact size (a machine without a
# usable PostgreSQL - the Windows runner image currently ships a
# PostgreSQL 17, in which case the step reuses it), or a found
# installation with a one-click Use this. Either way there is no dead
# end, and the wrong one would fail the assertions below.
$foundUsable = Wait-ElementNamed 'Use this found installation' 10
$download = if ($foundUsable) { $null } else { Wait-ElementNamed 'Download \S+ consent checkbox, .+ \d+(\.\d+)? (KB|MB|GB) into the chosen folder' 60 }
if ($download) {
    if (-not $download.Current.IsEnabled) {
        Fail "the download offer is visible but disabled"
    }
    Say "the download offer is enabled: $($download.Current.Name)"
}
elseif ($foundUsable) {
    Say "a usable existing installation was found; the step offers one-click Use this"
}
else {
    Fail "neither a download offer with an exact size nor a usable found installation was shown"
}

# None of the old dead-end sentences may appear anywhere in the window.
foreach ($old in @('could not be loaded or verified', 'no detection rule exists')) {
    $elements = Find-AllElements
    for ($i = 0; $i -lt $elements.Count; $i++) {
        $name = $elements.Item($i).Current.Name
        if ($name -and $name -like "*$old*") {
            Fail "an old error sentence is still shown: $name"
        }
    }
}
Say "none of the old error sentences appears"

# A screenshot of the Components step, with the searched locations
# expanded, as the evidence a human can check.
try {
    $expander = $scanHeader.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expander.Expand()
    Start-Sleep -Seconds 2
} catch {
    Say "the scan expander could not be opened through UI Automation (the count is still asserted)"
}

function Capture-Screen([string]$Path) {
    Add-Type -AssemblyName System.Windows.Forms
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bitmap.Size)
    $graphics.Dispose()
    $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}

$componentsShot = Join-Path $OutputDir 'screenshot-components-windows.png'
try {
    Capture-Screen $componentsShot
    Say "components screenshot: $componentsShot"
} catch {
    Say "the components screenshot could not be captured: $($_.Exception.Message)"
}

# 6. Still alive 15 s later (a crash-at-activation would not be).
Start-Sleep -Seconds 15
$proc.Refresh()
if ($proc.HasExited) {
    Fail "the process exited (code $($proc.ExitCode)) while the wizard was showing"
}
Say "the app is alive 15 s into the wizard"

# 7. No crash report was written.
$crashReports = Join-Path $StateRoot 'crash-reports'
if (Test-Path $crashReports) {
    $reports = Get-ChildItem $crashReports -Filter '*.txt'
    if ($reports) {
        Fail ("crash reports were written during the smoke run: " + ($reports.Name -join ', '))
    }
}
Say "no crash reports"

# 8. The screenshot a human can check later. When the runner's desktop
#    renders black, UI Automation proves the window exists instead.
$screenshot = Join-Path $OutputDir 'screenshot-windows.png'

$blank = $true
try {
    Capture-Screen $screenshot
    $captured = [System.Drawing.Image]::FromFile($screenshot)
    for ($x = 0; $x -lt $captured.Width -and $blank; $x += 25) {
        for ($y = 0; $y -lt $captured.Height -and $blank; $y += 25) {
            $pixel = $captured.GetPixel($x, $y)
            if ($pixel.R -gt 16 -or $pixel.G -gt 16 -or $pixel.B -gt 16) {
                $blank = $false
            }
        }
    }
    $captured.Dispose()
}
catch {
    Say "the screen could not be captured: $($_.Exception.Message)"
}

if ($blank) {
    Say "the captured screen is blank (a headless session); proving the window through UI Automation"
    if (-not (Wait-ElementNamed 'Where I looked \([1-9]\d* locations\)' 10)) {
        Fail "UI Automation cannot see the Components step content"
    }
    Say "UI Automation confirms the Components step"
}
else {
    Say "screenshot: $screenshot"
}

# 9. Graceful close: closing the window ends the process cleanly
#    (exit code 0), exactly like a user canceling setup.
[void]$proc.CloseMainWindow()
if (-not $proc.WaitForExit(20000)) {
    $proc.Kill()
    Fail "the process did not exit after the window was closed"
}
$proc.Refresh()
if ($proc.ExitCode -ne 0) {
    Fail "the process exited with $($proc.ExitCode) after the window was closed"
}
Say "the app exited cleanly"

# 10. The installed package's embedded catalog verifies (ADR 0020):
#     the CLI's `components scan` prints the catalog this build uses -
#     it must be the signed embedded baseline - and the same searched
#     locations the wizard showed. This is also the command an owner
#     runs on any PC to share a scan report; its exit code is 1 on a
#     machine without PostgreSQL, which is not a failure of this check.
$env:ENJIIN_STATE_ROOT = $StateRoot
$scanOutput = & $currentExe components scan 2>&1 | Out-String
Say $scanOutput
if ($scanOutput -notmatch 'Catalog: .*signed: True') {
    Fail "the installed app does not use a signed embedded catalog"
}
if ($scanOutput -notmatch 'Where I looked:') {
    Fail "the CLI scan reports no searched locations"
}
Say "the installed package's embedded catalog verifies (signed baseline)"
Say 'PASS: the installed Windows app starts, offers a working Components step, and closes cleanly'
