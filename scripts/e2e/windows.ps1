#!/usr/bin/env pwsh
# The end-to-end update proof on a Windows machine (docs/adr/0011).
#
# What it proves, with file hashes, timestamps and the feed's request
# log as evidence:
#
#   1. Silent install of 0.1.0 with the documented Setup.exe flags,
#      then headless provisioning: the signed catalog's stub PostgreSQL
#      component installs into the managed store and verifies healthy.
#   2. Publishing 0.1.1 and updating: the version becomes 0.1.1, every
#      component file is byte-identical, zero component downloads, the
#      workspace and the settings survive untouched.
#   3. Publishing 0.2.0 whose manifest needs a newer component minor:
#      only that component version downloads, side by side with the old
#      one; the store's garbage collector keeps the newest two
#      unreferenced versions and removes older ones.
#   4. A pre-installed fake PostgreSQL (on PATH and in the registry) is
#      discovered, health-checked and reused: nothing downloaded,
#      nothing modified in the installation EnJiin did not create.
#   5. An unreachable feed (connection refused, 404, timeout) is a quiet
#      failure: the update command exits 1 with one plain line, the
#      diagnostics exit 0, nothing crashes.
#   6. The unattended first run (--first-run --accept-defaults):
#      the wizard's own view models run headlessly against a fresh
#      state, download the component with the command line as the
#      explicit consent, start the managed stub database, apply the
#      migrations, write the bootstrap pointer and record the completed
#      first run; a second run is a no-op that downloads nothing.
#   7. Uninstalling removes the application and only the application:
#      components, workspace and state stay exactly where they were.
#
# The run uses only the shipped seams: the machine policy (feed
# redirect + catalog public key) and the CLI. No test hook exists in the
# product code. Run it from the repository root:
#
#   pwsh scripts/e2e/windows.ps1
#
# It takes about 20 minutes and expects a machine it may own (it writes
# %ProgramData%\EnJiin\policy.json and refuses to start if a policy is
# already present).
[CmdletBinding()]
param(
    [string]$RepoRoot = (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent),
    [string]$WorkDir = ''
)

$ErrorActionPreference = 'Stop'
if (-not $WorkDir) {
    $WorkDir = if ($env:RUNNER_TEMP) { Join-Path $env:RUNNER_TEMP 'enjiin-e2e' } else { Join-Path $RepoRoot '.e2e-work' }
}

$Port = 8756
$FeedUrl = "http://127.0.0.1:$Port"
$CatalogUrl = "$FeedUrl/component-catalog.json"
$script:AppExe = $null
$script:FeedProcess = $null
$script:PolicyFile = $null
$script:PolicyCreated = $false
$script:PublicKey = $null
$script:PrivateKeyFile = $null
$ManifestPath = 'src/GameStudio.Desktop/components.manifest.json'

function Say([string]$Message) { Write-Host "[e2e] $Message" }
function Fail([string]$Message) { throw "[e2e] $Message" }
function Assert-True([bool]$Condition, [string]$Message) { if (-not $Condition) { Fail $Message } }

function New-WorkDirs {
    New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null
    foreach ($name in 'feed', 'state-a', 'components-a', 'workspace-a', 'workspace-b', 'state-b', 'components-b', 'publish', 'catalog-cache', 'stub') {
        New-Item -ItemType Directory -Force -Path (Join-Path $WorkDir $name) | Out-Null
    }
}

function New-StubPostgres([string]$Version, [string]$OutputRoot) {
    Say "building the stub PostgreSQL $Version binaries"
    $bin = Join-Path $OutputRoot 'pgsql\bin'
    New-Item -ItemType Directory -Force -Path $bin | Out-Null
    # enjiin-stub-postgres is the name the e2e builds' detect rule looks
    # for, so the PostgreSQL pre-installed on the runners never matches.
    foreach ($tool in 'enjiin-stub-postgres', 'initdb', 'pg_ctl', 'psql', 'postgres') {
        dotnet publish (Join-Path $RepoRoot 'scripts/e2e/stub-postgres/StubPostgres.csproj') `
            -c Release -r win-x64 --self-contained false `
            "-p:AssemblyName=$tool" "-p:StubPostgresVersion=$Version" `
            -o (Join-Path $WorkDir "stub\$tool-$Version") | Out-Null
        if ($LASTEXITCODE -ne 0) { Fail "the stub $tool $Version did not publish" }
        Copy-Item (Join-Path $WorkDir "stub\$tool-$Version\$tool*") $bin
    }
    Get-ChildItem $bin -Filter '*.pdb' | Remove-Item
    # The archive layout mirrors the real EDB archives: pgsql/bin under
    # the extraction root, entry point pgsql/bin/enjiin-stub-postgres.exe.
    $zip = Join-Path $WorkDir "feed\stub-postgres-$Version-win-x64.zip"
    Compress-Archive -Path (Join-Path $OutputRoot 'pgsql') -DestinationPath $zip -Force
    Assert-True (Test-Path $zip) "the stub zip $zip was not written"
    Set-StubZipSize $zip
}

function Set-StubZipSize([string]$Zip) {
    # Every stub version's artefact is padded to one fixed byte size
    # (a zip comment appended past the end-of-central-directory record).
    # The standing consent records the size the user approved, and a
    # newer minor must not exceed it - so all stub versions must measure
    # exactly the same.
    $target = $script:StubZipBytes
    if (-not $target) {
        $natural = (Get-Item -LiteralPath $Zip).Length
        $script:StubZipBytes = [Math]::Ceiling($natural / 65536.0) * 65536
        $target = $script:StubZipBytes
        Say "stub archives padded to $target bytes"
    }

    $current = (Get-Item -LiteralPath $Zip).Length
    if ($current -gt $target) { Fail "the stub archive outgrew the fixed size $target" }
    $pad = [int]($target - $current)
    if ($pad -gt 0) {
        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $stream = [IO.File]::Open($Zip, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite)
        try {
            $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Update)
            try { $archive.Comment = 'x' * $pad } finally { $archive.Dispose() }
        } finally { $stream.Dispose() }
    }

    Assert-True ((Get-Item -LiteralPath $Zip).Length -eq $target) "the stub archive was not padded to $target"
}

function New-SourcesFile([string]$Version, [string]$Path) {
    $sources = [ordered]@{
        schemaVersion = 1
        sources = @(
            [ordered]@{
                id = 'postgresql'
                kind = 'service'
                version = $Version
                licence = 'PostgreSQL Licence (test stub for the end-to-end run)'
                archiveType = 'zip'
                description = 'Stub PostgreSQL tool set served by FakeFeed.'
                artefacts = @(
                    [ordered]@{
                        runtimeId = 'win-x64'
                        url = "$FeedUrl/stub-postgres-$Version-win-x64.zip"
                        entryPoint = 'pgsql/bin/enjiin-stub-postgres.exe'
                    }
                )
            }
        )
    }
    $sources | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Path
}

function New-Catalog([string[]]$Versions) {
    # The builder validates one version per sources file, so each version
    # is built on its own and the versions are merged into the served
    # catalog entry (the catalog format carries a versions array).
    foreach ($version in $Versions) {
        $one = Join-Path $WorkDir "sources-$version.json"
        New-SourcesFile $version $one
        dotnet run --project (Join-Path $RepoRoot 'tools/GameStudio.CatalogBuilder') -- `
            --sources $one `
            --manifest (Join-Path $RepoRoot $ManifestPath) `
            --output (Join-Path $WorkDir "catalog-$version.json") `
            --cache (Join-Path $WorkDir 'catalog-cache') | Write-Host
        if ($LASTEXITCODE -ne 0) { Fail "the catalog for $version did not build" }
    }

    $entry = $null
    foreach ($version in $Versions) {
        $document = Get-Content (Join-Path $WorkDir "catalog-$version.json") -Raw | ConvertFrom-Json
        if ($null -eq $entry) {
            $entry = $document.components[0]
        } else {
            $entry.versions = @($entry.versions) + @($document.components[0].versions)
        }
    }
    $merged = [ordered]@{ schemaVersion = 1; components = @($entry) }
    $mergedPath = Join-Path $WorkDir 'feed\component-catalog.json'
    $merged | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $mergedPath

    dotnet run --project (Join-Path $RepoRoot 'tools/GameStudio.CatalogSigner') -- `
        sign $mergedPath "$mergedPath.sig" --key $script:PrivateKeyFile | Write-Host
    if ($LASTEXITCODE -ne 0) { Fail "the catalog did not sign" }
    Say "catalog with PostgreSQL $($Versions -join ', ') published to the feed"
}

function New-ThrowawayKey {
    Say 'generating the throwaway catalog key'
    $output = (dotnet run --project (Join-Path $RepoRoot 'tools/GameStudio.CatalogSigner') -- keygen 2>&1 | ForEach-Object ToString) -join "`n"
    if ($LASTEXITCODE -ne 0) { Fail 'keygen failed' }
    $public = [regex]::Match($output, 'Public key[^:]*:\s*([0-9a-f]{64})').Groups[1].Value
    $private = [regex]::Match($output, 'Private key[^:]*:\s*([0-9a-f]{64})').Groups[1].Value
    Assert-True ($public -and $private) 'the keygen output did not parse'
    $script:PublicKey = $public
    $script:PrivateKeyFile = Join-Path $WorkDir 'throwaway.key'
    # Only the public half ever appears in the log.
    Set-Content -LiteralPath $script:PrivateKeyFile -Value $private
    Say "throwaway public key: $public"
}

function Write-Policy([string]$Feed, [string]$State, [string]$Components, [string]$Workspace) {
    New-Item -ItemType Directory -Force -Path (Join-Path $env:ProgramData 'EnJiin') | Out-Null
    $path = Join-Path $env:ProgramData 'EnJiin\policy.json'
    if (-not $script:PolicyCreated -and (Test-Path $path)) {
        Fail 'a machine policy already exists; this script must own the machine'
    }
    $policy = [ordered]@{
        schemaVersion = 1
        updateFeedUrl = $Feed
        componentCatalogUrl = $CatalogUrl
        catalogPublicKey = $script:PublicKey
        stateRoot = $State
        componentsRoot = $Components
        workspaceRoot = $Workspace
    }
    $policy | ConvertTo-Json | Set-Content -LiteralPath $path
    $script:PolicyFile = $path
    $script:PolicyCreated = $true
}

function Start-Feed {
    Say 'starting FakeFeed'
    dotnet build (Join-Path $RepoRoot 'tools/GameStudio.FakeFeed') -c Release | Out-Null
    if ($LASTEXITCODE -ne 0) { Fail 'FakeFeed did not build' }
    $dll = Join-Path $RepoRoot 'tools/GameStudio.FakeFeed/bin/Release/net10.0/GameStudio.FakeFeed.dll'
    $script:FeedProcess = Start-Process -FilePath 'dotnet' `
        -ArgumentList @($dll, '--root', (Join-Path $WorkDir 'feed'), '--port', "$Port") `
        -RedirectStandardOutput (Join-Path $WorkDir 'fakefeed.log') `
        -RedirectStandardError (Join-Path $WorkDir 'fakefeed.err.log') `
        -PassThru -WindowStyle Hidden
    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        if ($script:FeedProcess.HasExited) {
            Dump-Diagnostics
            Fail "FakeFeed exited immediately with code $($script:FeedProcess.ExitCode)"
        }
        try {
            # The probe fetches the real artefact: a 200 here proves the
            # listener, the root and the file all line up before anything
            # else depends on them.
            Invoke-WebRequest -Uri "$FeedUrl/stub-postgres-17.12.0-win-x64.zip" `
                -Method Get -UseBasicParsing -TimeoutSec 5 -OutFile (Join-Path $WorkDir 'probe.zip')
            return
        } catch {
            Start-Sleep -Milliseconds 500
        }
    }
    Dump-Diagnostics
    Fail 'FakeFeed did not serve the stub archive within 45 seconds'
}

function Dump-Diagnostics {
    Say '--- diagnostics --------------------------------------------------'
    foreach ($log in 'fakefeed.log', 'fakefeed.err.log') {
        $path = Join-Path $WorkDir $log
        if (Test-Path $path) {
            Say "--- $log (last 40 lines):"
            Get-Content -LiteralPath $path -Tail 40 | Write-Host
        }
    }
    Say '--- feed directory:'
    if (Test-Path (Join-Path $WorkDir 'feed')) {
        Get-ChildItem (Join-Path $WorkDir 'feed') | ForEach-Object { Say "  $($_.Name) ($($_.Length) bytes)" }
    }
    if ($script:FeedProcess) {
        Say "FakeFeed process: exited=$($script:FeedProcess.HasExited) code=$($script:FeedProcess.ExitCode)"
    }
    Say '--- end diagnostics ----------------------------------------------'
}

function FeedMark { @(Get-Content -LiteralPath (Join-Path $WorkDir 'fakefeed.log') -ErrorAction SilentlyContinue).Count }

function Assert-FeedSince([int]$Mark, [string]$Pattern, [int]$Expected, [string]$What) {
    $lines = @(Get-Content -LiteralPath (Join-Path $WorkDir 'fakefeed.log') -ErrorAction SilentlyContinue)
    $since = if ($lines.Count -gt $Mark) { $lines[$Mark..($lines.Count - 1)] } else { @() }
    $hits = @($since | Select-String -SimpleMatch $Pattern)
    Assert-True ($hits.Count -eq $Expected) "$What - expected $Expected request(s) matching '$Pattern' since the mark, saw $($hits.Count): $($since -join ' | ')"
}

function Publish-App([string]$Version, [string]$RequiredComponentMinor) {
    Say "publishing and packing EnJiin $Version"
    $manifest = Join-Path $RepoRoot $ManifestPath
    # Every e2e build renames the detect executable to the stub's name:
    # the GitHub runners ship a real PostgreSQL, and discovery must not
    # shadow the catalog this run serves (the shipped manifest is
    # restored afterwards).
    $content = (Get-Content $manifest -Raw) -replace '"executableName": "postgres"', '"executableName": "enjiin-stub-postgres"'
    if ($RequiredComponentMinor) {
        # This build requires a component minor newer than the base
        # manifest's, still on the same major (a stateful component never
        # changes major through a range: an open-ended range is a build
        # error).
        $content = $content -replace '"range": ">=17.0 <18"', ('"range": ">=' + $RequiredComponentMinor + ' <18"')
    }
    Set-Content -LiteralPath $manifest -Value $content
    try {
        dotnet publish (Join-Path $RepoRoot 'src/GameStudio.Desktop/GameStudio.Desktop.csproj') `
            -c Release -r win-x64 --self-contained false `
            "-p:MinVerVersionOverride=$Version" `
            -o (Join-Path $WorkDir "publish/$Version") | Out-Null
        if ($LASTEXITCODE -ne 0) { Fail "publish $Version failed" }
        $notes = Join-Path $WorkDir "notes-$Version.md"
        "End-to-end test build $Version." | Set-Content -LiteralPath $notes
        & pwsh -NoProfile -File (Join-Path $RepoRoot 'scripts/release/pack-windows.ps1') `
            -Version $Version -Channel 'win' `
            -PackDir (Join-Path $WorkDir "publish/$Version") `
            -OutputDir (Join-Path $WorkDir 'feed') `
            -Framework 'net10.0-x64-runtime,vcredist143-x64' `
            -ReleaseNotes $notes | Write-Host
        if ($LASTEXITCODE -ne 0) { Fail "pack $Version failed" }
    } finally {
        git -C $RepoRoot checkout -- $ManifestPath 2>$null
    }
}

function Invoke-App([string[]]$Arguments, [int[]]$AllowedExitCodes = @(0), [int]$TimeoutSeconds = 240) {
    # The app is never run through a pipe: a Velopack apply spawns an
    # updater child that would inherit the pipe and hold the shell until
    # its own wait timeout. Files redirect, the process is awaited with a
    # bound, and the captured output is echoed afterwards.
    # A run that does not exit within the bound is killed by tree so the
    # proof fails fast with the partial output instead of holding the
    # runner for the whole job timeout.
    $stdout = Join-Path $WorkDir 'app-stdout.txt'
    $stderr = Join-Path $WorkDir 'app-stderr.txt'
    $process = Start-Process -FilePath $script:AppExe -ArgumentList $Arguments `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Get-Process -Id $process.Id -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        & taskkill /PID $process.Id /T /F 2>$null | Out-Null
        $lateOut = @(Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue) -join "`n"
        $lateErr = @(Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue) -join "`n"
        if ($lateOut) { $lateOut | Write-Host }
        if ($lateErr) { $lateErr | Write-Host }
        Dump-AppLogs
        Fail "EnJiin $($Arguments -join ' ') did not exit within $TimeoutSeconds seconds"
    }
    $output = @(Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue) -join "`n"
    $errors = @(Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue) -join "`n"
    if ($output) { $output | Write-Host }
    if ($errors) { $errors | Write-Host }
    $exit = $process.ExitCode
    if ($AllowedExitCodes -notcontains $exit) {
        Dump-AppLogs
        Fail "EnJiin $($Arguments -join ' ') exited $exit (allowed: $($AllowedExitCodes -join ','))"
    }
    return @{ Exit = $exit; Output = "$output`n$errors" }
}

function Dump-AppLogs {
    # The app's own rolling log under any scenario state root is the
    # primary evidence of where a run stopped; print the tail of each.
    Get-ChildItem (Join-Path $WorkDir 'state-*') -Directory -ErrorAction SilentlyContinue | ForEach-Object {
        Get-ChildItem (Join-Path $_.FullName 'logs') -Filter '*.log' -ErrorAction SilentlyContinue | ForEach-Object {
            Say "--- $($_.FullName):"
            Get-Content -LiteralPath $_.FullName -Tail 15 -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    $_" }
        }
    }
}

function Wait-AppVersion([string]$Expected, [int]$Seconds = 180) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $stdout = Join-Path $WorkDir 'poll-stdout.txt'
        $stderr = Join-Path $WorkDir 'poll-stderr.txt'
        $process = Start-Process -FilePath $script:AppExe -ArgumentList @('update', 'status', '--json') `
            -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru -WindowStyle Hidden
        if ($process.WaitForExit(20000) -and
            $process.ExitCode -eq 0 -and
            ((Get-Content -LiteralPath $stdout -Raw -ErrorAction SilentlyContinue) -match ('"currentVersion":\s*"' + [regex]::Escape($Expected) + '"'))) {
            Say "the installed version is now $Expected"
            return
        }
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        }
        Start-Sleep -Seconds 3
    }
    Fail "the installed version never became $Expected"
}

function Save-TreeHash([string]$Root, [string]$Name) {
    if (-not (Test-Path -LiteralPath $Root)) { Fail "nothing to hash under $Root" }
    $lines = Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length), (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash, $_.LastWriteTimeUtc.Ticks
    }
    $path = Join-Path $WorkDir $Name
    $lines | Set-Content -LiteralPath $path
    return $path
}

function Assert-SameTree([string]$BeforeManifest, [string]$Root, [string]$What) {
    $after = Save-TreeHash $Root "after-$([IO.Path]::GetFileName($BeforeManifest))"
    $diff = Compare-Object (Get-Content -LiteralPath $BeforeManifest) (Get-Content -LiteralPath $after)
    Assert-True ($null -eq $diff) "$What changed: $($diff | Out-String)"
}

try {
    Set-Location $RepoRoot
    Say "work directory: $WorkDir"
    New-WorkDirs

    Say 'restoring the local tools (vpk)'
    dotnet tool restore | Out-Null
    if ($LASTEXITCODE -ne 0) { Fail 'dotnet tool restore failed' }

    # ------------------------------------------------------------------
    # Scenario 1: silent install of 0.1.0, then headless provisioning.
    # ------------------------------------------------------------------
    New-ThrowawayKey
    New-StubPostgres '17.12.0' (Join-Path $WorkDir 'stub-postgres-17.12.0')
    Publish-App '0.1.0'
    Start-Feed
    New-Catalog @('17.12.0')

    Write-Policy $FeedUrl `
        (Join-Path $WorkDir 'state-a') (Join-Path $WorkDir 'components-a') (Join-Path $WorkDir 'workspace-a')

    $setup = Get-ChildItem (Join-Path $WorkDir 'feed') -Filter '*Setup.exe' | Select-Object -First 1
    Assert-True ($null -ne $setup) 'the Setup.exe was not packed'
    Say "the Setup's own help text (the flags of the bundled Velopack version):"
    $helpProcess = Start-Process -FilePath $setup.FullName -ArgumentList '--help' -PassThru -WindowStyle Hidden
    if ($helpProcess.WaitForExit(15000)) {
        Say "Setup --help exited $($helpProcess.ExitCode)"
    } else {
        Stop-Process -Id $helpProcess.Id -Force -ErrorAction SilentlyContinue
        Say 'Setup --help did not print and exit within 15s; the documented flags (-s/--silent) are used'
    }
    Say "silent install of $($setup.FullName)"
    $install = Start-Process -FilePath $setup.FullName -ArgumentList '--silent' -Wait -PassThru
    Assert-True ($install.ExitCode -eq 0) "the silent install exited $($install.ExitCode)"

    # The root EnJiin.exe is a shim that relaunches through Update.exe
    # (the parent exits 0 immediately while the child does the work, so
    # exit codes would be lost); the real binary under current\ is what
    # the CLI asserts on.
    $script:AppExe = Join-Path $env:LOCALAPPDATA 'EnJiin\current\EnJiin.exe'
    Assert-True (Test-Path $script:AppExe) "the installed app was not found at $script:AppExe"

    $mark1 = FeedMark
    $provisioned = Invoke-App @('components', 'install')
    Assert-True ($provisioned.Output -match '17\.12\.0 via Managed') 'the stub component did not install from the catalog'
    $verify = Invoke-App @('components', 'verify')
    Assert-True ($verify.Output -match '17\.12\.0: healthy') 'the installed component did not verify healthy'
    Assert-FeedSince $mark1 'stub-postgres' 1 'provisioning downloaded the component exactly once'

    $hash1 = Save-TreeHash (Join-Path $WorkDir 'components-a') 'components-s1.txt'
    $settingsPath = Join-Path $WorkDir 'state-a\settings.json'
    $settings1 = if (Test-Path $settingsPath) { Save-TreeHash $settingsPath 'settings-s1.txt' } else { $null }
    'end-to-end marker' | Set-Content -LiteralPath (Join-Path $WorkDir 'workspace-a\marker.txt')
    Say 'scenario 1 passed: silent install, headless provisioning, hashes recorded'

    # ------------------------------------------------------------------
    # Scenario 2: publish 0.1.1, update, everything component stays put.
    # ------------------------------------------------------------------
    $mark2 = FeedMark
    Publish-App '0.1.1'
    $check = Invoke-App @('update', 'check') @(3)
    Assert-True ($check.Output -match '0\.1\.0 -> 0\.1\.1') 'the check did not offer 0.1.1'
    $download = Invoke-App @('update', 'download')
    Assert-True ($download.Output -match 'Downloaded EnJiin 0\.1\.1') 'the download did not complete'
    Invoke-App @('update', 'apply', '--no-restart')
    Wait-AppVersion '0.1.1'
    Assert-SameTree $hash1 (Join-Path $WorkDir 'components-a') 'the component files'
    Assert-True ((Get-Content -LiteralPath (Join-Path $WorkDir 'workspace-a\marker.txt') -Raw) -match 'marker') 'the workspace marker did not survive the update'
    if ($settings1) {
        Assert-SameTree $settings1 $settingsPath 'the settings file'
    }
    Assert-FeedSince $mark2 'stub-postgres' 0 'no component was downloaded during the update'
    Say 'scenario 2 passed: 0.1.0 -> 0.1.1, components/workspace/settings untouched'

    # ------------------------------------------------------------------
    # Scenario 3: publish 0.2.0 needing a newer component minor.
    # ------------------------------------------------------------------
    New-StubPostgres '17.13.0' (Join-Path $WorkDir 'stub-postgres-17.13.0')
    New-Catalog @('17.12.0', '17.13.0')
    Publish-App '0.2.0' '17.13'
    # The mark starts after the catalog builder's own download, so only
    # the application's requests are counted from here on.
    $mark3 = FeedMark
    Invoke-App @('update', 'apply', '--no-restart')
    Wait-AppVersion '0.2.0'

    $hash3 = Save-TreeHash (Join-Path $WorkDir 'components-a\postgresql\17.12.0') 'component-17-12-s3.txt'
    $provisioned3 = Invoke-App @('components', 'install')
    Assert-True ($provisioned3.Output -match '17\.13\.0 via Managed') 'the newer component did not install'
    Assert-True (Test-Path (Join-Path $WorkDir 'components-a\postgresql\17.13.0')) 'the newer component is not side by side'
    Assert-SameTree $hash3 (Join-Path $WorkDir 'components-a\postgresql\17.12.0') 'the old component version'
    Assert-FeedSince $mark3 'stub-postgres-17.13.0' 1 'only the newer component downloaded'
    Assert-FeedSince $mark3 'stub-postgres' 1 'no other component download'

    Invoke-App @('components', 'gc')
    Assert-True (Test-Path (Join-Path $WorkDir 'components-a\postgresql\17.12.0')) 'the keep-newest-two rule must retain the previous version'

    # The collector removes versions beyond the newest two
    # unreferenced; two imported older versions prove the removal.
    $stubBin = Join-Path $WorkDir 'stub-postgres-17.12.0\pgsql\bin'
    Invoke-App @('components', 'import', 'postgresql', '17.11.0', $stubBin, 'enjiin-stub-postgres.exe')
    Invoke-App @('components', 'import', 'postgresql', '17.10.0', $stubBin, 'enjiin-stub-postgres.exe')
    Invoke-App @('components', 'gc')
    $keptNames = @('17.10.0', '17.11.0', '17.12.0', '17.13.0') | ForEach-Object {
        Test-Path (Join-Path $WorkDir "components-a\postgresql\$_")
    }
    $keptText = ($keptNames -join ',')
    Assert-True ($keptText -eq 'False,True,True,True') "the garbage collection kept the wrong set: $keptText"
    Say 'scenario 3 passed: newer component side by side, gc keeps the newest two unreferenced'

    # ------------------------------------------------------------------
    # Scenario 4: a pre-installed PostgreSQL is found and reused.
    # ------------------------------------------------------------------
    $mark4 = FeedMark
    # Reuse the 17.13.0 stub built for scenario 3 instead of rebuilding
    # it: a rebuild rewrites the feed's zip with a new hash the
    # published catalog no longer records, and a later download (the
    # unattended first run of scenario 6) would fail the hash check.
    $postgresHome = Join-Path $WorkDir 'stub-postgres-17.13.0\pgsql'
    Write-Policy $FeedUrl `
        (Join-Path $WorkDir 'state-b') (Join-Path $WorkDir 'components-b') (Join-Path $WorkDir 'workspace-b')

    $registryKey = 'HKLM:\SOFTWARE\PostgreSQL\Installations\e2e-stub'
    New-Item -Path $registryKey -Force | Out-Null
    New-ItemProperty -Path $registryKey -Name 'Base Directory' -Value $postgresHome -PropertyType String -Force | Out-Null

    $preHash = Save-TreeHash $postgresHome 'preinstalled-s4.txt'
    $oldPath = $env:PATH
    $env:PATH = "$postgresHome\bin;$oldPath"
    try {
        $external = Invoke-App @('components', 'install')
        # Reconciliation health-checks discovered external components;
        # an unhealthy one reports UNUSABLE instead of via External, so
        # this line is the health proof (the verify command only
        # inspects the managed store, which an external find never
        # enters).
        Assert-True ($external.Output -match 'via External') 'the pre-installed PostgreSQL was not discovered as external'
        Assert-True ($external.Output -match 'Discovered on the system') 'the discovery note is missing'
    } finally {
        $env:PATH = $oldPath
    }
    Assert-SameTree $preHash $postgresHome 'the pre-installed PostgreSQL (never modified)'
    Assert-FeedSince $mark4 'stub-postgres' 0 'nothing was downloaded for a pre-installed component'
    Say 'scenario 4 passed: pre-installed PostgreSQL reused via PATH and the registry, nothing modified'

    # ------------------------------------------------------------------
    # Scenario 5: an unreachable feed is a quiet, non-fatal state.
    # ------------------------------------------------------------------
    foreach ($broken in @('http://127.0.0.1:9', "$FeedUrl/missing-feed", 'http://10.255.255.1/')) {
        Write-Policy $broken `
            (Join-Path $WorkDir 'state-b') (Join-Path $WorkDir 'components-b') (Join-Path $WorkDir 'workspace-b')
        $unavailable = Invoke-App @('update', 'check') @(1)
        Assert-True ($unavailable.Output -match 'unavailable') "the unreachable feed $broken was not reported plainly"
        $nonEmpty = @($unavailable.Output -split "`n" | Where-Object { $_ -match '\S' }).Count
        Assert-True ($nonEmpty -le 4) "the failure was not quiet for $broken"
        Invoke-App @('diagnose')
    }
    Say 'scenario 5 passed: refused, 404 and timeout feeds are quiet failures'

    # ------------------------------------------------------------------
    # Scenario 6: the unattended first run provisions a fresh machine.
    # ------------------------------------------------------------------
    # --first-run --accept-defaults is the documented explicit consent:
    # the wizard's own view models run headlessly (no window), the
    # defaults are validated and applied, the offered component is
    # downloaded with the command line as the consent, the managed
    # database starts and the migrations apply - then the process
    # exits. Everything lands on disk under the policy-pinned roots.
    $mark6 = FeedMark
    # A first run must start from a clean machine: drop the registry
    # candidate scenario 4 planted, or the first run would find
    # PostgreSQL externally and download nothing.
    Remove-Item -LiteralPath 'HKLM:\SOFTWARE\PostgreSQL\Installations\e2e-stub' -Recurse -Force -ErrorAction SilentlyContinue
    Write-Policy $FeedUrl `
        (Join-Path $WorkDir 'state-c') (Join-Path $WorkDir 'components-c') (Join-Path $WorkDir 'workspace-c')

    $firstRun = Invoke-App @('--first-run', '--accept-defaults') -TimeoutSeconds 300
    Assert-True ($firstRun.Output -match 'set up with the default locations') 'the unattended first run did not report success'

    $settingsC = Join-Path $WorkDir 'state-c\settings.json'
    Assert-True (Test-Path $settingsC) 'the first-run settings were not written'
    Assert-True ((Get-Content -LiteralPath $settingsC -Raw) -match '"FirstRunCompleted":\s*true') 'the first run was not recorded as completed'

    # The bootstrap pointer pins the resolved roots for every later
    # launch (the same anchor the GUI and the CLI read). The file is
    # parsed rather than matched as text: JSON escapes the path
    # separators, which on Windows breaks a plain text comparison.
    $anchor = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'EnJiinData'
    $bootstrap = Join-Path $anchor 'bootstrap.json'
    Assert-True (Test-Path $bootstrap) 'the bootstrap pointer was not written'
    $pointer = Get-Content -LiteralPath $bootstrap -Raw | ConvertFrom-Json
    Assert-True ($pointer.stateRoot -eq (Join-Path $WorkDir 'state-c')) 'the bootstrap pointer does not name the state root'
    Assert-True ($pointer.componentsRoot -eq (Join-Path $WorkDir 'components-c')) 'the bootstrap pointer does not name the components root'
    Assert-True ($pointer.workspaceRoot -eq (Join-Path $WorkDir 'workspace-c')) 'the bootstrap pointer does not name the workspace root'

    # The component was fetched exactly once into the fresh store.
    Assert-FeedSince $mark6 'stub-postgres' 1 'the unattended first run downloaded the component exactly once'
    $stubExe = Get-ChildItem (Join-Path $WorkDir 'components-c') -Recurse -Filter 'enjiin-stub-postgres.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    Assert-True ($null -ne $stubExe) 'the stub PostgreSQL was not installed into the components store'

    # The managed database ran: the cluster directory exists and the
    # server was stopped again on exit.
    Assert-True (Test-Path (Join-Path $WorkDir 'state-c\database\cluster\PG_VERSION')) 'the managed database cluster was not initialized'

    # A second run is a no-op: the settings exist, nothing downloads.
    $mark6b = FeedMark
    $secondRun = Invoke-App @('--first-run', '--accept-defaults') -TimeoutSeconds 120
    Assert-True ($secondRun.Output -match 'nothing to do') 'the second unattended run did not report a no-op'
    Assert-FeedSince $mark6b 'stub-postgres' 0 'the second unattended run downloaded nothing'
    Say 'scenario 6 passed: the unattended first run provisioned, recorded consent and no-opped the second time'

    # ------------------------------------------------------------------
    # Scenario 8: an update that needs a newer component downloads it
    # under the standing consent the first run recorded - no asking
    # again, because it is the same major and no more bytes.
    # ------------------------------------------------------------------
    New-StubPostgres '17.14.0' (Join-Path $WorkDir 'stub-postgres-17.14.0')
    New-Catalog @('17.12.0', '17.13.0', '17.14.0')
    Publish-App '0.3.0' '17.14'
    $mark8 = FeedMark
    Invoke-App @('update', 'check') @(3)
    Invoke-App @('update', 'download')
    Invoke-App @('update', 'apply', '--no-restart')
    Wait-AppVersion '0.3.0'

    # The update itself downloaded no components.
    Assert-FeedSince $mark8 'stub-postgres' 0 'the app update must not fetch components'

    # The next launch (the diagnose command walks exactly the startup
    # reconciliation, the automatic path) needs PostgreSQL >=17.14 and
    # downloads it under the standing consent - visibly, with the
    # progress lines, and nothing else.
    $diagnosed = Invoke-App @('diagnose') -TimeoutSeconds 300
    Assert-True ($diagnosed.Output -match '17\.14\.0 via Managed') 'the newer component did not download under standing consent'
    Assert-True ($diagnosed.Output -match 'downloading postgresql 17\.14\.0') 'the standing-consent download was not visible in the output'
    Assert-FeedSince $mark8 'stub-postgres-17.14.0' 1 'exactly one newer-component download under standing consent'
    Assert-FeedSince $mark8 'stub-postgres' 1 'nothing else was downloaded'
    Assert-True (Test-Path (Join-Path $WorkDir 'components-c\postgresql\17.13.0')) 'the previous component version was removed'
    Say 'scenario 8 passed: the update that needed a newer component downloaded it under standing consent'

    # ------------------------------------------------------------------
    # Scenario 7: uninstall keeps everything the user owns.
    # ------------------------------------------------------------------
    # The components tree legitimately grew in scenarios 2-3; the proof
    # is that the removal does not change it, so the baseline is taken
    # immediately before the uninstall.
    $beforeRemoval = Save-TreeHash (Join-Path $WorkDir 'components-a') 'components-s6-before.txt'
    $uninstallKey = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' |
        Where-Object { $_.GetValue('DisplayName') -eq 'EnJiin' } | Select-Object -First 1
    Assert-True ($null -ne $uninstallKey) 'the Add/Remove Programs entry for EnJiin was not found'
    $uninstallString = $uninstallKey.GetValue('UninstallString')
    Say "uninstall string: $uninstallString"
    $parsed = [regex]::Match($uninstallString, '^"([^"]+)"(.*)$')
    if (-not $parsed.Success) {
        $parsed = [regex]::Match($uninstallString, '^(\S+)(.*)$')
    }
    $uninstaller = $parsed.Groups[1].Value
    $uninstallArgs = (($parsed.Groups[2].Value.Trim()) + ' --silent').Trim()
    $uninstall = Start-Process -FilePath $uninstaller -ArgumentList $uninstallArgs -Wait -PassThru
    Assert-True ($uninstall.ExitCode -eq 0) "the silent uninstall exited $($uninstall.ExitCode)"
    Assert-True (-not (Test-Path $script:AppExe)) 'the application was not removed by the uninstall'
    Assert-SameTree $beforeRemoval (Join-Path $WorkDir 'components-a') 'the components after the uninstall'
    Assert-True (Test-Path (Join-Path $WorkDir 'workspace-a\marker.txt')) 'the workspace did not survive the uninstall'
    Say 'scenario 7 passed: uninstall removed the app only'

    Say 'ALL EIGHT SCENARIOS PASSED'
    exit 0
} catch {
    Dump-Diagnostics
    throw
} finally {
    if ($script:FeedProcess -and -not $script:FeedProcess.HasExited) {
        Stop-Process -Id $script:FeedProcess.Id -Force -ErrorAction SilentlyContinue
    }
    if ($script:PolicyFile -and (Test-Path $script:PolicyFile)) {
        Remove-Item -LiteralPath $script:PolicyFile -Force -ErrorAction SilentlyContinue
    }
    # The unattended first run pins its roots in the shared bootstrap
    # pointer; remove it so the machine is left as it was found.
    $bootstrapPointer = Join-Path (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'EnJiinData') 'bootstrap.json'
    if (Test-Path $bootstrapPointer) {
        Remove-Item -LiteralPath $bootstrapPointer -Force -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath 'HKLM:\SOFTWARE\PostgreSQL\Installations\e2e-stub' -Recurse -Force -ErrorAction SilentlyContinue
    git -C $RepoRoot checkout -- $ManifestPath 2>$null
}
