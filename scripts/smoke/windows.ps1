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
#   5. the process is still alive 15 s later,
#   6. no crash report was written,
#   7. a screenshot lands in smoke-output/screenshot-windows.png
#      (when the session's screen is black, UI Automation proves the
#      window instead),
#   8. closing the window exits the process cleanly (exit code 0).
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

# 5. Still alive 15 s later (a crash-at-activation would not be).
Start-Sleep -Seconds 15
$proc.Refresh()
if ($proc.HasExited) {
    Fail "the process exited (code $($proc.ExitCode)) while the wizard was showing"
}
Say "the app is alive 15 s into the wizard"

# 6. No crash report was written.
$crashReports = Join-Path $StateRoot 'crash-reports'
if (Test-Path $crashReports) {
    $reports = Get-ChildItem $crashReports -Filter '*.txt'
    if ($reports) {
        Fail ("crash reports were written during the smoke run: " + ($reports.Name -join ', '))
    }
}
Say "no crash reports"

# 7. The screenshot a human can check later. When the runner's desktop
#    renders black, UI Automation proves the window exists instead.
$screenshot = Join-Path $OutputDir 'screenshot-windows.png'
Add-Type -AssemblyName System.Windows.Forms
$bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
$bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bitmap.Size)
$graphics.Dispose()

$blank = $true
for ($x = 0; $x -lt $bitmap.Width -and $blank; $x += 25) {
    for ($y = 0; $y -lt $bitmap.Height -and $blank; $y += 25) {
        $pixel = $bitmap.GetPixel($x, $y)
        if ($pixel.R -gt 16 -or $pixel.G -gt 16 -or $pixel.B -gt 16) {
            $blank = $false
        }
    }
}
$bitmap.Save($screenshot, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()

if ($blank) {
    Say "the captured screen is blank (a headless session); proving the window through UI Automation"
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty,
        $proc.Id)
    $windows = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $condition)
    if ($windows.Count -eq 0) {
        Fail "UI Automation found no window for the EnJiin process"
    }
    $names = for ($i = 0; $i -lt $windows.Count; $i++) { $windows.Item($i).Current.Name }
    if (-not ($names -match 'Set up EnJiin')) {
        Fail "UI Automation found the windows ($($names -join ', ')) but not the wizard"
    }
    Say "UI Automation confirms the wizard window"
}
else {
    Say "screenshot: $screenshot"
}

# 8. Graceful close: closing the window ends the process cleanly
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
Say 'PASS: the installed Windows app starts, shows the wizard and closes cleanly'
