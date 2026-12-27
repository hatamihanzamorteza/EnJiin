# The pre-release checklist, as one command with plain-language PASS or
# FAIL per item. Run it on the commit you are about to tag.
#
# Usage: scripts/release-preflight.ps1 [-Commit <commit-ish>]
#   -Commit defaults to HEAD.
#
# Every check explains what it looked at and, on failure, what to do.

param(
    [string]$Commit = 'HEAD'
)

$ErrorActionPreference = 'Continue'
$repoRoot = Join-Path $PSScriptRoot '..'
Set-Location $repoRoot

$script:Pass = 0
$script:Fail = 0

function Check([string]$Name, [bool]$Ok, [string]$Detail, [string]$Fix) {
    if ($Ok) {
        Write-Host "PASS  $Name" -ForegroundColor Green
        Write-Host "      $Detail"
        $script:Pass++
    } else {
        Write-Host "FAIL  $Name" -ForegroundColor Red
        Write-Host "      $Detail"
        Write-Host "      Fix: $Fix"
        $script:Fail++
    }
}

function Test-Gh {
    return (Get-Command gh -ErrorAction SilentlyContinue) -and ((& gh auth status) -match 'Logged in')
}

# 1. The catalog public key is not the placeholder.
$productInfo = Get-Content 'src\GameStudio.Desktop\ProductInfo.cs' -Raw
$placeholder = '0' * 64
$match = [regex]::Match($productInfo, 'CatalogPublicKey = "([0-9a-f]{64})"')
if (-not $match.Success) {
    Check 'Catalog key is a real key' $false 'ProductInfo.CatalogPublicKey was not found.' 'Restore the constant in ProductInfo.cs.'
} elseif ($match.Groups[1].Value -eq $placeholder) {
    Check 'Catalog key is a real key' $false 'ProductInfo.CatalogPublicKey is all zeros.' 'Run scripts/release/rotate-catalog-key.ps1 and commit the change.'
} else {
    Check 'Catalog key is a real key' $true "ProductInfo.CatalogPublicKey is set ($($match.Groups[1].Value))."
}

# 2. The CATALOG_SIGNING_KEY secret exists (needs gh).
if (Test-Gh) {
    $secrets = (& gh secret list --repo hatamihanzamorteza/EnJiin) -join "`n"
    Check 'Catalog signing secret exists' ($secrets -match 'CATALOG_SIGNING_KEY') 'The repository secret CATALOG_SIGNING_KEY is checked.' 'Settings > Secrets and variables > Actions > New repository secret.'
} else {
    Check 'Catalog signing secret exists' $false 'gh is not available or not logged in, so the secret could not be checked.' 'Run gh auth login, or check the secret on the repository Settings page.'
}

# 3. Code signing secrets, or an explicit unsigned notice.
if (Test-Gh) {
    $secrets = (& gh secret list --repo hatamihanzamorteza/EnJiin) -join "`n"
    if ($secrets -match 'VPK_SIGN_ARGS') {
        Check 'Code signing configured' $true 'VPK_SIGN_ARGS is set; builds are signed.' ''
    } else {
        Check 'Code signing configured' $false 'No VPK_SIGN_ARGS secret: Windows will warn users about unsigned builds.' "Configure signing (runbook section 'One-time owner setup'), or accept the warning for now."
    }
}

# 4. The working tree is clean.
$dirty = git status --porcelain
Check 'Working tree is clean' ([string]::IsNullOrWhiteSpace($dirty)) 'Uncommitted changes fail this check.' 'Commit or stash them before tagging.'

# 5. CI is green on the commit being tagged (needs gh).
if (Test-Gh) {
    $sha = git rev-parse "$Commit^{commit}"
    $runs = (& gh run list --repo hatamihanzamorteza/EnJiin --commit $sha --json conclusion,name) -join ''
    if ($runs -match '"name":\s*"ci"') {
        $ciEntry = ($runs | ConvertFrom-Json) | Where-Object { $_.name -eq 'ci' } | Select-Object -First 1
        Check 'CI green on the commit' ($ciEntry.conclusion -eq 'success') "The ci workflow for $sha concluded: $($ciEntry.conclusion)." 'Open the Actions page, read the failing job, fix, push.'
    } else {
        Check 'CI green on the commit' $false "No ci run was found for $sha." 'Push the commit and wait for CI, or check the commit exists.'
    }
} else {
    Check 'CI green on the commit' $false 'gh is not available or not logged in, so CI could not be checked.' 'Open the Actions page and confirm the ci workflow is green on the commit.'
}

# 6. The CHANGELOG has an entry for the version being tagged.
$changelog = Get-Content 'CHANGELOG.md' -ErrorAction SilentlyContinue
$firstEntry = ($changelog | Where-Object { $_ -match '^## ' } | Select-Object -First 1) -replace '^## ', ''
Check 'CHANGELOG has an entry' (-not [string]::IsNullOrWhiteSpace($firstEntry)) "The newest entry is '## $firstEntry'." "Add an entry for the version being tagged."

# 7. The version format.
$versionOk = $firstEntry -match '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$'
Check 'Version format is valid' $versionOk "The newest CHANGELOG entry is '$firstEntry'." "Use '## X.Y.Z' or '## X.Y.Z-beta.1'."

# 8. The LICENSE decision is recorded.
Check 'LICENSE exists' (Test-Path 'LICENSE') 'LICENSE is in the repository.' 'Record the licence decision (LICENSE plus a line in the CHANGELOG).'

# 9. Repository visibility versus the update feed.
if (Test-Gh) {
    $visibility = (& gh repo view hatamihanzamorteza/EnJiin --json visibility --jq .visibility) -join ''
    if ($visibility -eq 'public') {
        Check 'Update feed reachable' $true 'The repository is public; installed apps can see the feed.' ''
    } else {
        Check 'Update feed reachable' $false "The repository is $visibility; installed apps get 404/403 (handled quietly as 'feed unavailable')." 'Make the repository public before the first stable release (docs/go-public-checklist.md).'
    }
}

Write-Host ''
Write-Host "Summary: $script:Pass passed, $script:Fail failed."
if ($script:Fail -eq 0) {
    Write-Host 'PREFLIGHT PASS' -ForegroundColor Green
    exit 0
} else {
    Write-Host 'PREFLIGHT FAIL' -ForegroundColor Red
    exit 1
}
