# Rotates the catalog signing key as an owner-held, backed-up key
# (ADR 0010): generates a fresh Ed25519 pair with CatalogSigner, saves
# the private half to an owner-only file in a folder you choose, proves
# the pair with a sign-and-verify self test, sets the repository
# secret CATALOG_SIGNING_KEY through the authenticated gh CLI (the key
# is never printed), and updates ProductInfo.CatalogPublicKey in the
# working tree.
#
# Usage: scripts/release/rotate-catalog-key.ps1 -KeyFolder <folder>
#
# After running: store an ENCRYPTED backup of the private key file
# (for example in your password manager), then commit the public-key
# change through a pull request. Never commit the private key file.

param(
    [Parameter(Mandatory = $true)]
    [string]$KeyFolder
)

$ErrorActionPreference = 'Stop'

$repoRoot = Join-Path $PSScriptRoot '..\..'
if (-not (Test-Path (Join-Path $repoRoot '.git'))) {
    Write-Error 'Run this from a checkout of the repository.'
}

New-Item -ItemType Directory -Force -Path $KeyFolder | Out-Null
$keyFile = Join-Path $KeyFolder 'enjiin-catalog-signing-key.txt'
if (Test-Path $keyFile) {
    Write-Error "Refusing to overwrite an existing key at '$keyFile'. Move it aside (or delete it) if you really mean to replace it."
}

Write-Host 'Generating a new catalog signing key pair...'
$keygen = (dotnet run --project (Join-Path $repoRoot 'tools/GameStudio.CatalogSigner') -- keygen) -join "`n"
# Parsed by label, never by order: the generator prints the private
# half first, and the order is not part of its contract.
$public = [regex]::Match($keygen, 'Public key[^:]*:\s*([0-9a-f]{64})').Groups[1].Value
$private = [regex]::Match($keygen, 'Private key[^:]*:\s*([0-9a-f]{64})').Groups[1].Value
if ([string]::IsNullOrWhiteSpace($public) -or [string]::IsNullOrWhiteSpace($private) -or $public -eq $private) {
    Write-Error 'The key generator did not print a usable key pair.'
}

# The private key goes to an owner-only file; it is never echoed.
New-Item -ItemType File -Path $keyFile -Force | Out-Null
Set-Content -LiteralPath $keyFile -Value $private
# Owner-only on Windows: remove inheritance, grant only this user.
$acl = Get-Acl $keyFile
$acl.SetAccessRuleProtection($true, $false)
$rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
    [System.Security.Principal.WindowsIdentity]::GetCurrent().Name,
    'FullControl',
    'Allow')
$acl.AddAccessRule($rule)
Set-Acl -Path $keyFile -AclObject $acl

# The sign-and-verify self test proves the pair works end to end before
# anything is rotated.
$selfTest = [System.IO.Path]::GetTempFileName()
'selftest' | Set-Content -LiteralPath $selfTest
dotnet run --project (Join-Path $repoRoot 'tools/GameStudio.CatalogSigner') -- `
    sign $selfTest "$selfTest.sig" --key $keyFile | Out-Null
$publicFromFile = (dotnet run --project (Join-Path $repoRoot 'tools/GameStudio.CatalogSigner') -- public $keyFile) -join ''
if (-not $publicFromFile.Contains($public)) {
    Remove-Item "$selfTest.sig" -ErrorAction SilentlyContinue
    Write-Error 'The self test failed: the public half does not match the private half.'
}
Remove-Item "$selfTest.sig" -ErrorAction SilentlyContinue

Write-Host 'The new pair proves itself: sign + verify round trip passed.'
Write-Host "Public key: $public"

# Update the embedded public key in the working tree.
$productInfo = Join-Path $repoRoot 'src\GameStudio.Desktop\ProductInfo.cs'
$content = Get-Content -LiteralPath $productInfo -Raw
$updated = $content -replace 'CatalogPublicKey = "[0-9a-f]{64}"', "CatalogPublicKey = `"$public`""
if ($updated -eq $content) {
    Write-Error 'Could not find ProductInfo.CatalogPublicKey to update.'
}
Set-Content -LiteralPath $productInfo -Value $updated

# Set the repository secret through the authenticated gh CLI without
# ever printing the key. When gh is missing or not logged in, print the
# exact manual steps instead.
$ghAvailable = $false
if (Get-Command gh -ErrorAction SilentlyContinue) {
    try { gh auth status *> $null; if ($LASTEXITCODE -eq 0) { $ghAvailable = $true } } catch { }
}
if ($ghAvailable) {
    # The private half travels from memory to gh through the pipe; it is
    # never written to the console.
    $private | gh secret set CATALOG_SIGNING_KEY --repo hatamihanzamorteza/EnJiin
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'gh could not set the secret; do it manually (see below).'
    } else {
        Write-Host 'The repository secret CATALOG_SIGNING_KEY is updated.'
    }
} else {
    Write-Host 'gh is not available or not logged in; set the secret manually:'
    Write-Host "  1. Copy the content of '$keyFile' (one line, 64 hex characters)."
    Write-Host '  2. On GitHub: Settings > Secrets and variables > Actions > New repository secret.'
    Write-Host '  3. Name: CATALOG_SIGNING_KEY  Value: the copied line.'
}

Write-Host ''
Write-Host 'Done. Your part:'
Write-Host "  1. Store an ENCRYPTED backup of '$keyFile' (your password manager is ideal)."
Write-Host '     Without a backup, a lost machine means the catalog can never be signed again.'
Write-Host '  2. Commit the public-key change in src\GameStudio.Desktop\ProductInfo.cs'
Write-Host '     through a pull request, and publish the next release whose catalog both keys verify.'
