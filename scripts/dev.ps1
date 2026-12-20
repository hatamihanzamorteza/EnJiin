# Development bootstrap: database up, migrations applied, ready to run.
# Run from the repository root.
param(
    [Parameter(Mandatory = $false)]
    [switch]$SkipDatabase
)

$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

if (-not $SkipDatabase) {
    Write-Host "==> Starting PostgreSQL (docker compose)" -ForegroundColor Cyan
    docker compose up -d postgres

    Write-Host "==> Waiting for the database"
    for ($i = 0; $i -lt 30; $i++) {
        docker compose exec -T postgres pg_isready -U gamestudio -d gamestudio *> $null
        if ($LASTEXITCODE -eq 0) { break }
        Start-Sleep -Seconds 1
    }

    Write-Host "==> Applying migrations" -ForegroundColor Cyan
    dotnet ef database update --project src/GameStudio.Persistence --startup-project src/GameStudio.Api
}

Write-Host ""
Write-Host "Ready." -ForegroundColor Green
Write-Host "  Desktop client: dotnet run --project src/GameStudio.Desktop"
Write-Host "  API:            dotnet run --project src/GameStudio.Api  (http://localhost:5080)"
Write-Host "  Tests:          dotnet test"
